using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using EnterpriseLedger.UI;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>
    /// 高 DPI 适配的回归守卫：
    /// 1) App.config 开启 WinForms 的 PerMonitorV2 运行时 DPI 感知，清单里不写任何 DPI 节点（Win7 兼容）；
    /// 2) 窗体在控件树搭完后按 96 DPI 设计基准自动缩放；96 DPI 下保持设计尺寸不变。
    /// </summary>
    public class DpiScalingTests
    {
        private static string FindSourceFile(string relative)
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            return null;
        }

        [Fact]
        public void AppConfig_EnablesPerMonitorV2_AndManifest_HasNoDpiNode()
        {
            var config = FindSourceFile(Path.Combine("src", "EnterpriseLedger", "App.config"));
            var manifest = FindSourceFile(Path.Combine("src", "EnterpriseLedger", "app.manifest"));
            Assert.True(config != null, "找不到 src\\EnterpriseLedger\\App.config");
            Assert.True(manifest != null, "找不到 src\\EnterpriseLedger\\app.manifest");

            string cfg = File.ReadAllText(config);
            Assert.Contains("System.Windows.Forms.ApplicationConfigurationSection", cfg);
            Assert.Matches("(?i)DpiAwareness\"\\s+value\\s*=\\s*\"PerMonitorV2\"", cfg);

            string mf = File.ReadAllText(manifest);
            // 清单里不得声明任何 DPI 感知节点：由 App.config 在运行时按系统版本设置
            // （Win10 1703+ 为 PerMonitorV2，Win8.1 为 PerMonitor，Win7/8 回落 System DPI aware）。
            Assert.DoesNotMatch(new Regex("dpiAware", RegexOptions.IgnoreCase), mf);
            Assert.Contains("{35138b9a-5d96-4fbd-8e2d-a2440225f93a}", mf.ToLowerInvariant());
        }

        [Fact]
        public void ApplyForm_ScalesOnLoad_AndKeepsDesignSizeAt96Dpi()
        {
            Exception error = null;
            var thread = new Thread(delegate()
            {
                try
                {
                    using (var form = new Form())
                    {
                        Theme.ApplyForm(form);
                        form.ClientSize = new Size(800, 600);
                        var panel = new Panel { Location = new Point(20, 30), Size = new Size(200, 100) };
                        form.Controls.Add(panel);
                        form.Show();
                        Application.DoEvents();

                        if (form.DeviceDpi <= 96)
                        {
                            // 96 DPI（含未感知进程的虚拟化视图）：不做任何缩放，保持设计尺寸。
                            Assert.Equal(new Size(800, 600), form.ClientSize);
                            Assert.Equal(new Rectangle(20, 30, 200, 100), panel.Bounds);
                            // 再调用一次也不应重复缩放。
                            Theme.ScaleFormForDpi(form);
                            Application.DoEvents();
                            Assert.Equal(new Size(800, 600), form.ClientSize);
                            Assert.Equal(new Rectangle(20, 30, 200, 100), panel.Bounds);
                        }
                        else
                        {
                            // 进程本身 DPI 感知且在非 96 DPI 屏幕上：按 DPI/96 等比放大。
                            double factor = form.DeviceDpi / 96.0;
                            Assert.True(form.ClientSize.Width >= (int)(800 * factor) - 2,
                                "客户区应被放大：" + form.ClientSize.Width + " @ " + form.DeviceDpi + " DPI");
                            Assert.True(panel.Width >= (int)(200 * factor) - 2,
                                "子控件应被放大：" + panel.Width + " @ " + form.DeviceDpi + " DPI");
                        }
                        form.Close();
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(15000), "DPI 缩放测试超时");
            if (error != null) throw new Exception("DPI 缩放测试失败：" + error, error);
        }
    }
}
