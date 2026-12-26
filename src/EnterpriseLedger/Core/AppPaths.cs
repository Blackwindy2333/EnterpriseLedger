using System;
using System.IO;

namespace EnterpriseLedger.Core
{
    /// <summary>
    /// 运行时路径集中管理。
    /// 一切路径以程序所在目录（AppDomain.CurrentDomain.BaseDirectory）为基准，
    /// 禁止使用 Environment.CurrentDirectory（会被快捷方式 / 工作目录影响）。
    /// </summary>
    public static class AppPaths
    {
        private static string _baseDirOverride;

        /// <summary>程序目录。测试可通过 OverrideBaseDir 临时重定向到隔离目录。</summary>
        public static string BaseDir
        {
            get
            {
                return string.IsNullOrEmpty(_baseDirOverride)
                    ? AppDomain.CurrentDomain.BaseDirectory
                    : _baseDirOverride;
            }
        }

        public static string DataDir { get { return Path.Combine(BaseDir, "Data"); } }
        public static string BackupDir { get { return Path.Combine(BaseDir, "Backup"); } }
        public static string LogsDir { get { return Path.Combine(BaseDir, "Logs"); } }
        public static string ExportDir { get { return Path.Combine(BaseDir, "Export"); } }
        public static string DbFile { get { return Path.Combine(DataDir, "ledger.db"); } }

        /// <summary>仅供自动化测试使用：把运行时基准目录重定向到隔离目录；传 null 恢复为程序目录。</summary>
        public static void OverrideBaseDir(string path)
        {
            _baseDirOverride = path;
        }

        /// <summary>首次启动自动创建 Data / Backup / Logs / Export 四个目录；失败时抛出带友好说明的异常。</summary>
        public static void EnsureDirectories()
        {
            foreach (var dir in new[] { DataDir, BackupDir, LogsDir, ExportDir })
            {
                try
                {
                    if (!Directory.Exists(dir))
                        Directory.CreateDirectory(dir);
                }
                catch (Exception ex)
                {
                    throw new IOException(
                        "无法创建程序目录：" + dir + "。\r\n请确认程序所在目录有写入权限（不要放在 C:\\Program Files 下）。\r\n原因：" + ex.Message,
                        ex);
                }
            }
        }
    }
}
