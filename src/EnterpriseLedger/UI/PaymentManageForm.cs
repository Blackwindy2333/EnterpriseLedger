using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 收款流水管理（方案 B）：一条租金段可登记多笔收款（分次 / 跨年）。
    /// 实收金额由流水实时聚合；超收只弹确认框、不阻断。
    /// </summary>
    public class PaymentManageForm : Form
    {
        private readonly long _segmentId;
        private RentSegment _segment;

        private Label _lblInfo1, _lblInfo2, _lblStatus, _lblHint;
        private BufferedDataGridView _grid;
        private Button _btnAdd, _btnEdit, _btnDelete, _btnClose;

        public PaymentManageForm(long segmentId)
        {
            _segmentId = segmentId;
            Theme.ApplyDialogForm(this, "收款记录", 860, 620);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            MinimumSize = new Size(760, 520);
            BuildUi();
            Load += delegate { Reload(0); };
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
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            // ---------- 头部信息卡 ----------
            var card = new TableLayoutPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.BackColor = Color.White;
            card.Padding = new Padding(12, 8, 12, 8);
            card.Margin = new Padding(0, 0, 0, 8);
            card.ColumnCount = 1;
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _lblInfo1 = new Label();
            _lblInfo1.AutoSize = false;
            _lblInfo1.Dock = DockStyle.Fill;
            _lblInfo1.Height = 24;
            _lblInfo1.TextAlign = ContentAlignment.MiddleLeft;
            _lblInfo1.ForeColor = Theme.TextMain;
            _lblInfo1.AutoEllipsis = true;
            card.Controls.Add(_lblInfo1, 0, 0);

            _lblInfo2 = new Label();
            _lblInfo2.AutoSize = false;
            _lblInfo2.Dock = DockStyle.Fill;
            _lblInfo2.Height = 30;
            _lblInfo2.TextAlign = ContentAlignment.MiddleLeft;
            _lblInfo2.Font = Theme.BoldFont;
            _lblInfo2.ForeColor = Theme.PrimaryDark;
            _lblInfo2.AutoEllipsis = true;
            card.Controls.Add(_lblInfo2, 0, 1);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.Height = 24;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatus.Font = Theme.BoldFont;
            _lblStatus.AutoEllipsis = true;
            card.Controls.Add(_lblStatus, 0, 2);
            root.Controls.Add(card, 0, 0);

            // ---------- 流水列表 ----------
            var gb = Theme.MakeGroup("收款流水明细（按收款日期倒序；双击一行可编辑）");
            gb.Dock = DockStyle.Fill;
            gb.Margin = new Padding(0, 0, 0, 4);
            _grid = new BufferedDataGridView();
            Theme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.ReadOnly = true;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            Theme.AddTextColumn(_grid, "colPayDate", "收款日期", 22F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 100;
            Theme.AddTextColumn(_grid, "colPayAmount", "收款金额（元）", 24F, DataGridViewContentAlignment.MiddleRight, "N2").MinimumWidth = 120;
            Theme.AddTextColumn(_grid, "colPayRemark", "备注（银行转账 / 现金等）", 44F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 120;
            Theme.AddTextColumn(_grid, "colPayCreated", "登记时间", 26F, DataGridViewContentAlignment.MiddleCenter, null, true).MinimumWidth = 130;
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OnEditClick(); };
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            gb.Controls.Add(_grid);
            root.Controls.Add(gb, 0, 1);

            _lblHint = new Label();
            _lblHint.Dock = DockStyle.Fill;
            _lblHint.AutoEllipsis = true;
            _lblHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblHint.ForeColor = Theme.TextMuted;
            _lblHint.Font = Theme.SmallFont;
            _lblHint.Text = "规则：收款金额必须大于 0，收款日期必填（默认今天）；收款日期不限制在租金段期间内，允许预付或逾期补交；累计实收超过应收时只弹确认框、不阻断；删除租金段会级联删除其全部收款。";
            root.Controls.Add(_lblHint, 0, 2);

            // ---------- 按钮 ----------
            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Theme.WindowBack;
            bar.Margin = new Padding(0);
            _btnClose = Theme.MakeButton("关闭", false, 88);
            _btnClose.Margin = new Padding(8, 6, 0, 0);
            _btnClose.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnDelete = Theme.MakeButton("删除收款", false, 96);
            _btnDelete.Margin = new Padding(8, 6, 0, 0);
            _btnDelete.Click += delegate { OnDeleteClick(); };
            _btnEdit = Theme.MakeButton("编辑收款", false, 96);
            _btnEdit.Margin = new Padding(8, 6, 0, 0);
            _btnEdit.Click += delegate { OnEditClick(); };
            _btnAdd = Theme.MakeButton("＋ 新增收款", true, 116);
            _btnAdd.Margin = new Padding(8, 6, 0, 0);
            _btnAdd.Click += delegate { OnAddClick(); };
            bar.Controls.Add(_btnClose);
            bar.Controls.Add(_btnDelete);
            bar.Controls.Add(_btnEdit);
            bar.Controls.Add(_btnAdd);
            CancelButton = _btnClose;
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
        }

        private Payment GetSelectedPayment()
        {
            if (_grid.CurrentRow == null) return null;
            return _grid.CurrentRow.Tag as Payment;
        }

        private void UpdateButtons()
        {
            bool has = GetSelectedPayment() != null;
            if (_btnEdit != null) _btnEdit.Enabled = has;
            if (_btnDelete != null) _btnDelete.Enabled = has;
        }

        private void Reload(long selectPaymentId)
        {
            _segment = AppServices.Segments.GetById(_segmentId);
            if (_segment == null)
            {
                Msg.Warn(this, "该租金段已不存在，可能已被删除，请返回主界面刷新。");
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            var s = _segment;
            int advance = 30;
            try { advance = AppServices.Settings.GetSettings().RemindAdvanceDays; } catch { }
            var st = RentStatusService.Evaluate(s, DateTime.Today, advance);

            string contractNo = string.IsNullOrWhiteSpace(s.ContractNo) ? "（未填编号）" : s.ContractNo;
            _lblInfo1.Text = "企业：" + (s.EnterpriseName ?? "") + "    合同：" + contractNo
                             + "    租金段：" + s.PeriodStart.ToString("yyyy-MM-dd") + " ~ " + s.PeriodEnd.ToString("yyyy-MM-dd")
                             + "    交租日期：" + s.DueDate.ToString("yyyy-MM-dd");

            decimal paid = s.PaidAmount, due = s.AmountDue;
            string third = paid > due
                ? "超收金额：" + MoneyHelper.DisplayPlain(paid - due) + " 元"
                : "未收金额：" + MoneyHelper.DisplayPlain(due - paid) + " 元";
            _lblInfo2.Text = "应收金额：" + MoneyHelper.DisplayPlain(due) + " 元    已收金额：" + MoneyHelper.DisplayPlain(paid) + " 元    " + third + "    收款笔数：" + s.PaymentCount + " 笔";
            _lblStatus.Text = "当前状态：" + st.StatusText;
            _lblStatus.ForeColor = st.NeedAlert ? Theme.Danger : (st.IsDueSoon ? Color.FromArgb(140, 90, 0) : (st.IsSettled ? Theme.Success : Theme.TextMain));

            _grid.Rows.Clear();
            foreach (var p in s.Payments.OrderByDescending(x => x.PayDate).ThenByDescending(x => x.Id))
            {
                int idx = _grid.Rows.Add(p.PayDate, p.Amount, p.Remark ?? "", p.CreatedAt ?? "");
                _grid.Rows[idx].Tag = p;
            }
            int selectIndex = -1;
            if (selectPaymentId != 0)
            {
                for (int i = 0; i < _grid.Rows.Count; i++)
                {
                    var p = _grid.Rows[i].Tag as Payment;
                    if (p != null && p.Id == selectPaymentId) { selectIndex = i; break; }
                }
            }
            if (selectIndex < 0 && _grid.Rows.Count > 0) selectIndex = 0;
            if (selectIndex >= 0)
            {
                _grid.ClearSelection();
                _grid.Rows[selectIndex].Selected = true;
                _grid.CurrentCell = _grid.Rows[selectIndex].Cells[0];
            }
            else
            {
                _grid.ClearSelection();
                _grid.CurrentCell = null;
            }
            UpdateButtons();
        }

        private void OnAddClick()
        {
            if (_segment == null) return;
            try
            {
                using (var dlg = new PaymentEditForm(_segment, null, SavePayment))
                {
                    dlg.ShowDialog(this);
                }
            }
            catch (Exception ex) { Logger.Error(ex, "打开新增收款窗口失败"); Msg.Error(this, "打开新增收款窗口失败：" + ex.Message); }
        }

        private void OnEditClick()
        {
            var p = GetSelectedPayment();
            if (p == null) { Msg.Info(this, "请先选择要编辑的收款记录。"); return; }
            if (_segment == null) return;
            try
            {
                using (var dlg = new PaymentEditForm(_segment, p, SavePayment))
                {
                    dlg.ShowDialog(this);
                }
            }
            catch (Exception ex) { Logger.Error(ex, "打开编辑收款窗口失败"); Msg.Error(this, "打开编辑收款窗口失败：" + ex.Message); }
        }

        /// <summary>由收款编辑窗口回调：先做超收确认，再真正写库。返回 true 表示保存成功、可关闭编辑窗口。</summary>
        private bool SavePayment(Payment p)
        {
            try
            {
                if (p.Id == 0)
                {
                    decimal over = AppServices.Payments.GetOverpayAmount(_segmentId, p.Amount, 0);
                    bool allow = false;
                    if (over > 0m)
                    {
                        if (!Msg.Confirm(this, string.Format(
                            "本次收款 {0} 元后，累计实收将超过应收金额 {1} 元，超出 {2} 元。\r\n\r\n超出部分属于预收 / 多付，将照实计入收款流水与年度收租总额（仅作提示，不会阻断）。\r\n\r\n是否确认保存这笔收款？",
                            MoneyHelper.DisplayPlain(p.Amount), MoneyHelper.DisplayPlain(_segment.AmountDue), MoneyHelper.DisplayPlain(over))))
                            return false;
                        allow = true;
                    }
                    long id = AppServices.Payments.Add(_segmentId, p.PayDate, p.Amount, p.Remark, allow);
                    Logger.Info("新增收款：租金段Id=" + _segmentId + "，收款Id=" + id + "，收款日期 " + p.PayDate.ToString("yyyy-MM-dd") + "，金额 " + p.Amount.ToString("0.00", CultureInfo.InvariantCulture) + " 元" + (allow ? "（已确认超收）" : ""));
                    Reload(id);
                    return true;
                }
                else
                {
                    decimal over = AppServices.Payments.GetOverpayAmount(_segmentId, p.Amount, p.Id);
                    bool allow = false;
                    if (over > 0m)
                    {
                        if (!Msg.Confirm(this, string.Format(
                            "修改后累计实收将超过应收金额 {0} 元，超出 {1} 元。\r\n\r\n超出部分属于预收 / 多付，将照实计入收款流水与年度收租总额。\r\n\r\n是否确认保存本次修改？",
                            MoneyHelper.DisplayPlain(_segment.AmountDue), MoneyHelper.DisplayPlain(over))))
                            return false;
                        allow = true;
                    }
                    AppServices.Payments.Update(p, allow);
                    Logger.Info("编辑收款：租金段Id=" + _segmentId + "，收款Id=" + p.Id + "，收款日期 " + p.PayDate.ToString("yyyy-MM-dd") + "，金额 " + p.Amount.ToString("0.00", CultureInfo.InvariantCulture) + " 元" + (allow ? "（已确认超收）" : ""));
                    Reload(p.Id);
                    return true;
                }
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); return false; }
            catch (Exception ex) { Logger.Error(ex, "保存收款失败"); Msg.Error(this, "保存收款失败：" + ex.Message); return false; }
        }

        private void OnDeleteClick()
        {
            var p = GetSelectedPayment();
            if (p == null) { Msg.Info(this, "请先选择要删除的收款记录。"); return; }
            if (!Msg.Confirm(this, string.Format(
                "确定删除 {0} 的这笔收款（金额 {1} 元{2}）吗？\r\n\r\n删除后该租金段的已收金额、欠款状态与年度收租总额都会重新计算，且不可恢复。",
                p.PayDate.ToString("yyyy-MM-dd"), MoneyHelper.DisplayPlain(p.Amount),
                string.IsNullOrEmpty(p.Remark) ? "" : "，备注：" + p.Remark)))
                return;
            try
            {
                AppServices.Payments.Delete(p.Id);
                Logger.Info("删除收款：租金段Id=" + _segmentId + "，收款Id=" + p.Id + "，收款日期 " + p.PayDate.ToString("yyyy-MM-dd") + "，金额 " + p.Amount.ToString("0.00", CultureInfo.InvariantCulture) + " 元");
                Reload(0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); Reload(0); }
            catch (Exception ex) { Logger.Error(ex, "删除收款失败"); Msg.Error(this, "删除收款失败：" + ex.Message); }
        }

        /// <summary>新增 / 编辑单笔收款的输入窗口。保存逻辑通过回调交给 PaymentManageForm（需要超收确认）。</summary>
        private class PaymentEditForm : Form
        {
            private readonly RentSegment _segment;
            private readonly Payment _original;
            private readonly Func<Payment, bool> _onSave;
            private DateTimePicker _dtpDate;
            private TextBox _txtAmount, _txtRemark;
            private Label _lblCalc;
            private Button _btnSave, _btnCancel;
            private readonly decimal _paidExcludingThis;

            public PaymentEditForm(RentSegment segment, Payment original, Func<Payment, bool> onSave)
            {
                _segment = segment;
                _original = original;
                _onSave = onSave;
                _paidExcludingThis = 0m;
                if (segment.Payments != null)
                {
                    foreach (var p in segment.Payments)
                    {
                        if (original != null && p.Id == original.Id) continue;
                        _paidExcludingThis += p.Amount;
                    }
                }
                Theme.ApplyDialogForm(this, original == null ? "新增收款" : "编辑收款", 580, 470);
                BuildUi();
                if (original != null)
                {
                    _dtpDate.Value = original.PayDate;
                    _txtAmount.Text = original.Amount.ToString("0.00", CultureInfo.InvariantCulture);
                    _txtRemark.Text = original.Remark ?? "";
                }
                else
                {
                    _dtpDate.Value = DateTime.Today;
                    _txtAmount.Text = "";
                    _txtRemark.Text = "";
                }
                UpdateCalc();
            }

            private void BuildUi()
            {
                var root = new TableLayoutPanel();
                root.Dock = DockStyle.Fill;
                root.BackColor = Theme.WindowBack;
                root.Padding = new Padding(14, 12, 14, 10);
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
                card.RowCount = 4;
                card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
                card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

                var info = new Label();
                info.AutoSize = false;
                info.Dock = DockStyle.Fill;
                info.Height = 40;
                info.TextAlign = ContentAlignment.MiddleLeft;
                info.ForeColor = Theme.PrimaryDark;
                info.Font = Theme.BoldFont;
                info.AutoEllipsis = true;
                info.Text = "所属租金段：" + _segment.PeriodStart.ToString("yyyy-MM-dd") + " ~ " + _segment.PeriodEnd.ToString("yyyy-MM-dd")
                            + "    交租日期：" + _segment.DueDate.ToString("yyyy-MM-dd") + "    应收：" + MoneyHelper.DisplayPlain(_segment.AmountDue) + " 元";
                info.Margin = new Padding(0, 0, 0, 4);
                card.Controls.Add(info, 0, 0);
                card.SetColumnSpan(info, 2);

                _dtpDate = Theme.MakeDatePicker();
                _txtAmount = Theme.MakeTextBox(220);
                _txtAmount.MaxLength = 18;
                _txtAmount.TextAlign = HorizontalAlignment.Right;
                _txtRemark = Theme.MakeTextBox(360);
                _txtRemark.MaxLength = 200;

                AddRow(card, 1, "收款日期 *", _dtpDate, null);
                AddRow(card, 2, "收款金额（元）*", _txtAmount, "必须大于 0；例如 6000 或 6000.50");
                AddRow(card, 3, "备注", _txtRemark, "如：银行转账、现金、微信、支付宝等");

                var calcPanel = new Panel();
                calcPanel.Dock = DockStyle.Fill;
                calcPanel.BackColor = Theme.PrimaryLight;
                calcPanel.Padding = new Padding(12, 8, 12, 8);
                calcPanel.Margin = new Padding(0, 0, 0, 6);
                _lblCalc = new Label();
                _lblCalc.Dock = DockStyle.Fill;
                _lblCalc.TextAlign = ContentAlignment.MiddleLeft;
                _lblCalc.Font = Theme.BaseFont;
                calcPanel.Controls.Add(_lblCalc);
                TextBox amountBox = _txtAmount;
                amountBox.TextChanged += delegate { UpdateCalc(); };

                root.Controls.Add(card, 0, 0);
                root.Controls.Add(calcPanel, 0, 1);

                var bar = new FlowLayoutPanel();
                bar.Dock = DockStyle.Fill;
                bar.FlowDirection = FlowDirection.RightToLeft;
                bar.WrapContents = false;
                bar.BackColor = Theme.WindowBack;
                bar.Margin = new Padding(0);
                _btnCancel = Theme.MakeButton("取消", false, 92);
                _btnCancel.Margin = new Padding(8, 6, 0, 0);
                _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
                _btnSave = Theme.MakeButton("保存收款", true, 110);
                _btnSave.Margin = new Padding(8, 6, 0, 0);
                _btnSave.Click += OnSaveClick;
                bar.Controls.Add(_btnCancel);
                bar.Controls.Add(_btnSave);
                AcceptButton = _btnSave;
                CancelButton = _btnCancel;
                root.Controls.Add(bar, 0, 2);

                Controls.Add(root);
            }

            private static void AddRow(TableLayoutPanel card, int row, string caption, Control editor, string hint)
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

            private void UpdateCalc()
            {
                if (_lblCalc == null) return;
                decimal amount = 0m;
                string text = (_txtAmount.Text ?? "").Trim();
                bool ok = text.Length > 0 &&
                          (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) ||
                           decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount));
                if (!ok || amount <= 0m)
                {
                    _lblCalc.ForeColor = Theme.TextMuted;
                    _lblCalc.Text = "请输入本次收款金额（大于 0）。其他收款合计 " + MoneyHelper.DisplayPlain(_paidExcludingThis) + " 元；应收 " + MoneyHelper.DisplayPlain(_segment.AmountDue) + " 元。";
                    return;
                }
                amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
                decimal total = _paidExcludingThis + amount;
                decimal over = total - _segment.AmountDue;
                string baseText = "其他收款合计 " + MoneyHelper.DisplayPlain(_paidExcludingThis) + " 元，加上本次 " + MoneyHelper.DisplayPlain(amount) + " 元后累计实收 " + MoneyHelper.DisplayPlain(total) + " 元；应收 " + MoneyHelper.DisplayPlain(_segment.AmountDue) + " 元";
                if (over > 0m)
                {
                    _lblCalc.ForeColor = Color.FromArgb(140, 72, 0);
                    _lblCalc.Text = baseText + "，超出 " + MoneyHelper.DisplayPlain(over) + " 元 → 保存时会弹出确认框（确认后仍可保存）。";
                }
                else if (total >= _segment.AmountDue)
                {
                    _lblCalc.ForeColor = Theme.Success;
                    _lblCalc.Text = baseText + "，刚好结清（已收讫）。";
                }
                else
                {
                    _lblCalc.ForeColor = Theme.PrimaryDark;
                    _lblCalc.Text = baseText + "，尚欠 " + MoneyHelper.DisplayPlain(_segment.AmountDue - total) + " 元（部分付款，仍会持续提醒）。";
                }
            }

            private void OnSaveClick(object sender, EventArgs e)
            {
                string text = (_txtAmount.Text ?? "").Trim();
                decimal amount;
                if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) &&
                    !decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
                {
                    Msg.Warn(this, "收款金额请输入有效数字（元），例如 6000 或 6000.50。");
                    _txtAmount.Focus();
                    _txtAmount.SelectAll();
                    return;
                }
                if (amount <= 0m)
                {
                    Msg.Warn(this, "收款金额必须大于 0。");
                    _txtAmount.Focus();
                    _txtAmount.SelectAll();
                    return;
                }
                if (amount > 1000000000000m)
                {
                    Msg.Warn(this, "收款金额过大，请检查输入。");
                    _txtAmount.Focus();
                    _txtAmount.SelectAll();
                    return;
                }
                decimal roundedAmount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
                if (roundedAmount <= 0m)
                {
                    // 0.004 这类小于半分的金额舍入后为 0.00，不能当成一笔有效收款保存
                    Msg.Warn(this, "收款金额精确到分后必须大于 0（至少 0.01 元）。");
                    _txtAmount.Focus();
                    _txtAmount.SelectAll();
                    return;
                }
                string remark = (_txtRemark.Text ?? "").Trim();
                if (remark.Length > 200)
                {
                    Msg.Warn(this, "备注不能超过 200 个字符。");
                    _txtRemark.Focus();
                    return;
                }
                var p = new Payment
                {
                    Id = _original == null ? 0 : _original.Id,
                    SegmentId = _segment.Id,
                    PayDate = _dtpDate.Value.Date,
                    Amount = roundedAmount,
                    Remark = remark
                };
                if (_onSave != null && _onSave(p))
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
        }
    }
}
