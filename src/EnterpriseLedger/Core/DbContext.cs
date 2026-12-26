using System;
using System.Data.SQLite;

namespace EnterpriseLedger.Core
{
    /// <summary>
    /// 数据库连接工厂。
    /// 约定：每次操作「开连接 → 执行 → 关闭」；不长期持有连接，便于备份 / 恢复时直接复制文件。
    /// 参数全部走参数化查询（见各 Repository）。
    /// </summary>
    public class DbContext
    {
        public const string DbFileName = "ledger.db";
        public const int SchemaVersion = 1;

        /// <summary>备份 / 恢复期间挂起所有正常数据库访问。</summary>
        public bool Suspended { get; set; }

        /// <summary>
        /// 连接串：
        /// Journal Mode=Delete（不用 WAL，保证单文件可直接复制备份）；
        /// Synchronous=Full（断电安全优先）；
        /// Foreign Keys=True（配合 Open() 中的 PRAGMA 双保险）；
        /// Pooling=False（避免连接池占用文件句柄）。
        /// </summary>
        public string ConnectionString
        {
            get
            {
                // 用连接串构造器转义路径（路径里出现分号、引号、等号时也不会破坏连接串）
                var csb = new SQLiteConnectionStringBuilder
                {
                    DataSource = AppPaths.DbFile,
                    Version = 3,
                    JournalMode = SQLiteJournalModeEnum.Delete,
                    SyncMode = SynchronizationModes.Full,
                    ForeignKeys = true,
                    Pooling = false
                };
                return csb.ConnectionString;
            }
        }

        public SQLiteConnection Open()
        {
            if (Suspended)
                throw new InvalidOperationException("数据库正在恢复中，操作已挂起。");

            return OpenRaw();
        }

        /// <summary>绕过「恢复中挂起」标记打开连接，仅供备份 / 恢复 / 迁移等内部维护使用。</summary>
        public SQLiteConnection OpenRaw()
        {
            var conn = new SQLiteConnection(ConnectionString);
            try
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
                    cmd.ExecuteNonQuery();
                }
                return conn;
            }
            catch
            {
                conn.Dispose(); // 打开或设置 PRAGMA 失败时不泄漏连接/文件句柄
                throw;
            }
        }

        /// <summary>以只读方式打开任意 SQLite 文件（用于校验备份文件）。</summary>
        public static SQLiteConnection OpenReadOnly(string filePath)
        {
            var csb = new SQLiteConnectionStringBuilder
            {
                DataSource = filePath,
                Version = 3,
                ReadOnly = true,
                Pooling = false
            };
            var conn = new SQLiteConnection(csb.ConnectionString);
            try
            {
                conn.Open();
                return conn;
            }
            catch
            {
                conn.Dispose();
                throw;
            }
        }

        /// <summary>对当前数据库执行一条无参 SQL（内部维护用）。</summary>
        public void ExecuteNonQuery(string sql)
        {
            using (var conn = Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        public object ExecuteScalar(string sql)
        {
            using (var conn = Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                return cmd.ExecuteScalar();
            }
        }
    }
}
