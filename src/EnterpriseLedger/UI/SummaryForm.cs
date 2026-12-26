using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 费用汇总 / 年度收租：楼层面积与入驻率表格 + 全楼合计 + 年度收租总额（年份可切换）。
    /// 面积模型 C：已租 / 空置面积为楼层级手工值，总面积 = 已租 + 空置（实时计算）；入驻率 = 已租 ÷ 总面积。
    /// 年度收租总额 = 收款日期（PayDate）落在所选自然年内的全部收款流水之和，按每笔收款归年。
    /// </summary>
    public class SummaryForm : Form
    {
        private NumericUpDown _numYear;
        private Button _btnView;
        private DataGridView _grid;
        private Label _lblYearTotal, _lblYearSub, _lblArea, _lblNote;
        private Button _btnClose;
        private int _loadedYear;

        public int SelectedYear { get { return _loadedYear; } }

        public SummaryForm()
        {
            Theme.ApplyDialogForm(this, "费用汇总 / 年度收租", 900, 640);
            BuildUi();
            Shown += delegate { LoadYear(DateTime.Today.Year); };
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var title = new Label();
            title.Text = "费用汇总 / 年度收租";
            title.AutoSize = true;
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.PrimaryDark;
            title.Margin = new Padding(0, 0, 0, 4);
            root.Controls.Add(title, 0, 0);

            var yearPanel = new FlowLayoutPanel();
            yearPanel.Dock = DockStyle.Fill;
            yearPanel.WrapContents = false;
            yearPanel.FlowDirection = FlowDirection.LeftToRight;
            yearPanel.BackColor = Color.White;
            yearPanel.Padding = new Padding(10, 6, 10, 4);
            yearPanel.Margin = new Padding(0, 0, 0, 8);
            var lYear = new Label();
            lYear.Text = "统计年份：";
            lYear.AutoSize = true;
            lYear.ForeColor = Theme.TextMain;
            lYear.Margin = new Padding(0, 5, 4, 0);
            _numYear = new NumericUpDown();
            _numYear.Minimum = 2000;
            _numYear.Maximum = 2100;
            _numYear.DecimalPlaces = 0;
            _numYear.Font = Theme.BaseFont;
            _numYear.TextAlign = HorizontalAlignment.Center;
            _numYear.Width = 86;
            _numYear.Margin = new Padding(0, 2, 8, 0);
            _numYear.Value = DateTime.Today.Year;
            _numYear.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; LoadYear((int)_numYear.Value); }
            };
            _btnView = Theme.MakeButton("查看该年份", true, 104, 28);
            _btnView.Margin = new Padding(0, 1, 12, 0);
            _btnView.Click += delegate { LoadYear((int)_numYear.Value); };
            var lYearHint = new Label();
            lYearHint.Text = "年度收租总额按「收款日期」归年：所选年份内全部收款流水之和（不是按交租日 / 租金段归属年份）。";
            lYearHint.AutoSize = false;
            lYearHint.Width = 560;
            lYearHint.Height = 26;
            lYearHint.TextAlign = ContentAlignment.MiddleLeft;
            lYearHint.ForeColor = Theme.TextMuted;
            lYearHint.Font = Theme.SmallFont;
            lYearHint.AutoEllipsis = true;
            lYearHint.Margin = new Padding(4, 2, 0, 0);
            yearPanel.Controls.Add(lYear);
            yearPanel.Controls.Add(_numYear);
            yearPanel.Controls.Add(_btnView);
            yearPanel.Controls.Add(lYearHint);
            root.Controls.Add(yearPanel, 0, 1);

            _grid = new DataGridView();
            Theme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0, 0, 0, 8);
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.Add(TextCol("colFloor", "楼层", 220, DataGridViewContentAlignment.MiddleLeft));
            _grid.Columns.Add(TextCol("colRented", "已租面积（㎡）", 150, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colVacant", "空置面积（㎡）", 150, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colTotal", "总面积（㎡）", 150, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colRate", "入驻率", 130, DataGridViewContentAlignment.MiddleRight));
            root.Controls.Add(_grid, 0, 2);

            var totalCard = new Panel();
            totalCard.Dock = DockStyle.Fill;
            totalCard.BackColor = Color.White;
            totalCard.Margin = new Padding(0, 0, 0, 6);
            totalCard.Padding = new Padding(14, 6, 14, 6);
            _lblYearTotal = new Label();
            _lblYearTotal.Dock = DockStyle.Top;
            _lblYearTotal.Height = 40;
            _lblYearTotal.TextAlign = ContentAlignment.MiddleLeft;
            _lblYearTotal.Font = new Font("Microsoft YaHei", 15F, FontStyle.Bold);
            _lblYearTotal.ForeColor = Theme.PrimaryDark;
            _lblYearTotal.AutoEllipsis = true;
            _lblYearTotal.Text = "年度收租总额：—";
            _lblYearSub = new Label();
            _lblYearSub.Dock = DockStyle.Top;
            _lblYearSub.Height = 22;
            _lblYearSub.TextAlign = ContentAlignment.MiddleLeft;
            _lblYearSub.ForeColor = Theme.TextMuted;
            _lblYearSub.Font = Theme.SmallFont;
            _lblYearSub.AutoEllipsis = true;
            totalCard.Controls.Add(_lblYearSub);
            totalCard.Controls.Add(_lblYearTotal);
            root.Controls.Add(totalCard, 0, 3);

            var infoRow = new TableLayoutPanel();
            infoRow.Dock = DockStyle.Fill;
            infoRow.ColumnCount = 2;
            infoRow.RowCount = 1;
            infoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            infoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            infoRow.Margin = new Padding(0);
            _lblArea = new Label();
            _lblArea.Dock = DockStyle.Fill;
            _lblArea.TextAlign = ContentAlignment.MiddleLeft;
            _lblArea.ForeColor = Theme.TextMain;
            _lblArea.Font = Theme.SmallFont;
            _lblArea.AutoEllipsis = true;
            _lblNote = new Label();
            _lblNote.Text = "数据实时来自当前台账";
            _lblNote.AutoSize = true;
            _lblNote.ForeColor = Theme.TextMuted;
            _lblNote.Font = Theme.SmallFont;
            _lblNote.Margin = new Padding(8, 0, 0, 0);
            infoRow.Controls.Add(_lblArea, 0, 0);
            infoRow.Controls.Add(_lblNote, 1, 0);
            root.Controls.Add(infoRow, 0, 4);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.Margin = new Padding(0);
            _btnClose = Theme.MakeButton("关闭", false, 92);
            _btnClose.Margin = new Padding(8, 8, 0, 0);
            _btnClose.Click += delegate { Close(); };
            var btnExportHint = new Label();
            btnExportHint.Text = "如需导出 Excel（明细 / 收款明细 / 汇总 / 走访记录 四个 Sheet），请使用主界面的「导出 Excel」按钮。";
            btnExportHint.AutoSize = false;
            btnExportHint.Width = 560;
            btnExportHint.Height = 30;
            btnExportHint.TextAlign = ContentAlignment.MiddleLeft;
            btnExportHint.ForeColor = Theme.TextMuted;
            btnExportHint.Font = Theme.SmallFont;
            btnExportHint.AutoEllipsis = true;
            btnExportHint.Margin = new Padding(0, 8, 12, 0);
            bar.Controls.Add(_btnClose);
            bar.Controls.Add(btnExportHint);
            CancelButton = _btnClose;
            root.Controls.Add(bar, 0, 5);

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

        private void LoadYear(int year)
        {
            SummaryResult r;
            try { r = AppServices.Summary.Build(year); }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载年度汇总失败");
                Msg.Error(this, "加载年度汇总失败：" + ex.Message);
                return;
            }
            _loadedYear = year;
            _grid.SuspendLayout();
            try
            {
                _grid.Rows.Clear();
                if (r.Floors != null)
                {
                    foreach (var f in r.Floors)
                    {
                        int idx = _grid.Rows.Add(f.FloorName ?? "", MoneyHelper.Display(f.RentedArea), MoneyHelper.Display(f.VacantArea),
                            MoneyHelper.Display(f.TotalArea), MoneyHelper.DisplayRate(f.OccupancyRate));
                        _grid.Rows[idx].Tag = f;
                    }
                }
                FloorSummary total = r.BuildingTotal ?? new FloorSummary { FloorName = "全楼合计" };
                int totalIdx = _grid.Rows.Add(total.FloorName ?? "全楼合计", MoneyHelper.Display(total.RentedArea), MoneyHelper.Display(total.VacantArea),
                    MoneyHelper.Display(total.TotalArea), MoneyHelper.DisplayRate(total.OccupancyRate));
                var tr = _grid.Rows[totalIdx];
                tr.Tag = total;
                tr.DefaultCellStyle.BackColor = Theme.PrimaryLight;
                tr.DefaultCellStyle.ForeColor = Theme.PrimaryDark;
                tr.DefaultCellStyle.SelectionBackColor = Theme.PrimaryLight;
                tr.DefaultCellStyle.Font = Theme.BoldFont;
                tr.DefaultCellStyle.SelectionForeColor = Theme.PrimaryDark;
            }
            finally { _grid.ResumeLayout(); }

            _lblYearTotal.Text = string.Format("{0} 年度收租总额：¥ {1}", year, MoneyHelper.Display(r.YearRentTotal));
            _lblYearSub.Text = string.Format("按收款日期统计：{0} 年度内共有 {1} 笔收款流水，合计 {2} 元。{3}",
                year, r.YearPaymentCount, MoneyHelper.Display(r.YearRentTotal),
                r.YearPaymentCount == 0 ? "该年度尚未登记任何收款。" : "已收讫 / 部分付款 / 超收的收款均按实收金额计入。");

            FloorSummary all = r.BuildingTotal ?? new FloorSummary();
            _lblArea.Text = string.Format("共 {0} 个楼层 ｜ 已租面积 {1} ㎡ ｜ 空置面积 {2} ㎡ ｜ 总面积 {3} ㎡ ｜ 整体入驻率 {4}",
                r.Floors == null ? 0 : r.Floors.Count, MoneyHelper.Display(all.RentedArea), MoneyHelper.Display(all.VacantArea),
                MoneyHelper.Display(all.TotalArea), MoneyHelper.DisplayRate(all.OccupancyRate));
            _lblNote.Text = "数据实时来自当前台账 · 生成时间 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            Logger.Info("查看年度汇总：年份=" + year + "，楼层数=" + (r.Floors == null ? 0 : r.Floors.Count) + "，年度收租总额=" + MoneyHelper.DisplayPlain(r.YearRentTotal) + "，收款笔数=" + r.YearPaymentCount);
        }
    }
}
