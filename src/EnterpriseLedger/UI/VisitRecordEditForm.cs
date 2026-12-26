using System;
using System.Drawing;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.UI
{
    /// <summary>新增 / 编辑走访记录：走访日期（可不填）+ 纯文本内容。</summary>
    public class VisitRecordEditForm : Form
    {
        private readonly long _enterpriseId;
        private readonly long _visitId;
        private Enterprise _enterprise;
        private bool _notFound;

        private Label _lblTitle, _lblCount;
        private DateTimePicker _dtpDate;
        private TextBox _txtContent;
        private Button _btnSave, _btnCancel;

        public long SavedId { get; private set; }

        public VisitRecordEditForm(long enterpriseId, long visitId)
        {
            _enterpriseId = enterpriseId;
            _visitId = visitId;
            Theme.ApplyDialogForm(this, visitId == 0 ? "新增走访记录" : "编辑走访记录", 660, 520);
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
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));

            var card = new Panel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.BackColor = Color.White;
            card.Padding = new Padding(12, 8, 12, 8);
            card.Margin = new Padding(0, 0, 0, 8);
            _lblTitle = new Label();
            _lblTitle.AutoSize = false;
            _lblTitle.Dock = DockStyle.Top;
            _lblTitle.Height = 40;
            _lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblTitle.Font = Theme.BoldFont;
            _lblTitle.ForeColor = Theme.PrimaryDark;
            _lblTitle.AutoEllipsis = true;
            card.Controls.Add(_lblTitle);
            root.Controls.Add(card, 0, 0);

            var datePanel = new TableLayoutPanel();
            datePanel.Dock = DockStyle.Fill;
            datePanel.ColumnCount = 3;
            datePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            datePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
            datePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            datePanel.Margin = new Padding(0, 0, 0, 8);
            datePanel.BackColor = Color.White;
            datePanel.Padding = new Padding(10, 4, 10, 4);
            var lDate = new Label();
            lDate.Text = "走访日期";
            lDate.AutoSize = true;
            lDate.Anchor = AnchorStyles.Left;
            lDate.ForeColor = Theme.TextMain;
            lDate.Margin = new Padding(0, 0, 10, 0);
            _dtpDate = Theme.MakeDatePicker();
            _dtpDate.ShowCheckBox = true;
            _dtpDate.Checked = true;
            _dtpDate.Dock = DockStyle.Fill;
            _dtpDate.Margin = new Padding(0, 2, 10, 2);
            var lDateHint = new Label();
            lDateHint.Text = "取消勾选表示不填写日期（可稍后补填）";
            lDateHint.AutoSize = false;
            lDateHint.Dock = DockStyle.Fill;
            lDateHint.TextAlign = ContentAlignment.MiddleLeft;
            lDateHint.ForeColor = Theme.TextMuted;
            lDateHint.Font = Theme.SmallFont;
            lDateHint.AutoEllipsis = true;
            lDateHint.Margin = new Padding(0);
            datePanel.Controls.Add(lDate, 0, 0);
            datePanel.Controls.Add(_dtpDate, 1, 0);
            datePanel.Controls.Add(lDateHint, 2, 0);
            root.Controls.Add(datePanel, 0, 1);

            var gb = Theme.MakeGroup("走访内容（必填，纯文本，最多 4000 个字符）");
            gb.Dock = DockStyle.Fill;
            gb.Margin = new Padding(0, 0, 0, 8);
            var contentLayout = new TableLayoutPanel();
            contentLayout.Dock = DockStyle.Fill;
            contentLayout.ColumnCount = 1;
            contentLayout.RowCount = 2;
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            _txtContent = Theme.MakeTextBox(500, true);
            _txtContent.MaxLength = 4000;
            _txtContent.ScrollBars = ScrollBars.Vertical;
            _txtContent.Dock = DockStyle.Fill;
            _txtContent.Margin = new Padding(0, 4, 0, 2);
            _txtContent.AcceptsReturn = true;
            contentLayout.Controls.Add(_txtContent, 0, 0);
            _lblCount = new Label();
            _lblCount.Dock = DockStyle.Fill;
            _lblCount.TextAlign = ContentAlignment.MiddleRight;
            _lblCount.ForeColor = Theme.TextMuted;
            _lblCount.Font = Theme.SmallFont;
            _lblCount.Text = "已输入 0 / 4000 字符";
            contentLayout.Controls.Add(_lblCount, 0, 1);
            gb.Controls.Add(contentLayout);
            root.Controls.Add(gb, 0, 2);
            _txtContent.TextChanged += delegate
            {
                _lblCount.Text = "已输入 " + _txtContent.TextLength + " / 4000 字符";
                _lblCount.ForeColor = _txtContent.TextLength >= 4000 ? Theme.Danger : Theme.TextMuted;
            };

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Theme.WindowBack;
            bar.Margin = new Padding(0);
            _btnCancel = Theme.MakeButton("取消", false, 92);
            _btnCancel.Margin = new Padding(8, 6, 0, 0);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _btnSave = Theme.MakeButton("保存走访记录", true, 124);
            _btnSave.Margin = new Padding(8, 6, 0, 0);
            _btnSave.Click += OnSaveClick;
            bar.Controls.Add(_btnCancel);
            bar.Controls.Add(_btnSave);
            CancelButton = _btnCancel;
            root.Controls.Add(bar, 0, 3);

            Controls.Add(root);
            Load += delegate { LoadData(); };
        }

        private void LoadData()
        {
            _enterprise = AppServices.Enterprises.GetById(_enterpriseId);
            if (_enterprise == null) { _notFound = true; return; }
            _lblTitle.Text = "所属企业：" + _enterprise.Name + "    （走访记录为纯文本，可自由填写、修改与删除）";
            if (_visitId != 0)
            {
                var v = AppServices.Visits.GetById(_visitId);
                if (v == null || v.EnterpriseId != _enterpriseId) { _notFound = true; return; }
                Text = "编辑走访记录";
                if (v.VisitDate.HasValue) { _dtpDate.Value = v.VisitDate.Value; _dtpDate.Checked = true; }
                else { _dtpDate.Value = DateTime.Today; _dtpDate.Checked = false; }
                _txtContent.Text = v.Content ?? "";
            }
            else
            {
                Text = "新增走访记录";
                _dtpDate.Value = DateTime.Today;
                _dtpDate.Checked = true;
                _txtContent.Text = "";
            }
            _lblCount.Text = "已输入 " + _txtContent.TextLength + " / 4000 字符";
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_notFound) { Close(); return; }
            if (_enterprise == null) { Msg.Warn(this, "所属企业已不存在，请关闭后刷新重试。"); return; }
            string content = (_txtContent.Text ?? "").Trim();
            if (content.Length == 0)
            {
                Msg.Warn(this, "请填写走访内容（纯文本，不能为空）。");
                _txtContent.Focus();
                return;
            }
            if (content.Length > 4000)
            {
                Msg.Warn(this, "走访内容不能超过 4000 个字符。");
                _txtContent.Focus();
                return;
            }
            var v = new VisitRecord
            {
                Id = _visitId,
                EnterpriseId = _enterpriseId,
                VisitDate = _dtpDate.Checked ? (DateTime?)_dtpDate.Value.Date : null,
                Content = content
            };
            try
            {
                long id = AppServices.Visits.Save(v);
                SavedId = id;
                Logger.Info((_visitId == 0 ? "新增" : "编辑") + "走访记录：企业=" + _enterprise.Name + "，记录Id=" + id + "，日期=" + (v.VisitDate.HasValue ? v.VisitDate.Value.ToString("yyyy-MM-dd") : "（未填）"));
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存走访记录失败");
                Msg.Error(this, "保存走访记录失败：" + ex.Message);
            }
        }
    }
}
