using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 备份管理：列出 Backup 目录下的 .db 备份；手动备份 / 从备份恢复 / 删除备份 / 打开备份目录。
    /// 恢复前先自动生成安全备份（auto_beforeRestore_*.db），恢复成功后需要重启程序：
    /// 本窗体只负责关闭自身并置 RestoreCompleted=true，由主窗体在 ShowDialog 返回后关闭程序。
    /// </summary>
    public class BackupForm : Form
    {
        private Label _lblDir, _lblRule, _lblStats;
        private DataGridView _grid;
        private Button _btnBackupNow, _btnRestore, _btnDelete, _btnOpenDir, _btnClose;
        private List<BackupInfo> _items = new List<BackupInfo>();

        /// <summary>本次会话是否已成功从备份恢复（主窗体据此关闭程序，提示用户重启）。</summary>
        public bool RestoreCompleted { get; private set; }

        public BackupForm()
        {
            Theme.ApplyDialogForm(this, "备份管理", 1020, 640);
            BuildUi();
            Shown += delegate { Reload(null); };
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.WindowBack;
            root.Padding = new Padding(14, 10, 14, 10);
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 8F));

            var title = new Label();
            title.Text = "备份管理";
            title.AutoSize = true;
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.PrimaryDark;
            title.Margin = new Padding(0, 0, 0, 2);
            root.Controls.Add(title, 0, 0);

            var infoCard = new Panel();
            infoCard.Dock = DockStyle.Fill;
            infoCard.BackColor = Theme.PrimaryLight;
            infoCard.Padding = new Padding(10, 2, 10, 2);
            infoCard.Margin = new Padding(0, 0, 0, 8);
            _lblDir = new Label();
            _lblDir.Dock = DockStyle.Top;
            _lblDir.Height = 22;
            _lblDir.AutoEllipsis = true;
            _lblDir.Font = Theme.SmallFont;
            _lblDir.ForeColor = Theme.PrimaryDark;
            _lblDir.TextAlign = ContentAlignment.MiddleLeft;
            _lblDir.Text = "备份目录：" + AppPaths.BackupDir;
            _lblRule = new Label();
            _lblRule.Dock = DockStyle.Top;
            _lblRule.Height = 22;
            _lblRule.AutoEllipsis = true;
            _lblRule.Font = Theme.SmallFont;
            _lblRule.ForeColor = Theme.PrimaryDark;
            _lblRule.TextAlign = ContentAlignment.MiddleLeft;
            infoCard.Controls.Add(_lblRule);
            infoCard.Controls.Add(_lblDir);
            root.Controls.Add(infoCard, 0, 1);

            _grid = new DataGridView();
            Theme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0, 0, 0, 6);
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.Add(TextCol("colType", "类型", 150, DataGridViewContentAlignment.MiddleLeft));
            _grid.Columns.Add(TextCol("colName", "文件名", 330, DataGridViewContentAlignment.MiddleLeft));
            _grid.Columns.Add(TextCol("colTime", "创建时间", 190, DataGridViewContentAlignment.MiddleCenter));
            _grid.Columns.Add(TextCol("colSize", "大小", 110, DataGridViewContentAlignment.MiddleRight));
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) RestoreSelected(); };
            root.Controls.Add(_grid, 0, 2);

            _lblStats = new Label();
            _lblStats.Dock = DockStyle.Fill;
            _lblStats.TextAlign = ContentAlignment.MiddleLeft;
            _lblStats.ForeColor = Theme.TextMuted;
            _lblStats.Font = Theme.SmallFont;
            _lblStats.AutoEllipsis = true;
            _lblStats.Margin = new Padding(0, 0, 0, 4);
            root.Controls.Add(_lblStats, 0, 3);

            var btnRow = new FlowLayoutPanel();
            btnRow.Dock = DockStyle.Fill;
            btnRow.WrapContents = false;
            btnRow.FlowDirection = FlowDirection.LeftToRight;
            btnRow.Margin = new Padding(0);
            _btnBackupNow = Theme.MakeButton("立即手动备份", true, 124, 32);
            _btnBackupNow.Margin = new Padding(0, 6, 8, 0);
            _btnBackupNow.Click += delegate { DoManualBackup(); };
            _btnRestore = Theme.MakeButton("从所选备份恢复", false, 132, 32);
            _btnRestore.Margin = new Padding(0, 6, 8, 0);
            _btnRestore.Click += delegate { RestoreSelected(); };
            _btnDelete = Theme.MakeButton("删除所选备份", false, 124, 32);
            _btnDelete.Margin = new Padding(0, 6, 8, 0);
            _btnDelete.Click += delegate { DeleteSelected(); };
            _btnOpenDir = Theme.MakeButton("打开备份目录", false, 124, 32);
            _btnOpenDir.Margin = new Padding(0, 6, 8, 0);
            _btnOpenDir.Click += delegate { OpenBackupDirectory(); };
            _btnClose = Theme.MakeButton("关闭", false, 96, 32);
            _btnClose.Margin = new Padding(0, 6, 0, 0);
            _btnClose.Click += delegate { Close(); };
            btnRow.Controls.Add(_btnBackupNow);
            btnRow.Controls.Add(_btnRestore);
            btnRow.Controls.Add(_btnDelete);
            btnRow.Controls.Add(_btnOpenDir);
            btnRow.Controls.Add(_btnClose);
            CancelButton = _btnClose;
            root.Controls.Add(btnRow, 0, 4);

            var tip = new Label();
            tip.Text = "提示：恢复会将所选备份的数据覆盖回当前台账，恢复前会自动生成一份「恢复前安全备份」；恢复成功后程序将自动关闭，请重新启动程序。删除备份只影响备份文件，不影响当前台账数据。";
            tip.Dock = DockStyle.Fill;
            tip.ForeColor = Theme.TextMuted;
            tip.Font = Theme.SmallFont;
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.AutoEllipsis = true;
            tip.Margin = new Padding(0);
            root.Controls.Add(tip, 0, 5);

            Controls.Add(root);
        }

        private static DataGridViewTextBoxColumn TextCol(string name, string header, int weight, DataGridViewContentAlignment align)
        {
            var col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            col.FillWeight = weight;
            col.MinimumWidth = 70;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.ReadOnly = true;
            col.DefaultCellStyle.Alignment = align;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            return col;
        }

        private BackupInfo GetSelected()
        {
            if (_grid.CurrentRow == null) return null;
            return _grid.CurrentRow.Tag as BackupInfo;
        }

        private void UpdateButtons()
        {
            bool has = GetSelected() != null;
            _btnRestore.Enabled = has;
            _btnDelete.Enabled = has;
        }

        private void Reload(string selectFileName)
        {
            if (string.IsNullOrEmpty(selectFileName))
            {
                var cur = GetSelected();
                if (cur != null) selectFileName = cur.FileName;
            }
            int maxAuto;
            try { maxAuto = AppServices.Settings.GetMaxAutoBackupCount(); }
            catch { maxAuto = AppSettingKeys.DefaultMaxAutoBackupCount; }
            _lblRule.Text = string.Format("备份规则：每次启动自动生成一份 auto_ 备份，最多保留 {0} 份（超出时自动清理最旧的）；手动备份 manual_ 与恢复前安全备份 auto_beforeRestore_ 不计入保留数，永久保留直到您手动删除。", maxAuto);
            try
            {
                _items = AppServices.Backups.ListBackups();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "读取备份列表失败");
                Msg.Error(this, "读取备份列表失败：" + ex.Message);
                _items = new List<BackupInfo>();
            }
            _grid.SuspendLayout();
            try
            {
                _grid.Rows.Clear();
                int target = -1;
                for (int i = 0; i < _items.Count; i++)
                {
                    var b = _items[i];
                    int idx = _grid.Rows.Add(b.TypeText, b.FileName, b.CreatedAtText, b.SizeText);
                    var row = _grid.Rows[idx];
                    row.Tag = b;
                    row.Cells["colName"].ToolTipText = b.FullPath;
                    row.Cells["colType"].ToolTipText = b.TypeText;
                    if (b.Kind == BackupKind.Auto)
                    {
                        row.DefaultCellStyle.BackColor = Theme.AlternateRow;
                    }
                    else if (b.Kind == BackupKind.Manual)
                    {
                        row.DefaultCellStyle.BackColor = Theme.PrimaryLight;
                    }
                    else
                    {
                        row.DefaultCellStyle.BackColor = Theme.WarningBack;
                    }
                    if (!string.IsNullOrEmpty(selectFileName) && string.Equals(b.FileName, selectFileName, StringComparison.OrdinalIgnoreCase)) target = idx;
                }
                if (target >= 0 && target < _grid.Rows.Count)
                {
                    _grid.ClearSelection();
                    _grid.CurrentCell = _grid.Rows[target].Cells[0];
                    _grid.Rows[target].Selected = true;
                }
                else if (_grid.Rows.Count > 0)
                {
                    _grid.ClearSelection();
                    _grid.CurrentCell = _grid.Rows[0].Cells[0];
                    _grid.Rows[0].Selected = true;
                }
            }
            finally { _grid.ResumeLayout(); }
            int autoCount = 0, manualCount = 0, safetyCount = 0;
            foreach (var b in _items)
            {
                if (b.Kind == BackupKind.Auto) autoCount++;
                else if (b.Kind == BackupKind.Manual) manualCount++;
                else safetyCount++;
            }
            string dbText = "";
            try
            {
                var fi = new FileInfo(AppPaths.DbFile);
                if (fi.Exists) dbText = string.Format("当前数据库大小 {0:0.0} KB · 最后修改 {1:yyyy-MM-dd HH:mm:ss}", fi.Length / 1024.0, fi.LastWriteTime);
            }
            catch { }
            _lblStats.Text = string.Format("共 {0} 份备份：自动备份 {1} 份（上限 {2}） ｜ 手动备份 {3} 份 ｜ 恢复前安全备份 {4} 份。{5}", _items.Count, autoCount, maxAuto, manualCount, safetyCount, dbText.Length > 0 ? "  " + dbText : "");
            UpdateButtons();
        }

        private void DoManualBackup()
        {
            try
            {
                BackupResult r = AppServices.Backups.ManualBackup();
                string name = r != null && r.Backup != null ? r.Backup.FileName : "";
                string path = r != null && r.Backup != null ? r.Backup.FullPath : AppPaths.BackupDir;
                Logger.Info("用户手动备份成功：" + name);
                Msg.Info(this, "手动备份成功！\r\n\r\n备份文件：" + name + "\r\n保存位置：" + path + "\r\n\r\n手动备份不计入自动备份保留数，不会被自动清理，永久保留直到您手动删除。");
                Reload(name);
            }
            catch (BusinessException ex)
            {
                Logger.Warn("手动备份失败：" + ex.Message);
                Msg.Warn(this, ex.Message);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "手动备份失败");
                Msg.Error(this, "手动备份失败：" + ex.Message + "\r\n\r\n详细信息已写入 Logs 目录。");
            }
        }

        private void RestoreSelected()
        {
            var info = GetSelected();
            if (info == null) { Msg.Info(this, "请先在列表中选择一份要恢复的备份。"); return; }
            if (!Msg.Confirm(this,
                "确定用备份「" + info.FileName + "」恢复数据吗？\r\n\r\n" +
                "1. 当前台账中的全部数据（楼层 / 房号 / 企业 / 合同 / 租金段 / 收款 / 走访记录）将被该备份的内容覆盖；\r\n" +
                "2. 恢复前系统会先把当前数据库自动备份为一份「恢复前安全备份」（auto_beforeRestore_*.db），不会计入自动备份保留数；\r\n" +
                "3. 恢复成功后程序将自动关闭，请重新启动程序使所有界面重新加载；未保存的修改将丢失。\r\n\r\n" +
                "是否继续？"))
                return;
            try
            {
                RestoreResult result = AppServices.Backups.Restore(info.FullPath);
                RestoreCompleted = true;
                Logger.Warn("用户从备份恢复成功：" + info.FileName + "；恢复前安全备份：" + Path.GetFileName(result.SafetyBackupPath) + "；程序将关闭，等待用户重新启动。");
                Msg.Info(this, result.Message);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex)
            {
                Logger.Warn("从备份恢复失败：" + ex.Message);
                Msg.Warn(this, ex.Message);
                Reload(info.FileName);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "从备份恢复失败");
                Msg.Error(this, "从备份恢复失败：" + ex.Message + "\r\n\r\n详细信息已写入 Logs 目录。");
                Reload(info.FileName);
            }
        }

        private void DeleteSelected()
        {
            var info = GetSelected();
            if (info == null) { Msg.Info(this, "请先在列表中选择一份要删除的备份。"); return; }
            if (!Msg.Confirm(this, "确定删除备份文件「" + info.FileName + "」吗？\r\n\r\n该操作只删除这份备份文件，不会影响当前台账数据；删除后不可恢复。")) return;
            try
            {
                AppServices.Backups.DeleteBackup(info);
                Msg.Info(this, "已删除备份：" + info.FileName);
                Reload("");
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); Reload(info.FileName); }
            catch (Exception ex)
            {
                Logger.Error(ex, "删除备份失败：" + info.FileName);
                Msg.Error(this, "删除备份失败：" + ex.Message);
                Reload(info.FileName);
            }
        }

        private void OpenBackupDirectory()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.BackupDir);
                Process.Start("explorer.exe", "\"" + AppPaths.BackupDir + "\"");
            }
            catch (Exception ex)
            {
                Logger.Warn("打开备份目录失败：" + ex.Message);
                Msg.Warn(this, "无法打开备份目录：" + AppPaths.BackupDir + "\r\n" + ex.Message);
            }
        }
    }
}
