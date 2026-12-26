using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data;

namespace EnterpriseLedger.Services
{
    public enum BackupKind
    {
        Auto = 0,      // auto_yyyyMMdd_HHmmss.db，计入自动备份保留数
        Manual = 1,    // manual_yyyyMMdd_HHmmss.db，不计入保留数，永久保留直到用户删除
        Safety = 2     // auto_beforeRestore_yyyyMMdd_HHmmss.db，恢复前自动生成的安全备份，不自动清理
    }

    public class BackupInfo
    {
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public DateTime CreatedAt { get; set; }
        public long SizeBytes { get; set; }
        public BackupKind Kind { get; set; }
        public bool IsAuto { get { return Kind == BackupKind.Auto; } }
        public string TypeText
        {
            get
            {
                if (Kind == BackupKind.Auto) return "自动备份";
                if (Kind == BackupKind.Manual) return "手动备份";
                return "恢复前安全备份";
            }
        }
        public string SizeText
        {
            get
            {
                if (SizeBytes < 1024) return SizeBytes + " B";
                if (SizeBytes < 1024 * 1024) return (SizeBytes / 1024.0).ToString("0.0") + " KB";
                return (SizeBytes / 1024.0 / 1024.0).ToString("0.00") + " MB";
            }
        }
        public string CreatedAtText { get { return CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"); } }
    }

    public class BackupResult
    {
        public BackupInfo Backup { get; set; }
        public List<BackupInfo> AutoDeleted { get; set; } = new List<BackupInfo>();
        public string Message { get; set; }
    }

    public class RestoreResult
    {
        public string SafetyBackupPath { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// 备份 / 恢复（Backup 目录，纯 .db 文件）：
    /// - auto_{yyyyMMdd_HHmmss}.db      自动备份（每次启动一份，计入最大保留数，超出时删最旧的自动备份）
    /// - manual_{yyyyMMdd_HHmmss}.db    手动备份（不计入保留数、不自动清理，永久保留直到用户手动删除）
    /// - auto_beforeRestore_{...}.db    恢复前安全备份（不自动清理）
    /// 备份使用 SQLite 在线备份 API 生成一致的数据库快照（单文件，Journal Mode=Delete 无 -wal/-shm 副文件）。
    /// 恢复流程：校验备份文件是合法 SQLite 且含本系统数据表 → 先自动备份当前库为安全备份 → 挂起业务访问 →
    /// 用备份内容覆盖当前库 → 重新执行数据库迁移（兼容旧版本备份）→ 提示用户重启程序。
    /// </summary>
    public class BackupService
    {
        private readonly DbContext _db;
        private readonly SettingService _settings;

        private static readonly string[] RequiredTables =
        {
            "Floor", "Room", "Enterprise", "Contract", "ContractRoom", "RentSegment", "Payment", "VisitRecord", "AppSetting"
        };

        public BackupService(DbContext db)
        {
            _db = db;
            _settings = new SettingService(db);
        }

        public static string BackupDirectory { get { return AppPaths.BackupDir; } }

        // ------------------------------------------------------------------
        // 列表
        // ------------------------------------------------------------------

        public List<BackupInfo> ListBackups()
        {
            var list = new List<BackupInfo>();
            if (!Directory.Exists(BackupDirectory)) return list;
            foreach (var file in Directory.GetFiles(BackupDirectory, "*.db"))
            {
                var info = TryParseInfo(file);
                if (info != null) list.Add(info);
            }
            list.Sort(delegate(BackupInfo a, BackupInfo b)
            {
                int c = b.CreatedAt.CompareTo(a.CreatedAt);
                if (c != 0) return c;
                return string.CompareOrdinal(b.FileName, a.FileName);
            });
            return list;
        }

        private static readonly Regex AutoRegex = new Regex(@"^auto_(\d{8})_(\d{6})(?:_(\d+))?\.db$", RegexOptions.IgnoreCase);
        private static readonly Regex ManualRegex = new Regex(@"^manual_(\d{8})_(\d{6})(?:_(\d+))?\.db$", RegexOptions.IgnoreCase);
        private static readonly Regex SafetyRegex = new Regex(@"^auto_beforeRestore_(\d{8})_(\d{6})(?:_(\d+))?\.db$", RegexOptions.IgnoreCase);

        /// <summary>按文件名解析备份信息；不符合命名规则的 .db 文件（用户改名等）不纳入列表。</summary>
        private static BackupInfo TryParseInfo(string file)
        {
            string name = Path.GetFileName(file);
            BackupKind kind;
            Match m = AutoRegex.Match(name);
            if (!m.Success)
            {
                m = ManualRegex.Match(name);
                if (m.Success) kind = BackupKind.Manual;
                else
                {
                    m = SafetyRegex.Match(name);
                    if (m.Success) kind = BackupKind.Safety;
                    else return null;
                }
            }
            else kind = BackupKind.Auto;

            DateTime created;
            if (!DateTime.TryParseExact(m.Groups[1].Value + "_" + m.Groups[2].Value, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out created))
                created = File.GetLastWriteTime(file);
            long size = 0;
            try { size = new FileInfo(file).Length; } catch { }
            return new BackupInfo { FileName = name, FullPath = file, CreatedAt = created, SizeBytes = size, Kind = kind };
        }

        // ------------------------------------------------------------------
        // 创建备份
        // ------------------------------------------------------------------

        private static string BuildUniquePath(string prefix, DateTime now)
        {
            string baseName = prefix + now.ToString("yyyyMMdd_HHmmss");
            string path = Path.Combine(BackupDirectory, baseName + ".db");
            int seq = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(BackupDirectory, baseName + "_" + seq + ".db");
                seq++;
            }
            return path;
        }

        /// <summary>把当前数据库在线备份为一个独立的 .db 文件（源库内容一致快照）。</summary>
        private void SnapshotToFile(string destPath)
        {
            using (var src = _db.OpenRaw())
            using (var dest = new SQLiteConnection("Data Source=" + destPath + ";Version=3;Pooling=False;"))
            {
                dest.Open();
                src.BackupDatabase(dest, "main", "main", -1, null, 0);
            }
        }

        /// <summary>每次启动自动备份（调用方应在主窗体创建前调用；首次启动无历史库时跳过）。</summary>
        public BackupResult AutoBackupOnStartup()
        {
            if (!File.Exists(AppPaths.DbFile))
            {
                Logger.Info("跳过启动自动备份：数据库文件尚未创建（首次启动）。");
                return null;
            }
            var result = CreateBackup(BackupKind.Auto, "启动自动备份");
            EnforceMaxAutoBackups(result);
            return result;
        }

        /// <summary>手动备份（不计入自动备份保留数，不会被自动清理）。</summary>
        public BackupResult ManualBackup()
        {
            return CreateBackup(BackupKind.Manual, "手动备份");
        }

        private BackupResult CreateBackup(BackupKind kind, string action)
        {
            Directory.CreateDirectory(BackupDirectory);
            DateTime now = DateTime.Now;
            string prefix = kind == BackupKind.Manual ? "manual_"
                : (kind == BackupKind.Safety ? "auto_beforeRestore_" : "auto_");
            string path = BuildUniquePath(prefix, now);
            try
            {
                SnapshotToFile(path);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                Logger.Error(ex, action + "失败");
                throw new BusinessException(action + "失败：" + ex.Message + "\r\n请确认 Backup 目录有写入权限，且磁盘空间充足。", ex);
            }

            var info = TryParseInfo(path);
            Logger.Info(action + "完成：" + path + "（" + (info != null ? info.SizeText : "?") + "）");
            return new BackupResult { Backup = info };
        }

        /// <summary>自动备份保留数限制：只统计 auto_yyyyMMdd_HHmmss.db（不含 manual_* 与 auto_beforeRestore_*），超出时删除最旧的自动备份。</summary>
        private void EnforceMaxAutoBackups(BackupResult result)
        {
            int max = _settings.GetMaxAutoBackupCount();
            var autos = new List<BackupInfo>();
            foreach (var f in Directory.GetFiles(BackupDirectory, "auto_*.db"))
            {
                var info = TryParseInfo(f);
                if (info != null && info.Kind == BackupKind.Auto) autos.Add(info);
            }
            autos.Sort(delegate(BackupInfo a, BackupInfo b)
            {
                int c = b.CreatedAt.CompareTo(a.CreatedAt);
                if (c != 0) return c;
                return string.CompareOrdinal(b.FileName, a.FileName);
            });
            for (int i = max; i < autos.Count; i++)
            {
                try
                {
                    File.Delete(autos[i].FullPath);
                    if (result != null) result.AutoDeleted.Add(autos[i]);
                    Logger.Info("清理旧自动备份：" + autos[i].FileName + "（当前最大自动备份保留数 " + max + "）");
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "删除旧自动备份失败：" + autos[i].FileName);
                }
            }
            if (result != null)
            {
                result.Message = "自动备份完成：" + (result.Backup != null ? result.Backup.FileName : "") +
                    (result.AutoDeleted.Count > 0 ? "；因超过保留上限 " + max + " 份，已清理 " + result.AutoDeleted.Count + " 份最旧的自动备份。" : "");
            }
        }

        // ------------------------------------------------------------------
        // 删除备份
        // ------------------------------------------------------------------

        /// <summary>手动删除一个备份文件（仅影响备份文件，不影响当前台账数据）。</summary>
        public void DeleteBackup(BackupInfo info)
        {
            if (info == null) return;
            string full = Path.GetFullPath(info.FullPath);
            string dir = Path.GetFullPath(BackupDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
                throw new BusinessException("只能删除备份目录中的备份文件。");
            if (!File.Exists(full))
                throw new BusinessException("备份文件不存在，可能已被删除：" + info.FileName);
            File.Delete(full);
            Logger.Info("删除备份文件：" + info.FileName);
        }

        // ------------------------------------------------------------------
        // 校验与恢复
        // ------------------------------------------------------------------

        /// <summary>校验一个文件是合法 SQLite 数据库且包含本系统的数据表。</summary>
        private static void ValidateDatabaseFile(string dbFile)
        {
            // ① 文件头固定 16 字节："SQLite format 3\0"
            try
            {
                using (var fs = File.OpenRead(dbFile))
                {
                    var buf = new byte[16];
                    if (fs.Read(buf, 0, 16) != 16)
                        throw new BusinessException("备份文件不是有效的 SQLite 数据库（文件过短）。");
                    string head = System.Text.Encoding.ASCII.GetString(buf, 0, 15);
                    if (head != "SQLite format 3")
                        throw new BusinessException("备份文件不是有效的 SQLite 数据库（文件头校验失败）。");
                }
            }
            catch (BusinessException) { throw; }
            catch (Exception ex)
            {
                throw new BusinessException("无法读取备份文件：" + ex.Message, ex);
            }

            // ② 只读打开并做完整性检查 + 检查数据表
            try
            {
                using (var conn = new SQLiteConnection("Data Source=" + dbFile + ";Version=3;Read Only=True;Pooling=False;"))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "PRAGMA integrity_check;";
                        object result = cmd.ExecuteScalar();
                        if (result == null || !string.Equals(Convert.ToString(result), "ok", StringComparison.OrdinalIgnoreCase))
                            throw new BusinessException("备份文件校验失败：数据库完整性检查未通过，文件可能已损坏。");
                    }
                    var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table';";
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read()) tables.Add(reader.GetString(0));
                        }
                    }
                    foreach (var t in RequiredTables)
                    {
                        if (!tables.Contains(t))
                            throw new BusinessException("备份文件不是本系统的有效台账备份：缺少数据表「" + t + "」。");
                    }
                }
            }
            catch (BusinessException) { throw; }
            catch (Exception ex)
            {
                throw new BusinessException("备份文件已损坏或不是有效的 SQLite 数据库，无法恢复：" + ex.Message, ex);
            }
        }

        /// <summary>
        /// 从备份恢复（*.db）。恢复前会先自动备份当前数据库为 auto_beforeRestore_*.db。
        /// 成功后调用方必须提示用户重启程序（不做热恢复，界面缓存的 ID/状态全部失效）。
        /// </summary>
        public RestoreResult Restore(string backupFile)
        {
            if (string.IsNullOrWhiteSpace(backupFile) || !File.Exists(backupFile))
                throw new BusinessException("备份文件不存在：" + backupFile);
            if (string.Equals(Path.GetFullPath(backupFile), Path.GetFullPath(AppPaths.DbFile), StringComparison.OrdinalIgnoreCase))
                throw new BusinessException("不能把当前正在使用的数据库文件当作备份来恢复。");

            // ① 校验备份文件（先校验，避免无效备份污染安全备份流程）
            ValidateDatabaseFile(backupFile);

            // ② 恢复前先自动备份当前数据库（安全备份，不计入自动备份保留数）
            BackupResult safety = null;
            try
            {
                safety = CreateBackup(BackupKind.Safety, "恢复前安全备份");
                Logger.Warn("恢复前安全备份已生成：" + safety.Backup.FullPath);
            }
            catch (Exception ex)
            {
                throw new BusinessException("恢复已取消：无法在恢复前自动备份当前数据库。\r\n" + ex.Message, ex);
            }

            // ③ 挂起业务访问，用备份内容覆盖当前库（SQLite 在线备份 API，写入目标库连接）
            _db.Suspended = true;
            try
            {
                using (var src = new SQLiteConnection("Data Source=" + backupFile + ";Version=3;Read Only=True;Pooling=False;"))
                {
                    src.Open();
                    using (var dest = _db.OpenRaw())
                    {
                        src.BackupDatabase(dest, "main", "main", -1, null, 0);
                    }
                }
                _db.Suspended = false;
                // 若备份来自旧版本结构，恢复后执行迁移脚本升级到当前版本
                DatabaseInitializer.Initialize();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "从备份恢复失败：" + backupFile);
                // 尝试用安全备份回滚，避免用户处于半恢复状态
                string rollbackNote;
                try
                {
                    using (var src = new SQLiteConnection("Data Source=" + safety.Backup.FullPath + ";Version=3;Read Only=True;Pooling=False;"))
                    {
                        src.Open();
                        using (var dest = _db.OpenRaw())
                        {
                            src.BackupDatabase(dest, "main", "main", -1, null, 0);
                        }
                    }
                    _db.Suspended = false;
                    DatabaseInitializer.Initialize();
                    rollbackNote = "已自动回滚到恢复前的数据。";
                    Logger.Warn("恢复失败，已回滚到恢复前的数据。");
                }
                catch (Exception rollbackEx)
                {
                    Logger.Error(rollbackEx, "恢复失败且自动回滚失败");
                    rollbackNote = "自动回滚也失败了，请关闭程序后使用安全备份 " + safety.Backup.FileName + " 手动恢复。";
                }
                finally
                {
                    _db.Suspended = false;
                }
                throw new BusinessException("恢复失败：" + ex.Message + "\r\n" + rollbackNote, ex);
            }
            finally
            {
                _db.Suspended = false;
            }

            Logger.Warn("已从备份恢复：" + backupFile + "（恢复前安全备份：" + safety.Backup.FileName + "）");
            return new RestoreResult
            {
                SafetyBackupPath = safety.Backup.FullPath,
                Message = "恢复成功！\r\n\r\n已从备份恢复数据：" + Path.GetFileName(backupFile) +
                          "\r\n恢复前已自动备份当前数据库为：" + safety.Backup.FileName +
                          "\r\n\r\n请点击「确定」后重启程序，使所有界面和数据重新加载。"
            };
        }
    }
}
