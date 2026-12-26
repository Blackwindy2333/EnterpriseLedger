using System;
using System.Drawing;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.UI
{
    /// <summary>系统设置：最大自动备份数量、日志总大小上限、提前提醒天数。</summary>
    public class SettingsForm : Form
    {
        private NumericUpDown _numBackup, _numLogMB, _numAdvance;
        private Label _lblBackupTip, _lblLogTip, _lblAdvanceTip, _lblStatus;
        private Button _btnSave, _btnCancel, _btnRestoreDefault;
        private bool _loadFailed;

        public SettingsForm()
        {
            Theme.ApplyDialogForm(this, "系统设置", 660, 520);
            BuildUi();
            Load += delegate { LoadSettings(); };
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.WindowBack;
            root.Padding = new Padding(16, 12, 16, 10);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var card = new TableLayoutPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.BackColor = Color.White;
            card.Padding = new Padding(14, 12, 14, 12);
            card.Margin = new Padding(0, 0, 0, 8);
            card.ColumnCount = 3;
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210F));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            card.RowCount = 3;
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));

            // 1) 最大自动备份数量
            var l1 = MakeTitle("最大自动备份数量（份）", "每次启动自动生成一份 auto_ 备份，超出上限时自动清理最旧的自动备份。");
            _numBackup = MakeNumeric(1, 999, 0);
            _lblBackupTip = MakeTip("范围 1 ~ 999，默认 10。手动备份（manual_）与恢复前安全备份（auto_beforeRestore_）不计入此数量，也不会被自动清理。");
            card.Controls.Add(l1, 0, 0);
            card.Controls.Add(_numBackup, 1, 0);
            card.Controls.Add(_lblBackupTip, 2, 0);

            // 2) 日志总大小上限
            var l2 = MakeTitle("日志总大小上限（MB）", "Logs 目录下日志文件的总大小上限，超过后自动清理最早的日志。");
            _numLogMB = MakeNumeric(1, 1024, 0);
            _lblLogTip = MakeTip("范围 1 ~ 1024 MB（整数），默认 32 MB。超限时按文件时间清理最旧的日志；当天正在写入的日志不会被删除。");
            card.Controls.Add(l2, 0, 1);
            card.Controls.Add(_numLogMB, 1, 1);
            card.Controls.Add(_lblLogTip, 2, 1);

            // 3) 提前提醒天数
            var l3 = MakeTitle("提前提醒天数（天）", "交租日与合同到期日前多少天开始进入提醒。");
            _numAdvance = MakeNumeric(0, 365, 0);
            _lblAdvanceTip = MakeTip("范围 0 ~ 365 天，默认 30 天。0 表示仅在交租日 / 到期日当天开始提醒；已过交租日仍未收齐租金的，始终提醒。");
            card.Controls.Add(l3, 0, 2);
            card.Controls.Add(_numAdvance, 1, 2);
            card.Controls.Add(_lblAdvanceTip, 2, 2);

            // 让三行描述可换行显示
            foreach (Control c in new Control[] { _lblBackupTip, _lblLogTip, _lblAdvanceTip })
            {
                var lbl = (Label)c;
                lbl.AutoEllipsis = false;
                lbl.AutoSize = false;
                lbl.Dock = DockStyle.Fill;
                lbl.Padding = new Padding(8, 6, 8, 6);
                lbl.UseCompatibleTextRendering = true;
            }
            root.Controls.Add(card, 0, 0);

            var notice = new Panel();
            notice.Dock = DockStyle.Fill;
            notice.BackColor = Theme.PrimaryLight;
            notice.Padding = new Padding(10, 4, 10, 4);
            notice.Margin = new Padding(0, 0, 0, 6);
            var lblNotice = new Label();
            lblNotice.Dock = DockStyle.Fill;
            lblNotice.TextAlign = ContentAlignment.MiddleLeft;
            lblNotice.ForeColor = Theme.PrimaryDark;
            lblNotice.Font = Theme.SmallFont;
            lblNotice.Text = "保存后立即写入数据库。提前提醒天数在保存后立即重新计算顶部提醒；最大自动备份数量在下次启动自动备份时生效；日志上限在后续写日志时生效。";
            notice.Controls.Add(lblNotice);
            root.Controls.Add(notice, 0, 1);

            _lblStatus = new Label();
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatus.ForeColor = Theme.TextMuted;
            _lblStatus.Font = Theme.SmallFont;
            _lblStatus.Text = "";
            root.Controls.Add(_lblStatus, 0, 2);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.Margin = new Padding(0);
            _btnCancel = Theme.MakeButton("取消", false, 92);
            _btnCancel.Margin = new Padding(8, 6, 0, 0);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnSave = Theme.MakeButton("保存设置", true, 112);
            _btnSave.Margin = new Padding(8, 6, 0, 0);
            _btnSave.Click += OnSaveClick;
            _btnRestoreDefault = Theme.MakeButton("恢复默认值", false, 112);
            _btnRestoreDefault.Margin = new Padding(8, 6, 0, 0);
            _btnRestoreDefault.Click += delegate
            {
                _numBackup.Value = AppSettingKeys.DefaultMaxAutoBackupCount;
                _numLogMB.Value = AppSettingKeys.DefaultLogMaxTotalBytes / (1024m * 1024m);
                _numAdvance.Value = AppSettingKeys.DefaultRemindAdvanceDays;
                _lblStatus.Text = "已填入默认值，点击「保存设置」后才会生效。";
            };
            bar.Controls.Add(_btnCancel);
            bar.Controls.Add(_btnSave);
            bar.Controls.Add(_btnRestoreDefault);
            CancelButton = _btnCancel;
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
        }

        private static Label MakeTitle(string title, string desc)
        {
            var l = new Label();
            l.Text = title + "\r\n" + desc;
            l.Dock = DockStyle.Fill;
            l.Font = Theme.SmallFont;
            l.ForeColor = Theme.TextMain;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Margin = new Padding(0, 0, 8, 0);
            l.UseCompatibleTextRendering = true;
            l.AutoEllipsis = false;
            return l;
        }

        private static NumericUpDown MakeNumeric(decimal min, decimal max, int decimals)
        {
            var n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.DecimalPlaces = decimals;
            n.ThousandsSeparator = false;
            n.Font = Theme.BaseFont;
            n.TextAlign = HorizontalAlignment.Right;
            n.Dock = DockStyle.Fill;
            n.Margin = new Padding(8, 16, 8, 16);
            return n;
        }

        private static Label MakeTip(string text)
        {
            var l = new Label();
            l.Text = text;
            l.Font = Theme.SmallFont;
            l.ForeColor = Theme.TextMuted;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Dock = DockStyle.Fill;
            l.Margin = new Padding(6, 0, 0, 0);
            return l;
        }

        private void LoadSettings()
        {
            try
            {
                AppSettings s = AppServices.Settings.GetSettings();
                _numBackup.Value = Clamp(s.MaxAutoBackupCount, _numBackup.Minimum, _numBackup.Maximum);
                _numLogMB.Value = Clamp((decimal)Math.Round(s.LogMaxTotalMB, 0), _numLogMB.Minimum, _numLogMB.Maximum);
                _numAdvance.Value = Clamp(s.RemindAdvanceDays, _numAdvance.Minimum, _numAdvance.Maximum);
                _lblStatus.Text = "当前设置已加载。";
            }
            catch (Exception ex)
            {
                // 加载失败时禁用保存/恢复默认值，避免把控件初始值（1 份、1 MB、0 天）当成用户选择写回数据库覆盖原设置。
                _loadFailed = true;
                _btnSave.Enabled = false;
                _btnRestoreDefault.Enabled = false;
                _lblStatus.Text = "设置加载失败，当前不能保存；请关闭后重试。";
                Logger.Error(ex, "加载系统设置失败");
                Msg.Error(this, "加载系统设置失败：" + ex.Message);
            }
        }

        private static decimal Clamp(decimal v, decimal min, decimal max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_loadFailed)
            {
                Msg.Warn(this, "系统设置未能成功加载，本次不能保存，以免用默认值覆盖原有设置。请关闭窗口后重试。");
                return;
            }
            var s = new AppSettings
            {
                MaxAutoBackupCount = (int)_numBackup.Value,
                LogMaxTotalBytes = (long)(_numLogMB.Value * 1024m * 1024m),
                RemindAdvanceDays = (int)_numAdvance.Value
            };
            try
            {
                AppServices.Settings.Save(s);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存系统设置失败");
                Msg.Error(this, "保存系统设置失败：" + ex.Message);
            }
        }
    }
}
