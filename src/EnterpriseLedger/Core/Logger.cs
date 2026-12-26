using System;
using System.IO;
using System.Reflection;
using System.Text;
using NLog;
using NLog.Config;
using NLog.Targets;

namespace EnterpriseLedger.Core
{
    /// <summary>
    /// NLog 封装：纯文件日志（不提供界面内查看）。
    /// 启动时优先加载程序目录下的 NLog.config；缺失或损坏时退化为内置的文件目标配置，保证日志始终可用。
    /// </summary>
    public static class Logger
    {
        private static readonly NLog.Logger _log = LogManager.GetCurrentClassLogger();
        private static bool _initialized;

        public const string LogLayout =
            "${longdate} | ${level:uppercase=true:padding=-5} | ${threadid:padding=3} | ${logger:shortName=true} | ${message}${onexception:inner= | EXCEPTION: ${exception:format=ToString}}";

        public static void Init()
        {
            if (_initialized) return;
            string cfg = Path.Combine(AppPaths.BaseDir, "NLog.config");
            try
            {
                if (File.Exists(cfg))
                {
                    LogManager.Setup().LoadConfigurationFromFile(cfg);
                }
                else
                {
                    ConfigureFallback("未找到 NLog.config");
                }
            }
            catch (Exception ex)
            {
                try { LogManager.Configuration = null; } catch { }
                ConfigureFallback("加载 NLog.config 失败: " + ex.Message);
            }
            _initialized = true;
        }

        /// <summary>内置兜底配置（与 NLog.config 等价）。</summary>
        private static void ConfigureFallback(string reason)
        {
            try
            {
                var config = new LoggingConfiguration();
                var target = new FileTarget("file")
                {
                    FileName = Path.Combine(AppPaths.LogsDir, "ledger-${shortdate}.log"),
                    Layout = LogLayout,
                    Encoding = new UTF8Encoding(false),
                    KeepFileOpen = false,
                    ConcurrentWrites = true,
                    ArchiveEvery = FileArchivePeriod.Day,
                    ArchiveNumbering = ArchiveNumberingMode.Sequence,
                    ArchiveFileName = Path.Combine(AppPaths.LogsDir, "ledger-${shortdate}.{#####}.log"),
                    MaxArchiveFiles = 365,
                    ArchiveAboveSize = 10L * 1024 * 1024
                };
                config.AddTarget(target);
                config.AddRule(LogLevel.Info, LogLevel.Fatal, target);
                LogManager.Configuration = config;
                _log.Warn("日志使用内置兜底配置（" + reason + "）");
            }
            catch
            {
                // 日志不可用不应阻断程序启动
            }
        }

        public static void Info(string message) { _log.Info(message); }
        public static void Warn(string message) { _log.Warn(message); }
        public static void Warn(Exception ex, string message) { _log.Warn(ex, message); }
        public static void Error(string message) { _log.Error(message); }
        public static void Error(Exception ex, string message) { _log.Error(ex, message); }
        public static void Fatal(Exception ex, string message) { _log.Fatal(ex, message); }

        public static string GetVersion()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var ver = asm.GetName().Version;
                string tf = "";
                var attr = (System.Runtime.Versioning.TargetFrameworkAttribute)Attribute.GetCustomAttribute(
                    asm, typeof(System.Runtime.Versioning.TargetFrameworkAttribute));
                if (attr != null) tf = "  TargetFramework=" + attr.FrameworkName;
                return (ver == null ? "?" : ver.ToString()) + tf;
            }
            catch
            {
                return "?";
            }
        }

        /// <summary>记录启动环境信息（Win7 排障必需：OS、CLR、是否 64 位进程、路径）。</summary>
        public static void LogStartupInfo()
        {
            _log.Info("========================================");
            _log.Info("企业台账系统 程序启动  版本=" + GetVersion());
            // 下面三行的格式与《部署到Win7》自检清单保持一致（OS = ... / 64bit进程 = False），请勿随意改字段名
            _log.Info("OS = " + Environment.OSVersion.VersionString + "（" + Environment.OSVersion.Platform + "）");
            _log.Info("CLR = " + Environment.Version + "  TargetFramework = " + GetTargetFramework());
            _log.Info("64bit进程 = " + Environment.Is64BitProcess);
            _log.Info("64bit系统 = " + Environment.Is64BitOperatingSystem);
            _log.Info("程序目录 = " + AppDomain.CurrentDomain.BaseDirectory);
            _log.Info("工作目录 = " + Environment.CurrentDirectory);
            _log.Info("启动时间 = " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _log.Info("========================================");
        }

        /// <summary>读取程序集的 TargetFrameworkAttribute（日志中用于确认运行时与编译目标一致）。</summary>
        private static string GetTargetFramework()
        {
            try
            {
                var attr = (System.Runtime.Versioning.TargetFrameworkAttribute)Attribute.GetCustomAttribute(
                    Assembly.GetExecutingAssembly(), typeof(System.Runtime.Versioning.TargetFrameworkAttribute));
                return attr == null ? "?" : attr.FrameworkName;
            }
            catch
            {
                return "?";
            }
        }

        public static void Shutdown()
        {
            try { LogManager.Shutdown(); } catch { }
        }
    }
}
