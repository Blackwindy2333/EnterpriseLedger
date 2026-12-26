using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Reflection;
using System.Text.RegularExpressions;
using EnterpriseLedger.Core;

namespace EnterpriseLedger.Data
{
    /// <summary>
    /// 数据库初始化 / 迁移。
    /// 脚本命名约定：Sql\V{版本号}__{说明}.sql（嵌入资源），按版本号从小到大执行，
    /// 已执行到的版本记录在 SQLite 的 PRAGMA user_version 中。
    /// 版本 0 = 全新数据库；当前只有 V1。
    /// </summary>
    public static class DatabaseInitializer
    {
        /// <param name="beforeMigration">
        /// 可选回调：检测到已有数据库需要执行迁移时，在执行任何迁移脚本之前调用（用于迁移前自动备份）。
        /// 回调抛出的异常会中止迁移，避免在没有任何安全备份的情况下改动旧库。
        /// </param>
        public static bool Initialize(Action beforeMigration = null)
        {
            bool isNew = !System.IO.File.Exists(AppPaths.DbFile);
            if (isNew)
                SQLiteConnection.CreateFile(AppPaths.DbFile);

            int current;
            using (var conn = new SQLiteConnection("Data Source=" + AppPaths.DbFile + ";Version=3;Pooling=False;"))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA user_version;";
                    current = Convert.ToInt32(cmd.ExecuteScalar());
                }

                if (!isNew && current == 0)
                {
                    // 老库但没有版本号：检查是否已经有表（只可能是极早期版本），避免重复建表
                    bool hasTable;
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Enterprise';";
                        hasTable = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
                    }
                    if (hasTable)
                        throw new BusinessException("数据库版本信息缺失（user_version=0），无法判断结构版本。\r\n请从 Backup 目录恢复最近一次备份后重试。");
                }

                var migrations = LoadMigrations();
                int latestVersion = migrations[migrations.Count - 1].Version;
                if (current > latestVersion)
                    throw new BusinessException("数据库结构版本（V" + current + "）高于当前程序支持的版本（V" + latestVersion + "）。\r\n请使用更新版本的程序打开该数据库，或从 Backup 目录恢复与此程序版本匹配的备份。");

                bool needsMigration = false;
                foreach (var m in migrations)
                {
                    if (m.Version > current) { needsMigration = true; break; }
                }
                // 已有数据库升级前先自动备份一次（由调用方注入备份逻辑），防止迁移中途失败后旧数据无退路
                if (needsMigration && !isNew && beforeMigration != null)
                    beforeMigration();

                foreach (var m in migrations)
                {
                    if (m.Version <= current) continue;
                    Logger.Info("执行数据库迁移脚本：V" + m.Version + " " + m.Name);
                    using (var tx = conn.BeginTransaction())
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = m.Sql;
                            cmd.ExecuteNonQuery();
                        }
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = "PRAGMA user_version = " + m.Version + ";";
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                    current = m.Version;
                    Logger.Info("数据库迁移完成：user_version=" + current);
                }
            }

            if (isNew)
                Logger.Info("数据库文件已创建并完成初始化：" + AppPaths.DbFile);
            else
                Logger.Info("数据库已打开：" + AppPaths.DbFile + "（user_version=" + current + "）");
            return isNew;
        }

        private class Migration
        {
            public int Version;
            public string Name;
            public string Sql;
        }

        private static List<Migration> LoadMigrations()
        {
            var asm = Assembly.GetExecutingAssembly();
            var list = new List<Migration>();
            foreach (string res in asm.GetManifestResourceNames())
            {
                // 形如 EnterpriseLedger.Sql.V1__init.sql
                var m = Regex.Match(res, @"\.Sql\.V(\d+)__([^.]+)\.sql$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string sql;
                using (var stream = asm.GetManifestResourceStream(res))
                using (var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8))
                    sql = reader.ReadToEnd();
                list.Add(new Migration { Version = int.Parse(m.Groups[1].Value), Name = m.Groups[2].Value, Sql = sql });
            }
            list.Sort(delegate(Migration a, Migration b) { return a.Version.CompareTo(b.Version); });
            if (list.Count == 0)
                throw new InvalidOperationException("程序集中未找到任何数据库迁移脚本（Sql\\V{n}__*.sql）。");
            return list;
        }
    }
}
