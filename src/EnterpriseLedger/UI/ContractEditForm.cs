using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 新增 / 编辑合同。一家企业可有多份合同（各列一条，不累加）；
    /// 关联房号可多选，已被其他现行合同占用的房号不可选。
    /// </summary>
    public class ContractEditForm : Form
    {
        private readonly long _enterpriseId;
        private long _contractId;
        private Enterprise _enterprise;
        private Contract _existing;
        private bool _notFound;
        private bool _roomsLoadFailed;

        private TextBox _txtNo, _txtDeposit, _txtPrice, _txtRemark;
        private DateTimePicker _dtpStart, _dtpEnd;
        private BufferedDataGridView _gridRooms;
        private Button _btnSave, _btnCancel;
        private Label _lblTitle;
        private readonly HashSet<long> _existingRoomIds = new HashSet<long>();

        public long SavedId { get; private set; }
        public string SavedContractNo { get; private set; }

        public ContractEditForm(long enterpriseId, long contractId)
        {
            _enterpriseId = enterpriseId;
            _contractId = contractId;
            Theme.ApplyDialogForm(this, contractId == 0 ? "新增合同" : "编辑合同", 860, 660);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            MinimumSize = new Size(760, 560);
            BuildUi();
            Shown += delegate
            {
                if (_notFound) { Msg.Warn(this, "数据已不存在，可能已被删除，请刷新后重试。"); Close(); }
            };
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.WindowBack;
            root.Padding = new Padding(12, 10, 12, 10);
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            // ---------- 基本信息 ----------
            var info = new TableLayoutPanel();
            info.Dock = DockStyle.Top;
            info.AutoSize = true;
            info.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            info.BackColor = Color.White;
            info.Padding = new Padding(12, 8, 12, 8);
            info.Margin = new Padding(0, 0, 0, 8);
            info.ColumnCount = 4;
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            // 一次性定义 5 行（标题 / 两行字段 / 单价行 / 备注行）；若先添加控件再追加 RowStyles，
            // TableLayoutPanel 会为越界行自动补默认样式，导致样式条目多于实际行、行高错位。
            info.RowCount = 5;
            for (int i = 0; i < 4; i++) info.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, 70F));

            _lblTitle = new Label();
            _lblTitle.AutoSize = false;
            _lblTitle.Dock = DockStyle.Fill;
            _lblTitle.Height = 30;
            _lblTitle.Font = Theme.BoldFont;
            _lblTitle.ForeColor = Theme.PrimaryDark;
            _lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblTitle.Margin = new Padding(0, 0, 0, 4);
            info.Controls.Add(_lblTitle, 0, 0);
            info.SetColumnSpan(_lblTitle, 4);

            _txtNo = Theme.MakeTextBox(220);
            _txtNo.MaxLength = 50;
            _dtpStart = Theme.MakeDatePicker();
            _dtpEnd = Theme.MakeDatePicker();
            _txtDeposit = Theme.MakeTextBox(160);
            _txtDeposit.MaxLength = 18;
            _txtDeposit.TextAlign = HorizontalAlignment.Right;
            _txtPrice = Theme.MakeTextBox(160);
            _txtPrice.MaxLength = 18;
            _txtPrice.TextAlign = HorizontalAlignment.Right;
            _txtRemark = Theme.MakeTextBox(400, true);
            _txtRemark.MaxLength = 1000;
            _txtRemark.ScrollBars = ScrollBars.Vertical;

            AddPair(info, 1, "合同编号（可选）", _txtNo, "租赁起始日期 *", _dtpStart);
            AddPair(info, 2, "租赁结束日期 *", _dtpEnd, "押金（元）", _txtDeposit);

            var lPrice = Caption("单价（元/㎡/天）");
            info.Controls.Add(lPrice, 0, 3);
            _txtPrice.Dock = DockStyle.Fill;
            _txtPrice.Margin = new Padding(0, 4, 14, 4);
            info.Controls.Add(_txtPrice, 1, 3);
            var lPriceHint = new Label();
            lPriceHint.Text = "单价只作显示参照，不参与任何计算；租金在各租金段中手动填写。";
            lPriceHint.AutoSize = false;
            lPriceHint.Dock = DockStyle.Fill;
            lPriceHint.TextAlign = ContentAlignment.MiddleLeft;
            lPriceHint.ForeColor = Theme.TextMuted;
            lPriceHint.Font = Theme.SmallFont;
            lPriceHint.Margin = new Padding(0, 4, 0, 4);
            info.Controls.Add(lPriceHint, 2, 3);
            info.SetColumnSpan(lPriceHint, 2);
            var lRemark = Caption("备注");
            lRemark.Margin = new Padding(0, 8, 10, 0);
            info.Controls.Add(lRemark, 0, 4);
            _txtRemark.Dock = DockStyle.Fill;
            _txtRemark.Margin = new Padding(0, 4, 0, 4);
            info.Controls.Add(_txtRemark, 1, 4);
            info.SetColumnSpan(_txtRemark, 3);
            root.Controls.Add(info, 0, 0);

            // ---------- 关联房号 ----------
            var gbRooms = Theme.MakeGroup("关联房号（可多选；同一房号同一时间只能被一份现行合同占用）");
            gbRooms.Dock = DockStyle.Fill;
            gbRooms.Margin = new Padding(0, 0, 0, 8);
            var roomLayout = new TableLayoutPanel();
            roomLayout.Dock = DockStyle.Fill;
            roomLayout.ColumnCount = 1;
            roomLayout.RowCount = 2;
            roomLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            roomLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            roomLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var hint = new Label();
            hint.Text = "仅显示和选择房号标识；房号与楼层由「楼层房号管理」维护，面积在楼层级填写。灰显行已被其他合同占用，不可选择。";
            hint.AutoEllipsis = true;
            hint.Dock = DockStyle.Fill;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.ForeColor = Theme.TextMuted;
            hint.Font = Theme.SmallFont;
            hint.Padding = new Padding(4, 0, 0, 0);
            roomLayout.Controls.Add(hint, 0, 0);

            _gridRooms = new BufferedDataGridView();
            _gridRooms.Dock = DockStyle.Fill;
            _gridRooms.BackgroundColor = Color.White;
            _gridRooms.BorderStyle = BorderStyle.FixedSingle;
            _gridRooms.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            _gridRooms.GridColor = Theme.GridLine;
            _gridRooms.EnableHeadersVisualStyles = false;
            _gridRooms.ColumnHeadersDefaultCellStyle.BackColor = Theme.HeaderBack;
            _gridRooms.ColumnHeadersDefaultCellStyle.ForeColor = Theme.HeaderFore;
            _gridRooms.ColumnHeadersDefaultCellStyle.Font = Theme.BoldFont;
            _gridRooms.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _gridRooms.ColumnHeadersHeight = 32;
            _gridRooms.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _gridRooms.RowTemplate.Height = 30;
            _gridRooms.AllowUserToAddRows = false;
            _gridRooms.AllowUserToDeleteRows = false;
            _gridRooms.AllowUserToResizeRows = false;
            _gridRooms.AutoGenerateColumns = false;
            _gridRooms.RowHeadersVisible = false;
            _gridRooms.MultiSelect = false;
            _gridRooms.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _gridRooms.EditMode = DataGridViewEditMode.EditOnEnter;
            _gridRooms.BackgroundColor = Color.White;
            _gridRooms.DefaultCellStyle.Font = Theme.BaseFont;
            _gridRooms.DefaultCellStyle.ForeColor = Theme.TextMain;
            _gridRooms.AlternatingRowsDefaultCellStyle.BackColor = Theme.AlternateRow;

            var colPick = new DataGridViewCheckBoxColumn();
            colPick.Name = "colRoomPick";
            colPick.HeaderText = "选择";
            colPick.Width = 56;
            colPick.ReadOnly = false;
            colPick.SortMode = DataGridViewColumnSortMode.NotSortable;
            _gridRooms.Columns.Add(colPick);
            _gridRooms.Columns.Add(AddReadOnlyColumn("colRoomFloor", "楼层", 100));
            _gridRooms.Columns.Add(AddReadOnlyColumn("colRoomName", "房号", 100));
            _gridRooms.Columns.Add(AddReadOnlyColumn("colRoomState", "占用状态", 140));
            var colTenant = AddReadOnlyColumn("colRoomTenant", "当前承租企业", 220);
            colTenant.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridRooms.Columns.Add(colTenant);

            _gridRooms.CurrentCellDirtyStateChanged += delegate
            {
                if (_gridRooms.IsCurrentCellDirty) _gridRooms.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _gridRooms.CellContentClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                // 只允许通过复选框列切换，避免误触其它列
                if (e.RowIndex >= 0 && e.ColumnIndex == 0 && _gridRooms.Rows[e.RowIndex].Cells[0].ReadOnly)
                {
                    _gridRooms.InvalidateCell(0, e.RowIndex);
                }
            };
            roomLayout.Controls.Add(_gridRooms, 0, 1);
            gbRooms.Controls.Add(roomLayout);
            root.Controls.Add(gbRooms, 0, 1);

            // ---------- 按钮 ----------
            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Theme.WindowBack;
            bar.Margin = new Padding(0);
            _btnCancel = Theme.MakeButton("取消", false, 92);
            _btnCancel.Margin = new Padding(8, 6, 0, 0);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnSave = Theme.MakeButton("保存合同", true, 110);
            _btnSave.Margin = new Padding(8, 6, 0, 0);
            _btnSave.Click += OnSaveClick;
            bar.Controls.Add(_btnCancel);
            bar.Controls.Add(_btnSave);
            CancelButton = _btnCancel;
            root.Controls.Add(bar, 0, 2);

            Controls.Add(root);

            _dtpStart.Value = DateTime.Today;
            _dtpEnd.Value = DateTime.Today.AddYears(1).AddDays(-1);
            Load += delegate { LoadData(); };
        }

        private static Label Caption(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.ForeColor = Theme.TextMain;
            l.Margin = new Padding(0, 0, 8, 0);
            return l;
        }

        private static void AddPair(TableLayoutPanel panel, int row, string label1, Control editor1, string label2, Control editor2)
        {
            var l1 = Caption(label1);
            l1.Dock = DockStyle.Fill;
            l1.TextAlign = ContentAlignment.MiddleLeft;
            l1.Margin = new Padding(0, 0, 8, 0);
            panel.Controls.Add(l1, 0, row);
            editor1.Dock = DockStyle.Fill;
            editor1.Margin = new Padding(0, 4, 16, 4);
            panel.Controls.Add(editor1, 1, row);

            var l2 = Caption(label2);
            l2.Dock = DockStyle.Fill;
            l2.TextAlign = ContentAlignment.MiddleLeft;
            l2.Margin = new Padding(0, 0, 8, 0);
            panel.Controls.Add(l2, 2, row);
            editor2.Dock = DockStyle.Fill;
            editor2.Margin = new Padding(0, 4, 0, 4);
            panel.Controls.Add(editor2, 3, row);
        }

        private static DataGridViewTextBoxColumn AddReadOnlyColumn(string name, string header, int width)
        {
            var c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.Width = width;
            c.ReadOnly = true;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private void LoadData()
        {
            _enterprise = AppServices.Enterprises.GetById(_enterpriseId);
            if (_enterprise == null) { _notFound = true; return; }

            if (_contractId != 0)
            {
                _existing = AppServices.Contracts.GetById(_contractId);
                if (_existing == null || _existing.EnterpriseId != _enterpriseId) { _notFound = true; return; }
                Text = "编辑合同";
                _txtNo.Text = _existing.ContractNo ?? "";
                _dtpStart.Value = _existing.StartDate;
                _dtpEnd.Value = _existing.EndDate;
                _txtDeposit.Text = _existing.Deposit.ToString("0.00", CultureInfo.InvariantCulture);
                _txtPrice.Text = _existing.UnitPrice.HasValue ? _existing.UnitPrice.Value.ToString("0.00##", CultureInfo.InvariantCulture) : "";
                _txtRemark.Text = _existing.Remark ?? "";
                if (_existing.Rooms != null)
                    foreach (var r in _existing.Rooms) _existingRoomIds.Add(r.Id);
                _lblTitle.Text = "所属企业：" + _enterprise.Name + "    （编辑合同；该企业共 " + _existing.EnterpriseContractCount + " 份合同，各自独立、不累加）";
            }
            else
            {
                _existing = new Contract { EnterpriseId = _enterpriseId, StartDate = DateTime.Today, EndDate = DateTime.Today.AddYears(1).AddDays(-1) };
                Text = "新增合同";
                _lblTitle.Text = "所属企业：" + _enterprise.Name + "    （新增合同；一家企业可有多份合同，每份独立一行、不累加）";
            }

            // 房号清单
            _gridRooms.Rows.Clear();
            List<Room> rooms;
            _roomsLoadFailed = false;
            try { rooms = AppServices.Rooms.GetAll(); }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载房号清单失败");
                _roomsLoadFailed = true;
                Msg.Error(this, "加载房号清单失败：" + ex.Message + "\r\n\r\n为避免误清空合同已关联的房号，在房号清单成功加载前不能保存本合同。请关闭后重试。");
                _btnSave.Enabled = false;
                rooms = new List<Room>();
            }
            foreach (var r in rooms)
            {
                bool mine = _existingRoomIds.Contains(r.Id);
                bool other = r.IsOccupied && r.CurrentContractId.HasValue && r.CurrentContractId.Value != _contractId;
                string state = mine ? "本合同占用" : (other ? "已占用" : (r.IsOccupied ? "已占用" : "空置"));
                string tenant = other ? (r.CurrentEnterpriseName ?? "") : (mine ? (_enterprise.Name ?? "") : "—");
                int idx = _gridRooms.Rows.Add(mine, r.FloorName ?? "", r.Name ?? "", state, tenant);
                var row = _gridRooms.Rows[idx];
                row.Tag = r;
                if (other)
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(242, 242, 242);
                    row.DefaultCellStyle.ForeColor = Color.FromArgb(150, 150, 150);
                    row.DefaultCellStyle.SelectionBackColor = Color.FromArgb(225, 228, 232);
                    row.DefaultCellStyle.SelectionForeColor = Theme.TextMuted;
                    row.Cells[0].ReadOnly = true;
                    row.Cells[0].Value = false;
                    row.Cells[3].Style.ForeColor = Theme.Danger;
                    row.Cells[3].Style.SelectionForeColor = Theme.Danger;
                    row.Cells[0].ToolTipText = "该房号已被其他现行合同占用，不能重复分配。";
                    row.Cells[3].ToolTipText = "该房号已被其他现行合同占用（" + tenant + "），不能选择。";
                }
                else if (mine)
                {
                    row.Cells[3].Style.ForeColor = Theme.Success;
                }
                else
                {
                    row.Cells[3].Style.ForeColor = Theme.TextMuted;
                }
            }
            _gridRooms.ClearSelection();
            _gridRooms.CurrentCell = null;
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_notFound) { Close(); return; }
            if (_enterprise == null) { Msg.Warn(this, "所属企业已不存在，请关闭后刷新重试。"); return; }
            if (_roomsLoadFailed)
            {
                Msg.Warn(this, "房号清单未能加载，无法确认房号关联；为避免误清空已有关联房号，本次不能保存。请关闭本窗口后重试。");
                return;
            }
            if (_gridRooms.IsCurrentCellInEditMode)
            {
                try { _gridRooms.EndEdit(); } catch { }
            }
            _gridRooms.CommitEdit(DataGridViewDataErrorContexts.Commit);
            _gridRooms.EndEdit();

            decimal deposit;
            if (!decimal.TryParse((_txtDeposit.Text ?? "").Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out deposit) &&
                !decimal.TryParse((_txtDeposit.Text ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out deposit))
            {
                Msg.Warn(this, "押金请输入有效金额（例如 5000.00），没有押金请填 0。");
                _txtDeposit.Focus();
                _txtDeposit.SelectAll();
                return;
            }
            decimal? price = null;
            string priceText = (_txtPrice.Text ?? "").Trim();
            if (priceText.Length > 0)
            {
                decimal pv;
                if (!decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.CurrentCulture, out pv) &&
                    !decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out pv))
                {
                    Msg.Warn(this, "单价请输入有效数字（元/㎡/天），或留空表示不填写。");
                    _txtPrice.Focus();
                    _txtPrice.SelectAll();
                    return;
                }
                price = pv;
            }
            if (_dtpEnd.Value.Date < _dtpStart.Value.Date)
            {
                Msg.Warn(this, "合同结束日期不能早于起始日期。");
                _dtpEnd.Focus();
                return;
            }
            if (deposit < 0m) { Msg.Warn(this, "押金不能为负数。"); _txtDeposit.Focus(); _txtDeposit.SelectAll(); return; }

            var roomIds = new List<long>();
            foreach (DataGridViewRow row in _gridRooms.Rows)
            {
                var r = row.Tag as Room;
                if (r == null) continue;
                if (row.Cells[0].ReadOnly) continue;
                if (row.Cells[0].Value is bool && (bool)row.Cells[0].Value) roomIds.Add(r.Id);
            }

            var c = new Contract
            {
                Id = _contractId,
                EnterpriseId = _enterpriseId,
                ContractNo = _txtNo.Text,
                StartDate = _dtpStart.Value.Date,
                EndDate = _dtpEnd.Value.Date,
                Deposit = decimal.Round(deposit, 2, MidpointRounding.AwayFromZero),
                UnitPrice = price,
                Remark = _txtRemark.Text
            };
            try
            {
                long id = AppServices.Contracts.Save(c, roomIds);
                SavedId = id;
                // 新增成功后记住已生成的合同 Id：即使后续步骤（如关闭窗口）出错后用户再次点击保存，也不会重复插入第二份合同。
                _contractId = id;
                c.Id = id;
                _existingRoomIds.Clear();
                foreach (var rid in roomIds) _existingRoomIds.Add(rid);
                SavedContractNo = string.IsNullOrWhiteSpace(c.ContractNo) ? "" : c.ContractNo.Trim();
                Logger.Info((_contractId == 0 ? "新增" : "编辑") + "合同：企业=" + _enterprise.Name + "，合同Id=" + id + "，期限 " + c.StartDate.ToString("yyyy-MM-dd") + " ~ " + c.EndDate.ToString("yyyy-MM-dd") + "，房号 " + roomIds.Count + " 个");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex)
            {
                Msg.Warn(this, ex.Message);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存合同失败");
                Msg.Error(this, "保存合同失败：" + ex.Message);
            }
        }
    }
}
