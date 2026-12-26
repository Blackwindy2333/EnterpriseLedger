using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data;
using EnterpriseLedger.Services;
using EnterpriseLedger.UI;

namespace EnterpriseLedger
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            // ① 初始化日志（即使日志失败也不能阻断启动）
            try { Logger.Init(); } catch { }
            Logger.LogStartupInfo();

            // ② 全局异常钩子：界面线程异常 → 记录 + 友好提示；后台线程异常 → 记录
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch { }

            // ③ 创建 / 检查运行目录（失败则提示并退出）
            try
            {
                AppPaths.EnsureDirectories();
            }
            catch (Exception ex)
            {
                Logger.Fatal(ex, "创建运行目录失败，程序退出");
                Msg.Error(null, "程序无法启动：" + ex.Message);
                Logger.Shutdown();
                Environment.Exit(1);
                return;
            }

            // ④ 数据库初始化 / 自动迁移（失败则提示并退出）
            bool dbExisted = File.Exists(AppPaths.DbFile);
            bool backedUpBeforeMigration = false;
            try
            {
                DatabaseInitializer.Initialize(delegate
                {
                    Logger.Info("检测到待执行的数据库迁移，迁移前先自动备份当前数据库");
                    AppServices.Backups.AutoBackupOnStartup();
                    backedUpBeforeMigration = true;
                });
                Logger.Info("数据库初始化完成：" + AppPaths.DbFile);
            }
            catch (Exception ex)
            {
                Logger.Fatal(ex, "数据库初始化失败，程序退出");
                Msg.Error(null, "数据库初始化失败，程序无法启动。\r\n\r\n" + ex.Message +
                    "\r\n\r\n数据库文件：" + AppPaths.DbFile + "\r\n程序目录：" + AppPaths.BaseDir +
                    "\r\n请确认目录有写入权限；若数据库文件损坏，请从 Backup 目录恢复。");
                Logger.Shutdown();
                Environment.Exit(1);
                return;
            }

            // ⑤ 日志大小检查（超限时清理最旧的日志）
            try
            {
                long maxBytes = AppServices.Settings.GetLogMaxTotalBytes();
                LogCleanupService.Cleanup(maxBytes);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "启动日志清理失败");
            }

            // ⑥ 每次启动自动备份（首次启动尚无历史数据时跳过；备份失败不阻断启动）
            //    若本次启动已因“迁移前备份”创建过自动备份，则不再重复创建第二份
            if (dbExisted && !backedUpBeforeMigration)
            {
                try
                {
                    var result = AppServices.Backups.AutoBackupOnStartup();
                    if (result != null && !string.IsNullOrEmpty(result.Message)) Logger.Info(result.Message);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "启动自动备份失败");
                    Msg.Warn(null, "启动自动备份失败：" + ex.Message + "\r\n\r\n程序仍可正常使用，但建议检查 Backup 目录的写入权限与磁盘空间。");
                }
            }

            // ⑦ 主界面
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                Logger.Fatal(ex, "主循环异常退出");
                try { Msg.Error(null, "程序异常退出：" + ex.Message + "\r\n详细信息已写入 Logs 目录。"); } catch { }
            }

            // ⑧ 退出记录
            Logger.Info("程序退出");
            Logger.Shutdown();
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            try { Logger.Error(e.Exception, "未处理的界面线程异常"); } catch { }
            try
            {
                Msg.Error(null, "程序遇到一个错误，已记录到 Logs 目录：\r\n\r\n" + e.Exception.Message +
                    "\r\n\r\n当前操作可能尚未完成，请刷新界面并核对数据后再继续操作；如问题反复出现请联系维护人员。");
            }
            catch { }
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                var ex = e.ExceptionObject as Exception;
                string detail = "未处理的应用程序域异常（IsTerminating=" + e.IsTerminating + "）";
                if (ex != null) Logger.Fatal(ex, detail);
                else Logger.Fatal(new Exception(e.ExceptionObject == null ? "(null)" : e.ExceptionObject.ToString()), detail);
            }
            catch { }
        }
    }
}
