using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.UI
{
    /// <summary>提醒中心：上方为红色预警（逾期未交 / 合同已过期），下方为普通提醒（待交 / 即将到期）。</summary>
    public class ReminderForm : Form
    {
        private readonly ReminderBundle _bundle;
        private readonly Action<long> _onJump;
        private BufferedDataGridView _gridAlert, _gridNormal;
        private BufferedDataGridView _lastGrid; // 最近获得焦点 / 被操作的提醒表（用于“查看所选企业”按钮）
        private Label _lblSummary, _lblAlertEmpty, _lblNormalEmpty;
        private Button _btnJump, _btnClose;

        public long SelectedEnterpriseId { get; private set; }

        public ReminderForm(ReminderBundle bundle, Action<long> onJump)
        {
            _bundle = bundle ?? new ReminderBundle();
            _onJump = onJump;
            Theme.ApplyDialogForm(this, "提醒中心", 1000, 620);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            MinimumSize = new Size(820, 480);
            BuildUi();
            Load += delegate { Bind(); };
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.WindowBack;
            root.Padding = new Padding(12, 10, 12, 10);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 48F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 52F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            // 顶部说明
            var header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = Theme.PrimaryLight;
            header.Padding = new Padding(12, 4, 12, 4);
            header.Margin = new Padding(0, 0, 0, 8);
            _lblSummary = new Label();
            _lblSummary.Dock = DockStyle.Fill;
            _lblSummary.AutoEllipsis = true;
            _lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblSummary.Font = Theme.BoldFont;
            _lblSummary.ForeColor = Theme.PrimaryDark;
            _lblSummary.Text = "正在统计提醒…";
            header.Controls.Add(_lblSummary);
            root.Controls.Add(header, 0, 0);

            // 红色预警
            var gbAlert = Theme.MakeGroup("红色预警（逾期未交 / 合同已过期，需立即处理）");
            gbAlert.Dock = DockStyle.Fill;
            gbAlert.Margin = new Padding(0, 0, 0, 8);
            _gridAlert = MakeGrid();
            _lblAlertEmpty = MakeEmptyLabel("暂无红色预警，当前没有逾期未交的租金或已过期未处理的合同。");
            gbAlert.Controls.Add(_gridAlert);
            gbAlert.Controls.Add(_lblAlertEmpty);
            _gridAlert.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { JumpRow(_gridAlert, e.RowIndex); };
            _gridAlert.Enter += delegate { _lastGrid = _gridAlert; };
            root.Controls.Add(gbAlert, 0, 1);

            // 普通提醒
            var gbNormal = Theme.MakeGroup("即将到期 / 待交提醒");
            gbNormal.Dock = DockStyle.Fill;
            gbNormal.Margin = new Padding(0, 0, 0, 8);
            _gridNormal = MakeGrid();
            _lblNormalEmpty = MakeEmptyLabel("暂无需要提醒的事项。");
            gbNormal.Controls.Add(_gridNormal);
            gbNormal.Controls.Add(_lblNormalEmpty);
            _gridNormal.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { JumpRow(_gridNormal, e.RowIndex); };
            _gridNormal.Enter += delegate { _lastGrid = _gridNormal; };
            root.Controls.Add(gbNormal, 0, 2);

            // 底部按钮
            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Theme.WindowBack;
            bar.Margin = new Padding(0);
            _btnClose = Theme.MakeButton("关闭", false, 92);
            _btnClose.Margin = new Padding(8, 6, 0, 0);
            _btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnJump = Theme.MakeButton("查看所选企业", true, 130);
            _btnJump.Margin = new Padding(8, 6, 0, 0);
            _btnJump.Click += delegate { JumpSelected(); };
            bar.Controls.Add(_btnClose);
            bar.Controls.Add(_btnJump);
            bar.Controls.Add(MakeTip());
            CancelButton = _btnClose;
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
        }

        private static Label MakeTip()
        {
            var tip = new Label();
            tip.AutoSize = true;
            tip.Text = "双击某条提醒或点击“查看所选企业”，即可回到主界面定位到对应企业（再选合同 / 租金段即可处理）。";
            tip.ForeColor = Theme.TextMuted;
            tip.Font = Theme.SmallFont;
            tip.Margin = new Padding(0, 12, 12, 0);
            return tip;
        }

        private static Label MakeEmptyLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.ForeColor = Theme.TextMuted;
            l.BackColor = SystemColors.Control;
            l.Visible = false;
            return l;
        }

        private static BufferedDataGridView MakeGrid()
        {
            var g = new BufferedDataGridView();
            Theme.StyleGrid(g);
            g.Dock = DockStyle.Fill;
            g.Margin = new Padding(0);
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            Theme.AddTextColumn(g, "colRemTitle", "提醒事项", 90F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 96;
            Theme.AddTextColumn(g, "colRemEnterprise", "企业名称", 160F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 120;
            Theme.AddTextColumn(g, "colRemContract", "合同编号", 90F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 80;
            Theme.AddTextColumn(g, "colRemRooms", "房号", 110F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 70;
            Theme.AddTextColumn(g, "colRemDetail", "说明", 250F, DataGridViewContentAlignment.MiddleLeft, null, true);
            Theme.AddTextColumn(g, "colRemDate", "目标日期", 88F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 86;
            Theme.AddTextColumn(g, "colRemDays", "剩余 / 逾期", 90F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 86;
            g.CellFormatting += delegate(object s, DataGridViewCellFormattingEventArgs e)
            {
                if (e.RowIndex < 0) return;
                var item = g.Rows[e.RowIndex].Tag as ReminderItem;
                if (item == null) return;
                if (g.Columns[e.ColumnIndex].Name == "colRemDays")
                {
                    e.Value = DaysText(item);
                    e.FormattingApplied = true;
                }
            };
            return g;
        }

        private static string DaysText(ReminderItem item)
        {
            if (item.Days > 0) return item.Days + " 天后";
            if (item.Days == 0) return "就在今天";
            return "已过 " + Math.Abs(item.Days) + " 天";
        }

        private static List<ReminderItem> AllItems(ReminderBundle b)
        {
            var list = new List<ReminderItem>();
            if (b.RentReminders != null) list.AddRange(b.RentReminders);
            if (b.ContractReminders != null) list.AddRange(b.ContractReminders);
            return list;
        }

        private void Bind()
        {
            var alerts = AllItems(_bundle).Where(x => x.IsAlert).OrderBy(x => x.Days).ThenBy(x => x.EnterpriseName).ToList();
            var normals = AllItems(_bundle).Where(x => !x.IsAlert).OrderBy(x => x.Days).ThenBy(x => x.EnterpriseName).ToList();

            Fill(_gridAlert, _lblAlertEmpty, alerts, true);
            Fill(_gridNormal, _lblNormalEmpty, normals, false);

            int advanceDays = GetAdvanceDaysSafe();
            _lblSummary.Text = string.Format(
                "共 {0} 条提醒：红色预警 {1} 条，普通提醒 {2} 条。  统计口径：未结清租金段（待交 = 距到期日 {3} 天内或今天到期；逾期 = 已过到期日）与合同到期（已过期 / {3} 天内到期）。",
                _bundle.TotalCount, alerts.Count, normals.Count, advanceDays);

            var any = alerts.Count + normals.Count > 0;
            _btnJump.Enabled = any;
            if (alerts.Count > 0) _gridAlert.CurrentCell = _gridAlert.Rows[0].Cells[0];
            else if (normals.Count > 0) _gridNormal.CurrentCell = _gridNormal.Rows[0].Cells[0];
            _lastGrid = alerts.Count > 0 ? _gridAlert : (normals.Count > 0 ? _gridNormal : null);
        }

        private static int GetAdvanceDaysSafe()
        {
            try { return AppServices.Settings.GetSettings().RemindAdvanceDays; }
            catch { return 30; }
        }

        private static void Fill(BufferedDataGridView grid, Label empty, List<ReminderItem> items, bool alert)
        {
            grid.Rows.Clear();
            foreach (var it in items)
            {
                int idx = grid.Rows.Add(
                    it.Title ?? "",
                    it.EnterpriseName ?? "",
                    it.ContractNo ?? "",
                    it.RoomNames ?? "",
                    it.Detail ?? "",
                    it.TargetDate.ToString("yyyy-MM-dd"),
                    "");
                var row = grid.Rows[idx];
                row.Tag = it;
                if (alert) Theme.ColorRow(row, Theme.DangerBack, Theme.Danger);
                else Theme.ColorRow(row, Color.FromArgb(255, 249, 230), Color.FromArgb(140, 90, 0));
            }
            bool has = items.Count > 0;
            grid.Visible = has;
            empty.Visible = !has;
            if (has) empty.SendToBack();
        }

        private void JumpSelected()
        {
            ReminderItem item = null;
            // 以用户最近操作（获得焦点）的那张表为准；不能因为红色预警表“可见”就永远取它的第一行。
            if (_lastGrid != null && _lastGrid.Visible && _lastGrid.CurrentRow != null) item = _lastGrid.CurrentRow.Tag as ReminderItem;
            if (item == null && _gridAlert.Visible && _gridAlert.CurrentRow != null) item = _gridAlert.CurrentRow.Tag as ReminderItem;
            if (item == null && _gridNormal.Visible && _gridNormal.CurrentRow != null) item = _gridNormal.CurrentRow.Tag as ReminderItem;
            if (item == null)
            {
                Msg.Info(this, "请先选择一条提醒记录。");
                return;
            }
            JumpItem(item);
        }

        private void JumpRow(BufferedDataGridView grid, int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
            var item = grid.Rows[rowIndex].Tag as ReminderItem;
            if (item == null) return;
            JumpItem(item);
        }

        private void JumpItem(ReminderItem item)
        {
            SelectedEnterpriseId = item.EnterpriseId;
            DialogResult = DialogResult.OK;
            Close();
            if (_onJump != null) _onJump(item.EnterpriseId);
        }
    }
}
