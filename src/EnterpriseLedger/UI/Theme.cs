using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EnterpriseLedger.UI
{
    /// <summary>双缓冲 DataGridView，避免大数据量重绘闪烁。</summary>
    public class BufferedDataGridView : DataGridView
    {
        public BufferedDataGridView()
        {
            DoubleBuffered = true;
        }
    }

    /// <summary>统一的界面主题：字体、配色、表格样式、按钮与消息框。所有窗体共用，保证观感一致。</summary>
    public static class Theme
    {
        public static readonly Font BaseFont = new Font("Microsoft YaHei", 9F);
        public static readonly Font BoldFont = new Font("Microsoft YaHei", 9F, FontStyle.Bold);
        public static readonly Font TitleFont = new Font("Microsoft YaHei", 12F, FontStyle.Bold);
        public static readonly Font SmallFont = new Font("Microsoft YaHei", 8.25F);

        public static readonly Color Primary = Color.FromArgb(31, 95, 175);
        public static readonly Color PrimaryDark = Color.FromArgb(22, 68, 128);
        public static readonly Color PrimaryLight = Color.FromArgb(225, 236, 250);
        public static readonly Color WindowBack = Color.FromArgb(243, 246, 250);
        public static readonly Color PanelBack = Color.White;
        public static readonly Color HeaderBack = Color.FromArgb(228, 238, 250);
        public static readonly Color HeaderFore = Color.FromArgb(31, 55, 88);
        public static readonly Color GridLine = Color.FromArgb(224, 230, 238);
        public static readonly Color AlternateRow = Color.FromArgb(247, 250, 253);
        public static readonly Color TextMain = Color.FromArgb(33, 43, 54);
        public static readonly Color TextMuted = Color.FromArgb(110, 122, 138);

        public static readonly Color Danger = Color.FromArgb(180, 35, 24);
        public static readonly Color DangerBack = Color.FromArgb(253, 232, 230);
        public static readonly Color Warning = Color.FromArgb(138, 90, 0);
        public static readonly Color WarningBack = Color.FromArgb(255, 245, 209);
        public static readonly Color Success = Color.FromArgb(22, 120, 70);
        public static readonly Color SuccessBack = Color.FromArgb(231, 246, 237);

        // ------------------------------------------------------------------
        // 窗体
        // ------------------------------------------------------------------

        /// <summary>
        /// 应用统一字体与 AutoScaleMode.Font（规范要求所有窗体一致）。
        /// 高 DPI 适配：通过 App.config 启用 PerMonitorV2 后，控件使用系统真实 DPI 渲染（文字清晰）；
        /// 但各窗体的像素布局是按 96 DPI（设计基准）写的，需要在控件树搭完后按 DPI 等比缩放一次，
        /// 否则会出现“字大了、框没大”的裁剪。见 <see cref="ScaleFormForDpi"/>。
        /// </summary>
        public static void ApplyForm(Form form)
        {
            form.AutoScaleMode = AutoScaleMode.Font;
            form.Font = BaseFont;
            form.BackColor = WindowBack;
            form.ForeColor = TextMain;
            // 窗体的构造函数里此时还没添加任何控件；等控件树搭建完成、首次显示前的 Load 事件里再做一次性缩放。
            form.Load += OnFormLoadScale;
            // 窗体显示后再校正一次位置/大小（缩放后可能超出工作区，尤其是高 DPI 小屏上的固定对话框）。
            form.Shown += OnFormShownFit;
        }

        private static void OnFormShownFit(object sender, EventArgs e)
        {
            var form = sender as Form;
            if (form == null) return;
            form.Shown -= OnFormShownFit;
            FitFormToScreen(form);
        }

        private static void OnFormLoadScale(object sender, EventArgs e)
        {
            var form = sender as Form;
            if (form == null) return;
            form.Load -= OnFormLoadScale;
            // 运行期跨显示器 DPI 变化（PerMonitorV2）：WinForms 自会缩放边界/字体，但 SplitContainer 分隔参数与
            // DataGridView 行高/表头高不在其缩放范围内，需要按相对比例补缩放。
            form.DpiChanged += OnFormDpiChanged;
            ScaleFormForDpi(form);
        }

        /// <summary>SplitContainer 与 DataGridView 中不参与 WinForms 自动缩放的设计尺寸。</summary>
        private sealed class DpiMetrics
        {
            public SplitContainer Split;
            public int SplitterDistance, Panel1MinSize, Panel2MinSize;
            public DataGridView Grid;
            public int ColumnHeadersHeight, RowHeight;
            public bool FixedHeader;
        }

        private static void CollectDpiMetrics(Control root, List<DpiMetrics> list)
        {
            var sc = root as SplitContainer;
            if (sc != null)
            {
                list.Add(new DpiMetrics
                {
                    Split = sc,
                    SplitterDistance = sc.SplitterDistance,
                    Panel1MinSize = sc.Panel1MinSize,
                    Panel2MinSize = sc.Panel2MinSize
                });
            }
            var g = root as DataGridView;
            if (g != null)
            {
                list.Add(new DpiMetrics
                {
                    Grid = g,
                    ColumnHeadersHeight = g.ColumnHeadersHeight,
                    RowHeight = g.RowTemplate.Height,
                    FixedHeader = g.ColumnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize
                });
            }
            foreach (Control child in root.Controls) CollectDpiMetrics(child, list);
        }

        /// <summary>
        /// 按 96 DPI 设计基准对窗体及其全部控件做一次性自动缩放（WinForms 原生 AutoScaleMode.Font 机制）。
        /// 做法：以“当前 DPI 下字体的实测自动缩放尺寸 × 96 / 当前 DPI”还原出 96 DPI 时的设计基准尺寸并赋给
        /// AutoScaleDimensions；WinForms 随即计算 AutoScaleFactor = 当前尺寸 / 基准尺寸 = 当前 DPI / 96，
        /// 递归缩放窗体的客户区、位置、大小、内外边距与最小/最大尺寸。
        /// 96 DPI 下不做任何缩放（与改造前完全一致）；125% / 150% / 175% / 200% 等按比例放大。
        /// </summary>
        public static void ScaleFormForDpi(Form form)
        {
            int dpi = form.DeviceDpi;
            if (dpi <= 96) return;
            SizeF current = form.CurrentAutoScaleDimensions;
            if (current.Width <= 0f || current.Height <= 0f) return;
            var baseline = new SizeF(current.Width * 96f / dpi, current.Height * 96f / dpi);
            // 先记录设计基准尺寸：WinForms 的自动缩放不覆盖 SplitterDistance / 面板最小尺寸 / 表格行高与表头高
            var metrics = new List<DpiMetrics>();
            CollectDpiMetrics(form, metrics);
            double factor = dpi / 96.0;
            form.AutoScaleDimensions = baseline;
            ApplyDpiMetrics(metrics, factor);
            form.PerformLayout();
        }

        private static void ApplyDpiMetrics(List<DpiMetrics> metrics, double factor)
        {
            foreach (var m in metrics)
            {
                try
                {
                    if (m.Split != null)
                    {
                        var sc = m.Split;
                        int dist = (int)Math.Round(m.SplitterDistance * factor);
                        int min1 = (int)Math.Round(m.Panel1MinSize * factor);
                        int min2 = (int)Math.Round(m.Panel2MinSize * factor);
                        int maxDist = sc.Width - min2 - sc.SplitterWidth;
                        if (maxDist < min1) maxDist = min1;
                        sc.SplitterDistance = Math.Max(min1, Math.Min(dist, maxDist));
                        sc.Panel1MinSize = min1;
                        sc.Panel2MinSize = min2;
                    }
                    else if (m.Grid != null)
                    {
                        var g = m.Grid;
                        if (m.FixedHeader)
                            g.ColumnHeadersHeight = Math.Max(1, (int)Math.Round(m.ColumnHeadersHeight * factor));
                        int rh = Math.Max(1, (int)Math.Round(m.RowHeight * factor));
                        g.RowTemplate.Height = rh;
                        foreach (DataGridViewRow r in g.Rows)
                        {
                            if (r.IsNewRow) continue;
                            r.Height = r.Height == m.RowHeight ? rh : Math.Max(1, (int)Math.Round(r.Height * factor));
                        }
                    }
                }
                catch
                {
                    // 单个控件的尺寸调整失败不应阻断整窗缩放
                }
            }
        }

        private static void OnFormDpiChanged(object sender, DpiChangedEventArgs e)
        {
            var form = sender as Form;
            if (form == null || form.IsDisposed) return;
            if (e.DeviceDpiOld <= 0 || e.DeviceDpiNew <= 0 || e.DeviceDpiNew == e.DeviceDpiOld) return;
            double rel = (double)e.DeviceDpiNew / e.DeviceDpiOld;
            try
            {
                // DpiChanged 在 WinForms 自己缩放子控件之前触发；延后到消息循环中，等框架处理完再补缩放。
                form.BeginInvoke((Action)delegate
                {
                    if (form.IsDisposed) return;
                    ScaleDpiDependentControls(form, rel);
                    FitFormToScreen(form);
                });
            }
            catch
            {
            }
        }

        private static void ScaleDpiDependentControls(Control root, double factor)
        {
            foreach (Control child in root.Controls) ScaleDpiDependentControls(child, factor);
            try
            {
                var sc = root as SplitContainer;
                if (sc != null)
                {
                    int dist = (int)Math.Round(sc.SplitterDistance * factor);
                    int min1 = (int)Math.Round(sc.Panel1MinSize * factor);
                    int min2 = (int)Math.Round(sc.Panel2MinSize * factor);
                    int maxDist = sc.Width - min2 - sc.SplitterWidth;
                    if (maxDist < min1) maxDist = min1;
                    sc.SplitterDistance = Math.Max(min1, Math.Min(dist, maxDist));
                    sc.Panel1MinSize = min1;
                    sc.Panel2MinSize = min2;
                }
                var g = root as DataGridView;
                if (g != null)
                {
                    if (g.ColumnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                        g.ColumnHeadersHeight = Math.Max(1, (int)Math.Round(g.ColumnHeadersHeight * factor));
                    g.RowTemplate.Height = Math.Max(1, (int)Math.Round(g.RowTemplate.Height * factor));
                    foreach (DataGridViewRow r in g.Rows)
                    {
                        if (!r.IsNewRow) r.Height = Math.Max(1, (int)Math.Round(r.Height * factor));
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// 缩放后窗体可能超过当前显示器工作区（高 DPI + 小屏）。此时把固定对话框改为可调整大小/最大化，
        /// 并把窗口收进工作区，避免标题栏或底部按钮落在屏幕外无法操作。
        /// </summary>
        private static void FitFormToScreen(Form form)
        {
            if (form == null || form.IsDisposed) return;
            try
            {
                Rectangle wa = Screen.FromControl(form).WorkingArea;
                bool tooWide = form.Width > wa.Width;
                bool tooTall = form.Height > wa.Height;
                if (tooWide || tooTall)
                {
                    if (form.FormBorderStyle == FormBorderStyle.FixedDialog)
                    {
                        form.FormBorderStyle = FormBorderStyle.Sizable;
                        form.MaximizeBox = true;
                    }
                    if (tooWide) form.Width = wa.Width;
                    if (tooTall) form.Height = wa.Height;
                }
                Rectangle b = form.Bounds;
                int x = b.Left;
                int y = b.Top;
                if (b.Width <= wa.Width && b.Left < wa.Left) x = wa.Left;
                if (b.Width <= wa.Width && b.Right > wa.Right) x = wa.Right - b.Width;
                if (b.Height <= wa.Height && b.Top < wa.Top) y = wa.Top;
                if (b.Height <= wa.Height && b.Bottom > wa.Bottom) y = wa.Bottom - b.Height;
                if (x != b.Left || y != b.Top) form.Location = new Point(x, y);
            }
            catch
            {
            }
        }

        public static void ApplyDialogForm(Form form, string title, int width, int height)
        {
            ApplyForm(form);
            form.Text = title;
            form.StartPosition = FormStartPosition.CenterParent;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            form.ShowInTaskbar = false;
            form.ClientSize = new Size(width, height);
        }

        // ------------------------------------------------------------------
        // 表格
        // ------------------------------------------------------------------

        public static void StyleGrid(DataGridView g)
        {
            g.BorderStyle = BorderStyle.FixedSingle;
            g.BackgroundColor = Color.White;
            g.GridColor = GridLine;
            g.EnableHeadersVisualStyles = false;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.AutoGenerateColumns = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.ScrollBars = ScrollBars.Vertical;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = 34;
            g.RowTemplate.Height = 30;
            g.ColumnHeadersDefaultCellStyle.BackColor = HeaderBack;
            g.ColumnHeadersDefaultCellStyle.ForeColor = HeaderFore;
            g.ColumnHeadersDefaultCellStyle.Font = BoldFont;
            g.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            g.DefaultCellStyle.BackColor = Color.White;
            g.DefaultCellStyle.ForeColor = TextMain;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(190, 214, 245);
            g.DefaultCellStyle.SelectionForeColor = TextMain;
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = AlternateRow;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        }

        public static DataGridViewTextBoxColumn AddTextColumn(DataGridView g, string name, string header, float weight,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft, string format = null, bool ellipsis = true)
        {
            var col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.FillWeight = weight;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.ReadOnly = true;
            col.DefaultCellStyle.Alignment = align;
            if (format != null) col.DefaultCellStyle.Format = format;
            if (ellipsis) col.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            g.Columns.Add(col);
            return col;
        }

        public static DataGridViewRow AddGridRow(DataGridView g, object tag, params object[] cells)
        {
            int index = g.Rows.Add(cells);
            var row = g.Rows[index];
            row.Tag = tag;
            return row;
        }

        public static void ColorRow(DataGridViewRow row, Color back, Color fore)
        {
            row.DefaultCellStyle.BackColor = back;
            row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(
                Math.Max(0, back.R - 25), Math.Max(0, back.G - 25), Math.Max(0, back.B - 25));
            row.DefaultCellStyle.ForeColor = fore;
            row.DefaultCellStyle.SelectionForeColor = fore;
        }

        public static void ApplyAlternate(DataGridView g, DataGridViewRow row, int index)
        {
            if ((index & 1) == 1)
            {
                row.DefaultCellStyle.BackColor = AlternateRow;
                row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(190, 214, 245);
            }
        }

        // ------------------------------------------------------------------
        // 控件
        // ------------------------------------------------------------------

        public static Button MakeButton(string text, bool primary = false, int width = 88, int height = 30)
        {
            var b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = height;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.Cursor = Cursors.Hand;
            b.Font = primary ? BoldFont : BaseFont;
            b.Margin = new Padding(0, 0, 8, 0);
            b.UseVisualStyleBackColor = false;
            if (primary)
            {
                b.BackColor = Primary;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Primary;
                b.FlatAppearance.MouseOverBackColor = PrimaryDark;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = PrimaryDark;
                b.FlatAppearance.BorderColor = Color.FromArgb(176, 190, 208);
                b.FlatAppearance.MouseOverBackColor = PrimaryLight;
            }
            return b;
        }

        public static Label MakeLabel(string text, bool bold = false, Color? fore = null)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = bold ? BoldFont : BaseFont;
            l.ForeColor = fore ?? TextMain;
            l.BackColor = Color.Transparent;
            l.Margin = new Padding(0, 6, 8, 0);
            return l;
        }

        public static TextBox MakeTextBox(int width = 200, bool multiline = false)
        {
            var t = new TextBox();
            t.Width = width;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.Font = BaseFont;
            t.BackColor = Color.White;
            if (multiline)
            {
                t.Multiline = true;
                t.ScrollBars = ScrollBars.Vertical;
                t.AcceptsReturn = true;
            }
            return t;
        }

        public static DateTimePicker MakeDatePicker()
        {
            var d = new DateTimePicker();
            d.Format = DateTimePickerFormat.Custom;
            d.CustomFormat = "yyyy-MM-dd";
            d.Font = BaseFont;
            d.Width = 150;
            return d;
        }

        public static GroupBox MakeGroup(string title)
        {
            var g = new GroupBox();
            g.Text = " " + title + " ";
            g.Font = BoldFont;
            g.ForeColor = MainFormColors.GroupTitle;
            g.BackColor = PanelBack;
            g.Padding = new Padding(8, 6, 8, 6);
            return g;
        }

        public static FlowLayoutPanel MakeButtonBar(params Control[] controls)
        {
            var p = new FlowLayoutPanel();
            p.FlowDirection = FlowDirection.LeftToRight;
            p.WrapContents = false;
            p.AutoSize = true;
            p.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            p.BackColor = Color.Transparent;
            p.Margin = new Padding(0);
            foreach (var c in controls) p.Controls.Add(c);
            return p;
        }
    }

    public static class MainFormColors
    {
        public static readonly Color GroupTitle = Color.FromArgb(31, 95, 175);
    }

    /// <summary>统一消息框样式（标题为“企业台账”）。</summary>
    public static class Msg
    {
        public const string AppTitle = "企业台账";

        public static void Info(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static void Warn(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static void Error(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static bool Confirm(IWin32Window owner, string text)
        {
            return MessageBox.Show(owner, text, AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }
}
