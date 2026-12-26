using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 房号管理：按楼层筛选；显示当前占用状态（空置 / 被 XX 企业占用）；新增 / 编辑 / 删除。
    /// 房号仅作标识、不带面积；一个房号同一时间只能被一份现行合同占用；被占用的房号不能删除。
    /// </summary>
    public class RoomManageForm : Form
    {
        private ComboBox _cboFloor;
        private DataGridView _grid;
        private Label _lblStats;
        private Button _btnAdd, _btnEdit, _btnDelete, _btnClose;
        private List<Floor> _floors = new List<Floor>();
        private List<Room> _allRooms = new List<Room>();
        private bool _loading;

        public RoomManageForm()
        {
            Theme.ApplyDialogForm(this, "房号管理", 920, 600);
            BuildUi();
            Shown += delegate { LoadFloorsAndRooms(0, 0); };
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var title = new Label();
            title.Text = "房号管理";
            title.AutoSize = true;
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.PrimaryDark;
            title.Margin = new Padding(0, 0, 0, 4);
            root.Controls.Add(title, 0, 0);

            var filterPanel = new FlowLayoutPanel();
            filterPanel.Dock = DockStyle.Fill;
            filterPanel.WrapContents = false;
            filterPanel.FlowDirection = FlowDirection.LeftToRight;
            filterPanel.BackColor = Color.White;
            filterPanel.Padding = new Padding(10, 6, 10, 4);
            filterPanel.Margin = new Padding(0, 0, 0, 8);
            var lFloor = new Label();
            lFloor.Text = "按楼层筛选：";
            lFloor.AutoSize = true;
            lFloor.ForeColor = Theme.TextMain;
            lFloor.Margin = new Padding(0, 4, 4, 0);
            _cboFloor = new ComboBox();
            _cboFloor.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboFloor.Width = 200;
            _cboFloor.Font = Theme.BaseFont;
            _cboFloor.Margin = new Padding(0, 2, 12, 0);
            _cboFloor.SelectedIndexChanged += delegate { if (!_loading) ReloadGrid(0); };
            var lHint = new Label();
            lHint.Text = "房号仅作标识、不带面积；一个房号同一时间只能被一份现行合同占用；被占用的房号不能删除，需先在对应合同中取消占用。";
            lHint.AutoSize = false;
            lHint.Width = 640;
            lHint.Height = 24;
            lHint.TextAlign = ContentAlignment.MiddleLeft;
            lHint.ForeColor = Theme.TextMuted;
            lHint.Font = Theme.SmallFont;
            lHint.AutoEllipsis = true;
            lHint.Margin = new Padding(4, 4, 0, 0);
            filterPanel.Controls.Add(lFloor);
            filterPanel.Controls.Add(_cboFloor);
            filterPanel.Controls.Add(lHint);
            root.Controls.Add(filterPanel, 0, 1);

            _grid = new DataGridView();
            Theme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0, 0, 0, 6);
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.Add(TextCol("colName", "房号", 130));
            _grid.Columns.Add(TextCol("colFloor", "所属楼层", 140));
            _grid.Columns.Add(TextCol("colStatus", "当前状态", 280));
            _grid.Columns.Add(TextCol("colRemark", "备注", 280));
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditSelected(); };
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            _grid.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; EditSelected(); }
            };
            root.Controls.Add(_grid, 0, 2);

            var bar = new TableLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.ColumnCount = 2;
            bar.RowCount = 1;
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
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
            buttons.Margin = new Padding(0);
            _btnAdd = Theme.MakeButton("＋ 新增房号", true, 108);
            _btnAdd.Margin = new Padding(0, 6, 6, 0);
            _btnAdd.Click += delegate { AddRoom(); };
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
            bar.Controls.Add(buttons, 1, 0);
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
        }

        private static DataGridViewTextBoxColumn TextCol(string name, string header, int weight)
        {
            var col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            col.FillWeight = weight;
            col.MinimumWidth = 80;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.ReadOnly = true;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            return col;
        }

        private long GetSelectedId()
        {
            if (_grid.CurrentRow == null) return 0;
            var r = _grid.CurrentRow.Tag as Room;
            return r == null ? 0 : r.Id;
        }

        private void UpdateButtons()
        {
            bool has = GetSelectedId() != 0;
            _btnEdit.Enabled = has;
            _btnDelete.Enabled = has;
        }

        /// <summary>重新加载楼层筛选与房号列表（保留当前筛选楼层），并选中 selectRoomId（0 表示自动选第一行）。</summary>
        private void LoadFloorsAndRooms(long selectRoomId, long preferFloorId)
        {
            long currentFilter = 0;
            try
            {
                if (_cboFloor.SelectedItem is FloorOption) currentFilter = ((FloorOption)_cboFloor.SelectedItem).Id;
            }
            catch { currentFilter = 0; }
            long keepFilter = preferFloorId > 0 ? preferFloorId : currentFilter;
            try
            {
                _floors = AppServices.Floors.GetAll();
                _allRooms = AppServices.Rooms.GetAll();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载楼层 / 房号失败");
                Msg.Error(this, "加载楼层 / 房号失败：" + ex.Message);
                _floors = new List<Floor>();
                _allRooms = new List<Room>();
            }
            _loading = true;
            try
            {
                _cboFloor.Items.Clear();
                _cboFloor.Items.Add(new FloorOption(0, "全部楼层"));
                int selectedIdx = 0;
                for (int i = 0; i < _floors.Count; i++)
                {
                    _cboFloor.Items.Add(new FloorOption(_floors[i].Id, _floors[i].Name));
                    if (_floors[i].Id == keepFilter) selectedIdx = i + 1;
                }
                _cboFloor.SelectedIndex = selectedIdx;
            }
            finally { _loading = false; }
            ReloadGrid(selectRoomId);
        }

        private long GetFilterFloorId()
        {
            var opt = _cboFloor.SelectedItem as FloorOption;
            return opt == null ? 0 : opt.Id;
        }

        private void ReloadGrid(long selectRoomId)
        {
            long filter = GetFilterFloorId();
            _grid.SuspendLayout();
            try
            {
                _grid.Rows.Clear();
                int total = 0, occupied = 0, vacant = 0;
                int targetIndex = -1;
                foreach (var r in _allRooms)
                {
                    if (filter != 0 && r.FloorId != filter) continue;
                    total++;
                    string status = r.IsOccupied ? ("被 " + (r.CurrentEnterpriseName ?? "") + " 占用") : "空置";
                    if (r.IsOccupied) occupied++; else vacant++;
                    int idx = _grid.Rows.Add(r.Name ?? "", r.FloorName ?? "", status, r.Remark ?? "");
                    var row = _grid.Rows[idx];
                    row.Tag = r;
                    if (r.IsOccupied)
                    {
                        row.DefaultCellStyle.BackColor = Theme.SuccessBack;
                        row.DefaultCellStyle.ForeColor = Theme.Success;
                    }
                    else
                    {
                        row.DefaultCellStyle.BackColor = Color.White;
                        row.DefaultCellStyle.ForeColor = Theme.TextMain;
                    }
                    row.Cells["colStatus"].ToolTipText = status;
                    if (!string.IsNullOrEmpty(r.Remark)) row.Cells["colRemark"].ToolTipText = r.Remark;
                    row.Cells["colName"].ToolTipText = r.FullName;
                    if (r.Id == selectRoomId) targetIndex = idx;
                }
                string scope = filter == 0 ? "全部楼层" : ("楼层「" + (_cboFloor.SelectedItem as FloorOption).Text + "」");
                _lblStats.Text = string.Format("{0}：共 {1} 个房号 ｜ 空置 {2} 个 ｜ 被占用（已入驻）{3} 个", scope, total, vacant, occupied);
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

        private void AddRoom()
        {
            bool hasFloor;
            try { hasFloor = AppServices.Floors.GetAll().Count > 0; }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载楼层失败");
                Msg.Error(this, "加载楼层失败：" + ex.Message);
                return;
            }
            if (_floors.Count == 0 || !hasFloor)
            {
                Msg.Warn(this, "目前还没有任何楼层，请先在「楼层管理」中新增楼层，再添加房号。");
                return;
            }
            long defaultFloor = GetFilterFloorId();
            using (var f = new RoomEditForm(null, defaultFloor))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        _floors = AppServices.Floors.GetAll();
                        LoadFloorsAndRooms(f.SavedId, f.SavedFloorId);
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "保存房号后刷新列表失败");
                        Msg.Error(this, "房号已保存，但刷新列表失败：" + ex.Message + "\r\n请关闭窗口后重新打开查看。");
                    }
                }
            }
        }

        private void EditSelected()
        {
            long id = GetSelectedId();
            if (id == 0) { Msg.Info(this, "请先选择要编辑的房号。"); return; }
            Room room;
            try { room = AppServices.Rooms.GetById(id); }
            catch (Exception ex)
            {
                Logger.Error(ex, "读取房号失败");
                Msg.Error(this, "读取房号失败：" + ex.Message);
                return;
            }
            if (room == null) { Msg.Warn(this, "该房号已不存在，可能已被删除，请刷新后重试。"); LoadFloorsAndRooms(0, GetFilterFloorId()); return; }
            using (var f = new RoomEditForm(room, room.FloorId))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        _floors = AppServices.Floors.GetAll();
                        LoadFloorsAndRooms(f.SavedId, f.SavedFloorId);
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "保存房号后刷新列表失败");
                        Msg.Error(this, "房号已保存，但刷新列表失败：" + ex.Message + "\r\n请关闭窗口后重新打开查看。");
                    }
                }
            }
        }

        private void DeleteSelected()
        {
            long id = GetSelectedId();
            if (id == 0) { Msg.Info(this, "请先选择要删除的房号。"); return; }
            Room room = null;
            try { room = AppServices.Rooms.GetById(id); }
            catch (Exception ex)
            {
                Logger.Error(ex, "读取房号失败");
                Msg.Error(this, "读取房号失败：" + ex.Message);
                return;
            }
            if (room == null) { Msg.Warn(this, "该房号已不存在，可能已被删除，请刷新后重试。"); LoadFloorsAndRooms(0, GetFilterFloorId()); return; }
            string extra = room.IsOccupied
                ? "\r\n\r\n注意：该房号当前被企业「" + (room.CurrentEnterpriseName ?? "") + "」的合同占用，按规则不能删除；请先到对应合同中取消该房号的占用。"
                : "";
            if (!Msg.Confirm(this, "确定删除房号「" + room.FullName + "」吗？" + extra + "\r\n\r\n删除后不可恢复。")) return;
            try
            {
                AppServices.Rooms.Delete(id);
                Logger.Info("删除房号：" + room.FullName + "，Id=" + id);
                LoadFloorsAndRooms(0, GetFilterFloorId());
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex)
            {
                Logger.Error(ex, "删除房号失败");
                Msg.Error(this, "删除房号失败：" + ex.Message);
            }
        }

        private class FloorOption
        {
            public long Id;
            public string Text;
            public FloorOption(long id, string text) { Id = id; Text = text; }
            public override string ToString() { return Text; }
        }

        /// <summary>新增 / 编辑房号弹窗。</summary>
        private class RoomEditForm : Form
        {
            private readonly Room _original;
            private readonly long _defaultFloorId;
            private List<Floor> _floors = new List<Floor>();
            private ComboBox _cboFloor;
            private TextBox _txtName, _txtRemark;
            private Label _txtOccupied;
            private Button _btnSave, _btnCancel;
            private bool _loadFailed;

            public long SavedId { get; private set; }
            public long SavedFloorId { get; private set; }

            public RoomEditForm(Room room, long defaultFloorId)
            {
                _original = room;
                _defaultFloorId = defaultFloorId;
                Theme.ApplyDialogForm(this, room == null ? "新增房号" : "编辑房号", 580, 520);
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
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

                var card = new TableLayoutPanel();
                card.Dock = DockStyle.Top;
                card.AutoSize = true;
                card.BackColor = Color.White;
                card.Padding = new Padding(12, 10, 14, 10);
                card.Margin = new Padding(0, 0, 0, 8);
                card.ColumnCount = 2;
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100F));
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                card.RowCount = 3;
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 96F));

                card.Controls.Add(MakeFieldLabel("所属楼层 *"), 0, 0);
                _cboFloor = new ComboBox();
                _cboFloor.DropDownStyle = ComboBoxStyle.DropDownList;
                _cboFloor.Font = Theme.BaseFont;
                _cboFloor.Dock = DockStyle.Fill;
                _cboFloor.Margin = new Padding(0, 4, 0, 4);
                card.Controls.Add(_cboFloor, 1, 0);

                card.Controls.Add(MakeFieldLabel("房号名称 *"), 0, 1);
                _txtName = Theme.MakeTextBox(300);
                _txtName.MaxLength = 50;
                _txtName.Dock = DockStyle.Fill;
                _txtName.Margin = new Padding(0, 4, 0, 4);
                card.Controls.Add(_txtName, 1, 1);

                card.Controls.Add(MakeFieldLabel("备注（可选）"), 0, 2);
                _txtRemark = Theme.MakeTextBox(300, true);
                _txtRemark.MaxLength = 500;
                _txtRemark.Dock = DockStyle.Fill;
                _txtRemark.ScrollBars = ScrollBars.Vertical;
                _txtRemark.Margin = new Padding(0, 4, 0, 4);
                card.Controls.Add(_txtRemark, 1, 2);
                root.Controls.Add(card, 0, 0);

                var tipCard = new Panel();
                tipCard.Dock = DockStyle.Top;
                tipCard.Height = 64;
                tipCard.BackColor = Theme.PrimaryLight;
                tipCard.Padding = new Padding(10, 4, 10, 4);
                tipCard.Margin = new Padding(0, 0, 0, 8);
                _txtOccupied = new Label();
                _txtOccupied.Dock = DockStyle.Fill;
                _txtOccupied.TextAlign = ContentAlignment.MiddleLeft;
                _txtOccupied.Font = Theme.SmallFont;
                _txtOccupied.ForeColor = Theme.PrimaryDark;
                _txtOccupied.AutoEllipsis = false;
                tipCard.Controls.Add(_txtOccupied);
                root.Controls.Add(tipCard, 0, 1);

                var spacer = new Panel();
                spacer.Dock = DockStyle.Fill;
                spacer.Margin = new Padding(0);
                root.Controls.Add(spacer, 0, 2);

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
                Text = _original == null ? "新增房号" : "编辑房号";
                try { _floors = AppServices.Floors.GetAll(); }
                catch (Exception ex)
                {
                    _loadFailed = true;
                    Logger.Error(ex, "加载楼层失败");
                    _floors = new List<Floor>();
                    Msg.Error(this, "加载楼层失败：" + ex.Message + "\r\n当前离线或数据库不可用，为避免把房号归到错误楼层，本窗口不能保存。");
                }
                _floors.RemoveAll(delegate(Floor f) { return f == null; });
                _cboFloor.Items.Clear();
                foreach (var f in _floors) _cboFloor.Items.Add(new FloorOption(f.Id, f.Name));
                long target = _original != null ? _original.FloorId : _defaultFloorId;
                int sel = -1;
                for (int i = 0; i < _floors.Count; i++) { if (_floors[i].Id == target) { sel = i; break; } }
                _cboFloor.SelectedIndex = sel >= 0 ? sel : (_floors.Count > 0 ? 0 : -1);
                if (_original != null)
                {
                    _txtName.Text = _original.Name ?? "";
                    _txtRemark.Text = _original.Remark ?? "";
                }
                else
                {
                    _txtName.Text = "";
                    _txtRemark.Text = "";
                }
                if (_loadFailed)
                {
                    _btnSave.Enabled = false;
                    _txtOccupied.Text = "加载楼层失败，无法保存房号。请关闭本窗口后重试。";
                }
                else if (_floors.Count == 0)
                {
                    _btnSave.Enabled = false;
                    _txtOccupied.Text = "目前没有任何楼层，无法保存房号。请关闭本窗口，先在「楼层管理」中新增楼层。";
                }
                else if (_original != null && _original.IsOccupied)
                {
                    _txtOccupied.Text = "该房号当前被企业「" + (_original.CurrentEnterpriseName ?? "") + "」的合同占用。修改仅影响楼层归属、房号名称与备注；如需释放，请到对应合同中取消勾选该房号。";
                }
                else
                {
                    _txtOccupied.Text = "规则：同一楼层下房号名称不能重复；房号不带面积；同一时间只能被一份现行合同占用；被占用的房号不能删除。";
                }
                _txtName.Focus();
                _txtName.SelectAll();
            }

            private void OnSaveClick(object sender, EventArgs e)
            {
                if (_loadFailed)
                {
                    Msg.Warn(this, "楼层清单加载失败，无法保存房号，请关闭窗口后重试。");
                    return;
                }
                string name = (_txtName.Text ?? "").Trim();
                if (_cboFloor.SelectedItem == null) { Msg.Warn(this, "请选择所属楼层。"); return; }
                long floorId = ((FloorOption)_cboFloor.SelectedItem).Id;
                if (name.Length == 0) { Msg.Warn(this, "请填写房号名称。"); _txtName.Focus(); return; }
                if (name.Length > 50) { Msg.Warn(this, "房号名称不能超过 50 个字符。"); _txtName.Focus(); return; }
                string remark = (_txtRemark.Text ?? "").Trim();
                if (remark.Length > 500) { Msg.Warn(this, "备注不能超过 500 个字符。"); _txtRemark.Focus(); return; }
                var r = new Room
                {
                    Id = _original == null ? 0 : _original.Id,
                    FloorId = floorId,
                    Name = name,
                    Remark = remark.Length == 0 ? null : remark
                };
                try
                {
                    long id = AppServices.Rooms.Save(r);
                    SavedId = id;
                    SavedFloorId = floorId;
                    Logger.Info((_original == null ? "新增" : "编辑") + "房号：" + name + "，楼层Id=" + floorId + "，房号Id=" + id);
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
                catch (Exception ex)
                {
                    Logger.Error(ex, "保存房号失败");
                    Msg.Error(this, "保存房号失败：" + ex.Message);
                }
            }
        }
    }
}
