using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>备份（自动保留上限 / 手动备份 / 安全备份 / 恢复）与系统设置验收测试。</summary>
    public class BackupAndSettingsTests
    {
        /// <summary>用独立只读连接查看备份文件里的企业名称，验证快照内容（绕过当前库连接）。</summary>
        private static List<string> EnterpriseNamesIn(string dbFile)
        {
            var names = new List<string>();
            using (var conn = DbContext.OpenReadOnly(dbFile))
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Name FROM Enterprise ORDER BY Id";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read()) names.Add(r.GetString(0));
                }
            }
            return names;
        }

        private static string P(string dir, string name) { return Path.Combine(dir, name); }

        [Fact]
        public void Auto_backup_keeps_only_newest_max_autos_and_never_deletes_manual_or_safety()
        {
            using (var t = new TempLedger())
            {
                Data.NewEnterprise("备份期企业");
                var s = AppServices.Settings.GetSettings();
                s.MaxAutoBackupCount = 2;
                AppServices.Settings.Save(s);

                string dir = AppPaths.BackupDir;
                // 预置“更旧”的历史备份文件（文件名决定排序；内容无关，只参与自动保留数统计）
                File.WriteAllText(P(dir, "auto_20200101_010101.db"), "old-auto-1");
                File.WriteAllText(P(dir, "auto_20200102_010101.db"), "old-auto-2");
                File.WriteAllText(P(dir, "manual_20190101_010101.db"), "manual-keep");
                File.WriteAllText(P(dir, "auto_beforeRestore_20181231_235959.db"), "safety-keep");
                File.WriteAllText(P(dir, "unrelated.db"), "not-a-backup");

                BackupResult r = AppServices.Backups.AutoBackupOnStartup();
                Assert.NotNull(r);
                Assert.NotNull(r.Backup);
                Assert.Equal(BackupKind.Auto, r.Backup.Kind);
                Assert.StartsWith("auto_", r.Backup.FileName);
                Assert.True(File.Exists(r.Backup.FullPath));

                // 3 份自动备份（2 旧 + 1 新）超过上限 2 → 仅删除最旧的 1 份
                Assert.Single(r.AutoDeleted);
                Assert.Equal("auto_20200101_010101.db", r.AutoDeleted[0].FileName);
                Assert.Contains("清理 1 份", r.Message);
                Assert.False(File.Exists(P(dir, "auto_20200101_010101.db")));
                Assert.True(File.Exists(P(dir, "auto_20200102_010101.db")));
                // 手动备份 / 恢复前安全备份 / 非备份文件 一律不动
                Assert.True(File.Exists(P(dir, "manual_20190101_010101.db")));
                Assert.True(File.Exists(P(dir, "auto_beforeRestore_20181231_235959.db")));
                Assert.True(File.Exists(P(dir, "unrelated.db")));

                var list = AppServices.Backups.ListBackups();
                Assert.Equal(2, list.Count(b => b.Kind == BackupKind.Auto));
                Assert.Equal(1, list.Count(b => b.Kind == BackupKind.Manual));
                Assert.Equal(1, list.Count(b => b.Kind == BackupKind.Safety));
                Assert.DoesNotContain(list, b => b.FileName == "unrelated.db");

                // 新生成的备份是当前库的有效快照，可读到已保存的企业
                Assert.Contains("备份期企业", EnterpriseNamesIn(r.Backup.FullPath));

                // 新建的自动备份被记录在列表中，且排在旧自动备份（2020 年）之前
                var autos = list.Where(b => b.Kind == BackupKind.Auto).ToList();
                Assert.Equal(r.Backup.FileName, autos[0].FileName);
                Assert.Equal("auto_20200102_010101.db", autos[1].FileName);
                Assert.True(autos[0].SizeBytes > 0);
                Assert.Equal("自动备份", autos[0].TypeText);

                // 第二次自动备份：自动数 2 → 3 → 仍只保留最新的 2 份，最旧（2020-01-02）被清理
                BackupResult r2 = AppServices.Backups.AutoBackupOnStartup();
                Assert.Single(r2.AutoDeleted);
                Assert.Equal("auto_20200102_010101.db", r2.AutoDeleted[0].FileName);
                Assert.Equal(2, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Auto));
                Assert.True(File.Exists(P(dir, "manual_20190101_010101.db")));
                Assert.True(File.Exists(P(dir, "auto_beforeRestore_20181231_235959.db")));
            }
        }

        [Fact]
        public void First_launch_without_database_skips_startup_auto_backup()
        {
            using (var t = new TempLedger(initialize: false))
            {
                AppPaths.EnsureDirectories();
                Assert.False(File.Exists(AppPaths.DbFile));
                Assert.Null(AppServices.Backups.AutoBackupOnStartup());
                Assert.Empty(Directory.GetFiles(AppPaths.BackupDir, "*.db"));
            }
        }

        [Fact]
        public void Manual_backup_survives_changes_and_restore_reverts_data_with_a_safety_backup_and_restart_hint()
        {
            using (var t = new TempLedger())
            {
                Data.NewEnterprise("恢复前企业");

                BackupResult manual = AppServices.Backups.ManualBackup();
                Assert.NotNull(manual.Backup);
                Assert.Equal(BackupKind.Manual, manual.Backup.Kind);
                Assert.StartsWith("manual_", manual.Backup.FileName);
                Assert.True(File.Exists(manual.Backup.FullPath));
                Assert.Contains("恢复前企业", EnterpriseNamesIn(manual.Backup.FullPath));

                // 手动备份之后继续修改：新增一家企业、改掉原有企业的备注、增加一个楼层
                Data.NewEnterprise("恢复后新增企业");
                var original = AppServices.Enterprises.GetAll().Single(e => e.Name == "恢复前企业");
                original.Remark = "已修改备注";
                AppServices.Enterprises.Save(original);
                Data.NewFloor("恢复后新增楼层", 10m, 5m, 1);
                Assert.Equal(2, AppServices.Enterprises.GetAll().Count);

                // 手动备份不计入自动备份保留数：设为 1 后生成自动备份，手动备份仍在
                var s = AppServices.Settings.GetSettings();
                s.MaxAutoBackupCount = 1;
                AppServices.Settings.Save(s);
                AppServices.Backups.AutoBackupOnStartup();
                Assert.True(File.Exists(manual.Backup.FullPath));
                Assert.Equal(1, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Manual));

                RestoreResult restore = AppServices.Backups.Restore(manual.Backup.FullPath);

                // 文案：恢复成功 + 重启提示 + 安全备份文件名
                Assert.Contains("恢复成功", restore.Message);
                Assert.Contains("重启程序", restore.Message);
                Assert.StartsWith("auto_beforeRestore_", Path.GetFileName(restore.SafetyBackupPath));
                Assert.True(File.Exists(restore.SafetyBackupPath));

                // 安全备份里保存的是「恢复前」的状态（含新增企业、修改后的备注、新增楼层）
                Assert.Contains("恢复后新增企业", EnterpriseNamesIn(restore.SafetyBackupPath));
                Assert.DoesNotContain("恢复后新增楼层", EnterpriseNamesIn(restore.SafetyBackupPath));
                using (var conn = DbContext.OpenReadOnly(restore.SafetyBackupPath))
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Remark FROM Enterprise WHERE Name='恢复前企业'";
                    Assert.Equal("已修改备注", Convert.ToString(cmd.ExecuteScalar()));
                    cmd.CommandText = "SELECT COUNT(*) FROM Floor WHERE Name='恢复后新增楼层'";
                    Assert.Equal(1L, Convert.ToInt64(cmd.ExecuteScalar()));
                }

                // 恢复后的当前库回到手动备份时的状态
                var after = AppServices.Enterprises.GetAll();
                Assert.Single(after);
                Assert.Equal("恢复前企业", after[0].Name);
                Assert.Equal("测试备注", after[0].Remark);
                Assert.Empty(AppServices.Floors.GetAll());
                Assert.Contains("恢复前企业", EnterpriseNamesIn(AppPaths.DbFile));

                // 恢复会把包含「系统设置」在内的整库数据都带回备份时的状态：自动备份上限回到 10
                Assert.Equal(10, AppServices.Settings.GetSettings().MaxAutoBackupCount);

                // 安全备份出现在列表里，且生成新自动备份时不会被自动清理（重新把自动保留上限设为 1 再验证）
                var safetyInfo = AppServices.Backups.ListBackups().Single(b => b.Kind == BackupKind.Safety);
                Assert.Equal(Path.GetFileName(restore.SafetyBackupPath), safetyInfo.FileName);
                Assert.Equal("恢复前安全备份", safetyInfo.TypeText);

                var s2 = AppServices.Settings.GetSettings();
                s2.MaxAutoBackupCount = 1;
                AppServices.Settings.Save(s2);
                // 恢复前那次自动备份（1 份）仍在备份目录里
                Assert.Equal(1, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Auto));

                BackupResult auto = AppServices.Backups.AutoBackupOnStartup();
                Assert.NotNull(auto);
                Assert.DoesNotContain(auto.AutoDeleted, b => b.Kind == BackupKind.Safety);
                Assert.Single(auto.AutoDeleted); // 只清理了恢复前生成的那份自动备份
                Assert.True(File.Exists(restore.SafetyBackupPath));
                Assert.Equal(1, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Safety));
                Assert.Equal(1, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Manual));
                Assert.Equal(1, AppServices.Backups.ListBackups().Count(b => b.Kind == BackupKind.Auto));

                // 手动删除安全备份后文件消失（DeleteBackup 可用）
                AppServices.Backups.DeleteBackup(safetyInfo);
                Assert.False(File.Exists(restore.SafetyBackupPath));
            }
        }

        [Fact]
        public void Restore_rejects_invalid_files_without_creating_a_safety_backup_or_touching_current_data()
        {
            using (var t = new TempLedger())
            {
                Data.NewEnterprise("保持原样企业");
                string dir = AppPaths.BackupDir;

                // ① 文件过短
                string shortFile = P(dir, "short.db");
                File.WriteAllText(shortFile, "abc");
                var ex1 = Assert.Throws<BusinessException>(() => AppServices.Backups.Restore(shortFile));
                Assert.Contains("文件过短", ex1.Message);

                // ② 文件头不是 SQLite
                string textFile = P(dir, "notdb.db");
                File.WriteAllText(textFile, "this is definitely not a sqlite database file at all");
                var ex2 = Assert.Throws<BusinessException>(() => AppServices.Backups.Restore(textFile));
                Assert.Contains("文件头校验失败", ex2.Message);

                // ③ 是合法 SQLite 但缺少本系统数据表
                string foreignDb = P(dir, "foreign.db");
                using (var conn = new SQLiteConnection("Data Source=" + foreignDb + ";Version=3;Pooling=False;"))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "CREATE TABLE Foo(Id INTEGER PRIMARY KEY, Val TEXT); INSERT INTO Foo(Val) VALUES('x');";
                        cmd.ExecuteNonQuery();
                    }
                }
                var ex3 = Assert.Throws<BusinessException>(() => AppServices.Backups.Restore(foreignDb));
                Assert.Contains("缺少数据表", ex3.Message);

                // ④ 当前正在使用的数据库不能当作备份来恢复
                var ex4 = Assert.Throws<BusinessException>(() => AppServices.Backups.Restore(AppPaths.DbFile));
                Assert.Contains("不能把当前正在使用的数据库文件当作备份来恢复", ex4.Message);

                // ⑤ 不存在的文件
                var ex5 = Assert.Throws<BusinessException>(() => AppServices.Backups.Restore(P(dir, "no_such.db")));
                Assert.Contains("备份文件不存在", ex5.Message);

                // 以上失败均不得生成安全备份、不得改动当前数据
                Assert.DoesNotContain(AppServices.Backups.ListBackups(), b => b.Kind == BackupKind.Safety);
                Assert.Empty(Directory.GetFiles(dir, "auto_beforeRestore_*.db"));
                Assert.Single(AppServices.Enterprises.GetAll());
                Assert.Equal("保持原样企业", AppServices.Enterprises.GetAll()[0].Name);

                // ⑥ 删除备份目录之外的文件被拒绝（防误删）
                string outside = P(t.Root, "outside.db");
                File.WriteAllText(outside, "do-not-delete");
                var outsideInfo = new BackupInfo { FileName = "outside.db", FullPath = outside, Kind = BackupKind.Manual };
                var ex6 = Assert.Throws<BusinessException>(() => AppServices.Backups.DeleteBackup(outsideInfo));
                Assert.Contains("只能删除备份目录中的备份文件", ex6.Message);
                Assert.True(File.Exists(outside));

                // ⑦ 删除不存在的备份文件给出友好提示
                var missingInfo = new BackupInfo { FileName = "gone.db", FullPath = P(dir, "gone.db"), Kind = BackupKind.Manual };
                var ex7 = Assert.Throws<BusinessException>(() => AppServices.Backups.DeleteBackup(missingInfo));
                Assert.Contains("备份文件不存在", ex7.Message);
            }
        }

        [Fact]
        public void Settings_defaults_save_roundtrip_and_boundary_validation()
        {
            using (var t = new TempLedger())
            {
                var d = AppServices.Settings.GetSettings();
                Assert.Equal(10, d.MaxAutoBackupCount);
                Assert.Equal(33554432L, d.LogMaxTotalBytes);
                Assert.Equal(30, d.RemindAdvanceDays);

                // 合法值保存后读回一致
                var s = AppServices.Settings.GetSettings();
                s.MaxAutoBackupCount = 3;
                s.LogMaxTotalBytes = 5L * 1024 * 1024;
                s.RemindAdvanceDays = 15;
                AppServices.Settings.Save(s);
                var loaded = AppServices.Settings.GetSettings();
                Assert.Equal(3, loaded.MaxAutoBackupCount);
                Assert.Equal(5L * 1024 * 1024, loaded.LogMaxTotalBytes);
                Assert.Equal(15, loaded.RemindAdvanceDays);

                // 非法值：保存被拒绝，且不污染已保存的设置
                var bad = AppServices.Settings.GetSettings(); bad.MaxAutoBackupCount = 0;
                var e1 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("1 ~ 999", e1.Message);
                bad = AppServices.Settings.GetSettings(); bad.MaxAutoBackupCount = 1000;
                var e2 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("1 ~ 999", e2.Message);
                bad = AppServices.Settings.GetSettings(); bad.LogMaxTotalBytes = 0; // UI 上为 0 MB
                var e3 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("不能小于 1 MB", e3.Message);
                bad = AppServices.Settings.GetSettings(); bad.LogMaxTotalBytes = 1025L * 1024 * 1024;
                var e4 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("不能大于 1024 MB", e4.Message);
                bad = AppServices.Settings.GetSettings(); bad.RemindAdvanceDays = -1;
                var e5 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("0 ~ 365", e5.Message);
                bad = AppServices.Settings.GetSettings(); bad.RemindAdvanceDays = 366;
                var e6 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(bad));
                Assert.Contains("0 ~ 365", e6.Message);
                var afterBad = AppServices.Settings.GetSettings();
                Assert.Equal(3, afterBad.MaxAutoBackupCount);
                Assert.Equal(5L * 1024 * 1024, afterBad.LogMaxTotalBytes);
                Assert.Equal(15, afterBad.RemindAdvanceDays);

                // 静态 Validate 的字节级边界
                Assert.Throws<BusinessException>(() => SettingService.Validate(new AppSettings { MaxAutoBackupCount = 1, LogMaxTotalBytes = 1024L * 1024 - 1, RemindAdvanceDays = 0 }));
                Assert.Throws<BusinessException>(() => SettingService.Validate(new AppSettings { MaxAutoBackupCount = 1, LogMaxTotalBytes = 1024L * 1024 * 1024 + 1, RemindAdvanceDays = 0 }));
                SettingService.Validate(new AppSettings { MaxAutoBackupCount = 1, LogMaxTotalBytes = 1024L * 1024, RemindAdvanceDays = 0 });
                SettingService.Validate(new AppSettings { MaxAutoBackupCount = 999, LogMaxTotalBytes = 1024L * 1024 * 1024, RemindAdvanceDays = 365 });

                // 边界值可保存
                var edge = AppServices.Settings.GetSettings();
                edge.MaxAutoBackupCount = 999; edge.LogMaxTotalBytes = 1024L * 1024 * 1024; edge.RemindAdvanceDays = 0;
                AppServices.Settings.Save(edge);
                var edgeLoaded = AppServices.Settings.GetSettings();
                Assert.Equal(999, edgeLoaded.MaxAutoBackupCount);
                Assert.Equal(1024L * 1024 * 1024, edgeLoaded.LogMaxTotalBytes);
                Assert.Equal(0, edgeLoaded.RemindAdvanceDays);
            }
        }
    }
}
