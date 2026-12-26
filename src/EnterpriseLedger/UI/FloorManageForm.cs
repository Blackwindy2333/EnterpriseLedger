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
    /// 楼层管理：列表 + 新增 / 编辑 / 删除。
    /// 面积模型 C：已租面积、空置面积在楼层级手动填写；总面积 = 已租 + 空置（实时计算，不落库）；
    /// 入驻率 = 已租面积 ÷ 总面积。
    /// </summary>
    public class FloorManageForm : Form
    {
        private DataGridView _grid;
        private Label _lblStats, _lblHint;
        private Button _btnAdd, _btnEdit, _btnDelete, _btnClose;

        public FloorManageForm()
        {
            Theme.ApplyDialogForm(this, "楼层管理", 1010, 600);
            BuildUi();
            Shown += delegate { Reload(0); };
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.WindowBack;
            root.Padding = new Padding(14, 10, 14, 10);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var title = new Label();
            title.Text = "楼层管理";
            title.AutoSize = true;
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.PrimaryDark;
            title.Margin = new Padding(0, 0, 0, 2);
            root.Controls.Add(title, 0, 0);

            var infoCard = new Panel();
            infoCard.Dock = DockStyle.Fill;
            infoCard.BackColor = Theme.PrimaryLight;
            infoCard.Padding = new Padding(10, 0, 10, 0);
            infoCard.Margin = new Padding(0, 0, 0, 8);
            _lblHint = new Label();
            _lblHint.Dock = DockStyle.Fill;
            _lblHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblHint.Font = Theme.SmallFont;
            _lblHint.ForeColor = Theme.PrimaryDark;
            _lblHint.AutoEllipsis = true;
            _lblHint.Text = "已租面积、空置面积在楼层级手工填写；楼层总面积 = 已租面积 + 空置面积（实时计算、不单独存储）；入驻率 = 已租面积 ÷ 总面积。有房号的楼层需先删除房号，才能删除楼层。";
            infoCard.Controls.Add(_lblHint);
            root.Controls.Add(infoCard, 0, 1);

            _grid = new DataGridView();
            Theme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0, 0, 0, 6);
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.Add(TextCol("colName", "楼层名称", 120));
            _grid.Columns.Add(TextCol("colRented", "已租面积（㎡）", 120, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colVacant", "空置面积（㎡）", 120, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colTotal", "总面积（㎡）", 120, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colRate", "入驻率", 90, DataGridViewContentAlignment.MiddleRight));
            _grid.Columns.Add(TextCol("colRooms", "房号数", 80, DataGridViewContentAlignment.MiddleCenter));
            _grid.Columns.Add(TextCol("colOccupied", "已入驻房号数", 100, DataGridViewContentAlignment.MiddleCenter));
            _grid.Columns.Add(TextCol("colRemark", "备注", 180, DataGridViewContentAlignment.MiddleLeft));
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditSelected(); };
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            _grid.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; EditSelected(); }
            };
            root.Controls.Add(_grid, 0, 2);

            var bar = new TableLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.ColumnCount = 3;
            bar.RowCount = 1;
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.Margin = new Padding(0);
            _lblStats = new Label();
            _lblStats.Dock = DockStyle.Fill;
            _lblStats.TextAlign = ContentAlignment.MiddleLeft;
            _lblStats.ForeColor = Theme.TextMuted;
            _lblStats.Font = Theme.SmallFont;
            _lblStats.AutoEllipsis = true;
            _lblStats.Margin = new Padding(0, 0, 8, 0);
            var buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.WrapContents = false;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.Margin = new Padding(0);
            _btnAdd = Theme.MakeButton("＋ 新增楼层", true, 108);
            _btnAdd.Margin = new Padding(0, 6, 6, 0);
            _btnAdd.Click += delegate { AddFloor(); };
            _btnEdit = Theme.MakeButton("编辑", false, 84);
            _btnEdit.Margin = new Padding(0, 6, 6, 0);
            _btnEdit.Click += delegate { EditSelected(); };
            _btnDelete = Theme.MakeButton("删除", false, 84);
            _btnDelete.Margin = new Padding(0, 6, 6, 0);
            _btnDelete.Click += delegate { DeleteSelected(); };
            _btnClose = Theme.MakeButton("关闭", false, 84);
            _btnClose.Margin = new Padding(0, 6, 0, 0);
            _btnClose.Click += delegate { Close(); };
            buttons.Controls.Add(_btnAdd);
            buttons.Controls.Add(_btnEdit);
            buttons.Controls.Add(_btnDelete);
            buttons.Controls.Add(_btnClose);
            CancelButton = _btnClose;
            bar.Controls.Add(_lblStats, 0, 0);
            bar.Controls.Add(new Panel { Width = 1, Height = 1, Margin = new Padding(0) }, 1, 0);
            bar.Controls.Add(buttons, 2, 0);
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
        }

        private static DataGridViewTextBoxColumn TextCol(string name, string header, int width, DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            var col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = width;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.ReadOnly = true;
            col.DefaultCellStyle.Alignment = align;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            return col;
        }

        private long GetSelectedId()
        {
            if (_grid.CurrentRow == null) return 0;
            var f = _grid.CurrentRow.Tag as Floor;
            return f == null ? 0 : f.Id;
        }

        private void UpdateButtons()
        {
            bool has = GetSelectedId() != 0;
            _btnEdit.Enabled = has;
            _btnDelete.Enabled = has;
        }

        private void Reload(long selectId)
        {
            List<Floor> list;
            try { list = AppServices.Floors.GetAll(); }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载楼层列表失败");
                Msg.Error(this, "加载楼层列表失败：" + ex.Message);
                list = new List<Floor>();
            }
            _grid.SuspendLayout();
            try
            {
                _grid.Rows.Clear();
                decimal totalRented = 0m, totalVacant = 0m;
                int totalRooms = 0, totalOccupied = 0;
                int targetIndex = -1;
                foreach (var f in list)
                {
                    int idx = _grid.Rows.Add(
                        f.Name ?? "",
                        MoneyHelper.Display(f.RentedArea),
                        MoneyHelper.Display(f.VacantArea),
                        MoneyHelper.Display(f.TotalArea),
                        MoneyHelper.DisplayRate(f.OccupancyRate),
                        f.RoomCount.ToString(),
                        f.OccupiedCount.ToString(),
                        f.Remark ?? "");
                    var row = _grid.Rows[idx];
                    row.Tag = f;
                    if (!string.IsNullOrEmpty(f.Remark)) row.Cells["colRemark"].ToolTipText = f.Remark;
                    if (f.Id == selectId) targetIndex = idx;
                    totalRented += f.RentedArea;
                    totalVacant += f.VacantArea;
                    totalRooms += f.RoomCount;
                    totalOccupied += f.OccupiedCount;
                }
                decimal total = totalRented + totalVacant;
                _lblStats.Text = string.Format("共 {0} 个楼层 ｜ 已租 {1} ㎡ ｜ 空置 {2} ㎡ ｜ 总面积 {3} ㎡ ｜ 整体入驻率 {4} ｜ 房号 {5} 个（已入驻 {6} 个）",
                    list.Count, MoneyHelper.Display(totalRented), MoneyHelper.Display(totalVacant), MoneyHelper.Display(total),
                    total > 0m ? MoneyHelper.DisplayRate(totalRented / total) : "0.00%", totalRooms, totalOccupied);
                if (targetIndex >= 0)
                {
                    _grid.ClearSelection();
                    _grid.CurrentCell = _grid.Rows[targetIndex].Cells[0];
                    _grid.Rows[targetIndex].Selected = true;
                }
                else if (_grid.Rows.Count > 0)
                {
                    _grid.ClearSelection();
                    _grid.CurrentCell = _grid.Rows[0].Cells[0];
                    _grid.Rows[0].Selected = true;
                }
            }
            finally { _grid.ResumeLayout(); }
            UpdateButtons();
        }

        private void AddFloor()
        {
            using (var f = new FloorEditForm(null))
            {
                if (f.ShowDialog(this) == DialogResult.OK) Reload(f.SavedId);
            }
        }

        private void EditSelected()
        {
            long id = GetSelectedId();
            if (id == 0) { Msg.Info(this, "请先选择要编辑的楼层。"); return; }
            Floor floor;
            try { floor = AppServices.Floors.GetById(id); }
            catch (Exception ex)
            {
                Logger.Error(ex, "读取楼层失败");
                Msg.Error(this, "读取楼层失败：" + ex.Message);
                return;
            }
            if (floor == null) { Msg.Warn(this, "该楼层已不存在，可能已被删除，请刷新后重试。"); Reload(0); return; }
            using (var f = new FloorEditForm(floor))
            {
                if (f.ShowDialog(this) == DialogResult.OK) Reload(f.SavedId);
            }
        }

        private void DeleteSelected()
        {
            long id = GetSelectedId();
            if (id == 0) { Msg.Info(this, "请先选择要删除的楼层。"); return; }
            Floor floor = null;
            try { floor = AppServices.Floors.GetById(id); }
            catch (Exception ex)
            {
                Logger.Error(ex, "读取楼层失败");
                Msg.Error(this, "读取楼层失败：" + ex.Message);
                return;
            }
            if (floor == null) { Msg.Warn(this, "该楼层已不存在，可能已被删除，请刷新后重试。"); Reload(0); return; }
            string extra = floor.RoomCount > 0
                ? "\r\n\r\n注意：该楼层下还有 " + floor.RoomCount + " 个房号，按规则不能删除；请先到「房号管理」删除这些房号。"
                : "";
            if (!Msg.Confirm(this, "确定删除楼层「" + floor.Name + "」吗？" + extra + "\r\n\r\n删除后不可恢复。")) return;
            try
            {
                AppServices.Floors.Delete(id);
                Logger.Info("删除楼层：" + floor.Name + "，Id=" + id);
                Reload(0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex)
            {
                Logger.Error(ex, "删除楼层失败");
                Msg.Error(this, "删除楼层失败：" + ex.Message);
            }
        }

        /// <summary>新增 / 编辑楼层弹窗。</summary>
        private class FloorEditForm : Form
        {
            private readonly Floor _original;
            private TextBox _txtName, _txtRented, _txtVacant, _txtRemark;
            private Label _lblCalc, _lblCalcHint;
            private Button _btnSave, _btnCancel;

            public long SavedId { get; private set; }

            public FloorEditForm(Floor floor)
            {
                _original = floor;
                Theme.ApplyDialogForm(this, floor == null ? "新增楼层" : "编辑楼层", 600, 560);
                BuildUi();
                Load += delegate { LoadData(); };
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
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

                var card = new TableLayoutPanel();
                card.Dock = DockStyle.Top;
                card.AutoSize = true;
                card.BackColor = Color.White;
                card.Padding = new Padding(12, 10, 14, 10);
                card.Margin = new Padding(0, 0, 0, 8);
                card.ColumnCount = 2;
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120F));
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                card.RowCount = 4;
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

                card.Controls.Add(MakeFieldLabel("楼层名称 *"), 0, 0);
                _txtName = Theme.MakeTextBox(300);
                _txtName.MaxLength = 50;
                _txtName.Dock = DockStyle.Fill;
                _txtName.Margin = new Padding(0, 4, 0, 4);
                card.Controls.Add(_txtName, 1, 0);

                card.Controls.Add(MakeFieldLabel("已租面积（㎡）*"), 0, 1);
                _txtRented = Theme.MakeTextBox(200);
                _txtRented.Dock = DockStyle.Fill;
                _txtRented.TextAlign = HorizontalAlignment.Right;
                _txtRented.Margin = new Padding(0, 4, 0, 4);
                _txtRented.TextChanged += delegate { UpdateCalc(); };
                card.Controls.Add(_txtRented, 1, 1);

                card.Controls.Add(MakeFieldLabel("空置面积（㎡）*"), 0, 2);
                _txtVacant = Theme.MakeTextBox(200);
                _txtVacant.Dock = DockStyle.Fill;
                _txtVacant.TextAlign = HorizontalAlignment.Right;
                _txtVacant.Margin = new Padding(0, 4, 0, 4);
                _txtVacant.TextChanged += delegate { UpdateCalc(); };
                card.Controls.Add(_txtVacant, 1, 2);

                card.Controls.Add(MakeFieldLabel("备注（可选）"), 0, 3);
                _txtRemark = Theme.MakeTextBox(300, true);
                _txtRemark.MaxLength = 500;
                _txtRemark.Dock = DockStyle.Fill;
                _txtRemark.Height = 66;
                _txtRemark.ScrollBars = ScrollBars.Vertical;
                _txtRemark.Margin = new Padding(0, 4, 0, 4);
                card.Controls.Add(_txtRemark, 1, 3);
                card.RowStyles[3] = new RowStyle(SizeType.Absolute, 76F);
                root.Controls.Add(card, 0, 0);

                var calcCard = new Panel();
                calcCard.Dock = DockStyle.Top;
                calcCard.Height = 66;
                calcCard.BackColor = Theme.PrimaryLight;
                calcCard.Margin = new Padding(0, 0, 0, 8);
                calcCard.Padding = new Padding(10, 4, 10, 4);
                _lblCalc = new Label();
                _lblCalc.Dock = DockStyle.Top;
                _lblCalc.Height = 26;
                _lblCalc.TextAlign = ContentAlignment.MiddleLeft;
                _lblCalc.Font = Theme.BoldFont;
                _lblCalc.ForeColor = Theme.PrimaryDark;
                _lblCalc.AutoEllipsis = true;
                _lblCalc.Text = "总面积：—    入驻率：—";
                _lblCalcHint = new Label();
                _lblCalcHint.Dock = DockStyle.Top;
                _lblCalcHint.Height = 22;
                _lblCalcHint.TextAlign = ContentAlignment.MiddleLeft;
                _lblCalcHint.Font = Theme.SmallFont;
                _lblCalcHint.ForeColor = Theme.TextMuted;
                _lblCalcHint.AutoEllipsis = true;
                _lblCalcHint.Text = "楼层总面积 = 已租面积 + 空置面积（由系统实时计算并展示，不单独存储字段）；入驻率 = 已租面积 ÷ 总面积。";
                calcCard.Controls.Add(_lblCalcHint);
                calcCard.Controls.Add(_lblCalc);
                root.Controls.Add(calcCard, 0, 1);

                var note = new Panel();
                note.Dock = DockStyle.Fill;
                note.Margin = new Padding(0);
                root.Controls.Add(note, 0, 2);

                var bar = new FlowLayoutPanel();
                bar.Dock = DockStyle.Fill;
                bar.FlowDirection = FlowDirection.RightToLeft;
                bar.WrapContents = false;
                bar.Margin = new Padding(0);
                _btnCancel = Theme.MakeButton("取消", false, 92);
                _btnCancel.Margin = new Padding(8, 6, 0, 0);
                _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
                _btnSave = Theme.MakeButton("保存", true, 104);
                _btnSave.Margin = new Padding(8, 6, 0, 0);
                _btnSave.Click += OnSaveClick;
                bar.Controls.Add(_btnCancel);
                bar.Controls.Add(_btnSave);
                CancelButton = _btnCancel;
                root.Controls.Add(bar, 0, 3);

                Controls.Add(root);
            }

            private static Label MakeFieldLabel(string text)
            {
                var l = new Label();
                l.Text = text;
                l.AutoSize = false;
                l.Dock = DockStyle.Fill;
                l.TextAlign = ContentAlignment.MiddleLeft;
                l.ForeColor = Theme.TextMain;
                l.Margin = new Padding(0);
                return l;
            }

            private void LoadData()
            {
                if (_original != null)
                {
                    Text = "编辑楼层";
                    _txtName.Text = _original.Name ?? "";
                    _txtRented.Text = MoneyHelper.DisplayPlain(_original.RentedArea);
                    _txtVacant.Text = MoneyHelper.DisplayPlain(_original.VacantArea);
                    _txtRemark.Text = _original.Remark ?? "";
                }
                else
                {
                    Text = "新增楼层";
                    _txtName.Text = "";
                    _txtRented.Text = "0.00";
                    _txtVacant.Text = "0.00";
                    _txtRemark.Text = "";
                }
                _txtName.SelectAll();
                UpdateCalc();
            }

            private void UpdateCalc()
            {
                decimal r, v;
                bool okR = MoneyHelper.TryParse(_txtRented.Text, out r);
                bool okV = MoneyHelper.TryParse(_txtVacant.Text, out v);
                if (!okR || !okV)
                {
                    _lblCalc.Text = "总面积：—    入驻率：—    （请输入有效数字）";
                    _lblCalc.ForeColor = Theme.Danger;
                    return;
                }
                decimal total = r + v;
                _lblCalc.ForeColor = Theme.PrimaryDark;
                _lblCalc.Text = string.Format("总面积：{0} ㎡    入驻率：{1}", MoneyHelper.Display(total), total > 0m && r >= 0m && v >= 0m ? MoneyHelper.DisplayRate(r / total) : "0.00%");
            }

            private void OnSaveClick(object sender, EventArgs e)
            {
                string name = (_txtName.Text ?? "").Trim();
                if (name.Length == 0) { Msg.Warn(this, "请填写楼层名称。"); _txtName.Focus(); return; }
                if (name.Length > 50) { Msg.Warn(this, "楼层名称不能超过 50 个字符。"); _txtName.Focus(); return; }
                decimal rented, vacant;
                if (!MoneyHelper.TryParse(_txtRented.Text, out rented)) { Msg.Warn(this, "请输入有效的已租面积（数字，可填 0）。"); _txtRented.Focus(); return; }
                if (!MoneyHelper.TryParse(_txtVacant.Text, out vacant)) { Msg.Warn(this, "请输入有效的空置面积（数字，可填 0）。"); _txtVacant.Focus(); return; }
                if (rented < 0m) { Msg.Warn(this, "已租面积不能为负数。"); _txtRented.Focus(); return; }
                if (vacant < 0m) { Msg.Warn(this, "空置面积不能为负数。"); _txtVacant.Focus(); return; }
                string remark = (_txtRemark.Text ?? "").Trim();
                if (remark.Length > 500) { Msg.Warn(this, "备注不能超过 500 个字符。"); _txtRemark.Focus(); return; }
                var f = new Floor
                {
                    Id = _original == null ? 0 : _original.Id,
                    Name = name,
                    RentedArea = rented,
                    VacantArea = vacant,
                    SortOrder = _original == null ? 0 : _original.SortOrder,
                    Remark = remark.Length == 0 ? null : remark
                };
                try
                {
                    long id = AppServices.Floors.Save(f);
                    SavedId = id;
                    Logger.Info((_original == null ? "新增" : "编辑") + "楼层：" + name + "，Id=" + id + "，已租=" + MoneyHelper.DisplayPlain(rented) + "，空置=" + MoneyHelper.DisplayPlain(vacant));
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
                catch (Exception ex)
                {
                    Logger.Error(ex, "保存楼层失败");
                    Msg.Error(this, "保存楼层失败：" + ex.Message);
                }
            }
        }
    }
}
