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
    /// 新增 / 编辑租金段。租金段只包含：期间起止 + 交租日期 + 应收金额 + 备注。
    /// 不设单价、不设实收金额/实收日期（实收由收款流水聚合）。
    /// </summary>
    public class RentSegmentEditForm : Form
    {
        private readonly long _contractId;
        private readonly long _segmentId;
        private Contract _contract;
        private RentSegment _existing;
        private Enterprise _enterprise;
        private bool _notFound;

        private TextBox _txtAmount, _txtRemark;
        private DateTimePicker _dtpStart, _dtpEnd, _dtpDue;
        private Label _lblTitle, _lblPaid, _lblHint;
        private Button _btnSave, _btnCancel;

        public long SavedId { get; private set; }

        public RentSegmentEditForm(long contractId, long segmentId)
        {
            _contractId = contractId;
            _segmentId = segmentId;
            Theme.ApplyDialogForm(this, segmentId == 0 ? "新增租金段" : "编辑租金段", 660, 520);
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
            root.Padding = new Padding(14, 10, 14, 10);
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var card = new TableLayoutPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.BackColor = Color.White;
            card.Padding = new Padding(14, 10, 14, 10);
            card.Margin = new Padding(0, 0, 0, 8);
            card.ColumnCount = 2;
            // 先一次性声明 7 行及各自行高（标题 / 4 个字段 / 提示 / 备注），再往表里放控件；
            // 原实现每添加一行就追加一次 RowStyle，而 TableLayoutPanel 在越界添加控件时已自动补过默认行样式，行高因此错位。
            card.RowCount = 7;
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            for (int i = 0; i < 4; i++) card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _lblTitle = new Label();
            _lblTitle.AutoSize = false;
            _lblTitle.Dock = DockStyle.Fill;
            _lblTitle.Height = 44;
            _lblTitle.Font = Theme.BoldFont;
            _lblTitle.ForeColor = Theme.PrimaryDark;
            _lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblTitle.Margin = new Padding(0, 0, 0, 4);
            card.Controls.Add(_lblTitle, 0, 0);
            card.SetColumnSpan(_lblTitle, 2);

            _dtpStart = Theme.MakeDatePicker();
            _dtpEnd = Theme.MakeDatePicker();
            _dtpDue = Theme.MakeDatePicker();
            _txtAmount = Theme.MakeTextBox(200);
            _txtAmount.MaxLength = 18;
            _txtAmount.TextAlign = HorizontalAlignment.Right;
            _txtRemark = Theme.MakeTextBox(380, true);
            _txtRemark.MaxLength = 500;
            _txtRemark.ScrollBars = ScrollBars.Vertical;

            AddRow(card, 1, "租金段开始日期 *", _dtpStart);
            AddRow(card, 2, "租金段结束日期 *", _dtpEnd);
            AddRow(card, 3, "交租日期 *", _dtpDue);
            AddRow(card, 4, "应收金额（元）*", _txtAmount);

            _lblHint = new Label();
            _lblHint.AutoSize = false;
            _lblHint.Dock = DockStyle.Fill;
            _lblHint.Height = 30;
            _lblHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblHint.ForeColor = Theme.TextMuted;
            _lblHint.Font = Theme.SmallFont;
            _lblHint.Text = "租金手动填写；租金段必须落在合同期限内，且不能与同合同的其他租金段期间重叠。";
            _lblHint.Margin = new Padding(0, 2, 0, 2);
            card.Controls.Add(_lblHint, 1, 5);

            AddRow(card, 6, "备注", _txtRemark);

            var paidPanel = new Panel();
            paidPanel.Dock = DockStyle.Fill;
            paidPanel.BackColor = Theme.PrimaryLight;
            paidPanel.Padding = new Padding(12, 8, 12, 8);
            paidPanel.Margin = new Padding(0, 0, 0, 8);
            _lblPaid = new Label();
            _lblPaid.Dock = DockStyle.Fill;
            _lblPaid.TextAlign = ContentAlignment.MiddleLeft;
            _lblPaid.ForeColor = Theme.PrimaryDark;
            _lblPaid.AutoEllipsis = true;
            paidPanel.Controls.Add(_lblPaid);
            root.Controls.Add(card, 0, 0);
            root.Controls.Add(paidPanel, 0, 1);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Theme.WindowBack;
            bar.Margin = new Padding(0);
            _btnCancel = Theme.MakeButton("取消", false, 92);
            _btnCancel.Margin = new Padding(8, 6, 0, 0);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnSave = Theme.MakeButton("保存租金段", true, 110);
            _btnSave.Margin = new Padding(8, 6, 0, 0);
            _btnSave.Click += OnSaveClick;
            bar.Controls.Add(_btnCancel);
            bar.Controls.Add(_btnSave);
            AcceptButton = _btnSave;
            CancelButton = _btnCancel;
            root.Controls.Add(bar, 0, 2);

            Controls.Add(root);
            Load += delegate { LoadData(); };
        }

        private static void AddRow(TableLayoutPanel card, int row, string caption, Control editor)
        {
            var l = new Label();
            l.Text = caption;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.ForeColor = Theme.TextMain;
            l.Margin = new Padding(0, 0, 10, 0);
            card.Controls.Add(l, 0, row);
            editor.Dock = DockStyle.Fill;
            editor.Margin = new Padding(0, 4, 0, 4);
            card.Controls.Add(editor, 1, row);
        }

        private void LoadData()
        {
            _contract = AppServices.Contracts.GetById(_contractId);
            if (_contract == null) { _notFound = true; return; }
            _enterprise = AppServices.Enterprises.GetById(_contract.EnterpriseId);
            string entName = _enterprise != null ? _enterprise.Name : (_contract.EnterpriseName ?? "");
            string no = string.IsNullOrWhiteSpace(_contract.ContractNo) ? "（未填编号）" : _contract.ContractNo;
            _lblTitle.Text = "所属合同：" + entName + "    " + no + "\r\n合同期限：" + DateHelper.Display(_contract.StartDate) + " ~ " + DateHelper.Display(_contract.EndDate)
                             + "    （一家企业可有 " + _contract.EnterpriseContractCount + " 份合同，本租金段只属于当前合同）";

            if (_segmentId != 0)
            {
                _existing = AppServices.Segments.GetById(_segmentId);
                if (_existing == null || _existing.ContractId != _contractId) { _notFound = true; return; }
                Text = "编辑租金段";
                _dtpStart.Value = _existing.PeriodStart;
                _dtpEnd.Value = _existing.PeriodEnd;
                _dtpDue.Value = _existing.DueDate;
                _txtAmount.Text = _existing.AmountDue.ToString("0.00", CultureInfo.InvariantCulture);
                _txtRemark.Text = _existing.Remark ?? "";
                _lblPaid.Text = string.Format("该租金段当前已收 {0} 元（{1} 笔收款流水），未收 {2} 元。实收金额由收款流水自动汇总，本表不能直接修改；修改应收金额后不得小于已收金额。",
                    MoneyHelper.DisplayPlain(_existing.PaidAmount), _existing.PaymentCount, MoneyHelper.DisplayPlain(_existing.AmountDue - _existing.PaidAmount));
            }
            else
            {
                _existing = new RentSegment { ContractId = _contractId };
                Text = "新增租金段";
                DateTime start = _contract.StartDate;
                var siblings = AppServices.Segments.GetByContract(_contractId);
                if (siblings != null && siblings.Count > 0)
                {
                    DateTime maxEnd = DateTime.MinValue;
                    foreach (var s in siblings) if (s.PeriodEnd > maxEnd) maxEnd = s.PeriodEnd;
                    if (maxEnd < _contract.EndDate) start = maxEnd.AddDays(1);
                }
                DateTime end = start.AddMonths(12).AddDays(-1);
                if (end > _contract.EndDate) end = _contract.EndDate;
                if (end < start) { start = _contract.StartDate; end = _contract.EndDate; }
                _dtpStart.Value = start;
                _dtpEnd.Value = end;
                _dtpDue.Value = start;
                _txtAmount.Text = "";
                _lblPaid.Text = "新增租金段：只需填写期间、交租日期和应收金额；收款流水请在保存后的“收款记录”中逐笔登记。";
            }
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_notFound) { Close(); return; }
            if (_contract == null) { Msg.Warn(this, "所属合同已不存在，请关闭后刷新重试。"); return; }
            string text = (_txtAmount.Text ?? "").Trim();
            decimal amount;
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) &&
                !decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            {
                Msg.Warn(this, "应收金额请输入有效数字（元），例如 12000 或 12000.50。");
                _txtAmount.Focus();
                _txtAmount.SelectAll();
                return;
            }
            if (amount <= 0m)
            {
                Msg.Warn(this, "应收金额必须大于 0。");
                _txtAmount.Focus();
                _txtAmount.SelectAll();
                return;
            }
            if (amount > 1000000000000m)
            {
                Msg.Warn(this, "应收金额过大，请检查输入。");
                _txtAmount.Focus();
                _txtAmount.SelectAll();
                return;
            }
            if (_dtpEnd.Value.Date < _dtpStart.Value.Date)
            {
                Msg.Warn(this, "租金段的结束日期不能早于开始日期。");
                _dtpEnd.Focus();
                return;
            }
            if (_dtpStart.Value.Date < _contract.StartDate || _dtpEnd.Value.Date > _contract.EndDate)
            {
                Msg.Warn(this, "租金段期间必须落在合同期限内（" + DateHelper.Display(_contract.StartDate) + " ~ " + DateHelper.Display(_contract.EndDate) + "）。");
                return;
            }

            var s = new RentSegment
            {
                Id = _segmentId,
                ContractId = _contractId,
                PeriodStart = _dtpStart.Value.Date,
                PeriodEnd = _dtpEnd.Value.Date,
                DueDate = _dtpDue.Value.Date,
                AmountDue = decimal.Round(amount, 2, MidpointRounding.AwayFromZero),
                Remark = _txtRemark.Text
            };
            try
            {
                long id = AppServices.Segments.Save(s);
                SavedId = id;
                Logger.Info((_segmentId == 0 ? "新增" : "编辑") + "租金段：合同Id=" + _contractId + "，租金段Id=" + id + "，期间 " + s.PeriodStart.ToString("yyyy-MM-dd") + " ~ " + s.PeriodEnd.ToString("yyyy-MM-dd") + "，交租日 " + s.DueDate.ToString("yyyy-MM-dd") + "，应收 " + s.AmountDue.ToString("0.00", CultureInfo.InvariantCulture));
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex)
            {
                Msg.Warn(this, ex.Message);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存租金段失败");
                Msg.Error(this, "保存租金段失败：" + ex.Message);
            }
        }
    }
}
