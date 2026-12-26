using System;
using System.Drawing;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.UI
{
    /// <summary>新增 / 编辑企业资料。企业名称必填；保存失败时保留窗口不关闭。</summary>
    public class EnterpriseEditForm : Form
    {
        private readonly long _id;
        private Enterprise _entity;
        private bool _notFound;

        private TextBox _txtName, _txtContact, _txtPhone, _txtLegal, _txtLegalPhone, _txtRemark;
        private Button _btnSave, _btnCancel;

        public long SavedId { get; private set; }
        public string SavedName { get; private set; }

        public EnterpriseEditForm(long id)
        {
            _id = id;
            Theme.ApplyDialogForm(this, id == 0 ? "新增企业" : "编辑企业", 500, 440);
            BuildUi();
            Shown += delegate
            {
                if (_notFound) { Msg.Warn(this, "该企业已不存在，可能已被删除。"); Close(); }
            };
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

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Color.White;
            root.Padding = new Padding(20, 16, 20, 14);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

            var fields = new TableLayoutPanel();
            fields.Dock = DockStyle.Fill;
            fields.BackColor = Color.White;
            fields.ColumnCount = 2;
            fields.RowCount = 7;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            // 第 6 行是「备注」多行输入框（高 110），第 7 行才是底部提示文字；此前把 110 错配给了提示行、备注只剩 36。
            float[] heights = new float[] { 36F, 36F, 36F, 36F, 36F, 110F, 36F };
            for (int i = 0; i < heights.Length; i++) fields.RowStyles.Add(new RowStyle(SizeType.Absolute, heights[i]));

            _txtName = Theme.MakeTextBox(300);
            _txtContact = Theme.MakeTextBox(300);
            _txtPhone = Theme.MakeTextBox(300);
            _txtLegal = Theme.MakeTextBox(300);
            _txtLegalPhone = Theme.MakeTextBox(300);
            _txtRemark = Theme.MakeTextBox(300, true);
            _txtName.MaxLength = 100;
            _txtContact.MaxLength = 50;
            _txtPhone.MaxLength = 50;
            _txtLegal.MaxLength = 50;
            _txtLegalPhone.MaxLength = 50;
            _txtRemark.MaxLength = 1000;

            AddField(fields, 0, "企业名称 *", _txtName);
            AddField(fields, 1, "联系人", _txtContact);
            AddField(fields, 2, "联系电话", _txtPhone);
            AddField(fields, 3, "法人", _txtLegal);
            AddField(fields, 4, "法人代表电话", _txtLegalPhone);
            AddField(fields, 5, "备注", _txtRemark);
            foreach (Control c in new Control[] { _txtName, _txtContact, _txtPhone, _txtLegal, _txtLegalPhone, _txtRemark })
            {
                c.Dock = DockStyle.Fill;
                c.Margin = new Padding(0, 4, 0, 4);
            }
            _txtRemark.Multiline = true;
            _txtRemark.ScrollBars = ScrollBars.Vertical;

            var hint = new Label();
            hint.Text = "带 * 为必填项；特别需求在选中该企业后于主界面右侧直接填写与保存。";
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.TextAlign = ContentAlignment.BottomLeft;
            hint.ForeColor = Theme.TextMuted;
            hint.Font = Theme.SmallFont;
            fields.Controls.Add(hint, 1, 6);
            hint.Margin = new Padding(0, 0, 0, 2);

            var bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.FlowDirection = FlowDirection.RightToLeft;
            bar.WrapContents = false;
            bar.BackColor = Color.White;
            bar.Margin = new Padding(0);
            _btnSave = Theme.MakeButton("保存", true, 88);
            _btnSave.Margin = new Padding(8, 4, 0, 0);
            _btnCancel = Theme.MakeButton("取消", false, 88);
            _btnCancel.Margin = new Padding(8, 4, 0, 0);
            _btnSave.Click += OnSaveClick;
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            bar.Controls.Add(_btnSave);
            bar.Controls.Add(_btnCancel);
            AcceptButton = _btnSave;
            CancelButton = _btnCancel;

            root.Controls.Add(fields, 0, 0);
            root.Controls.Add(bar, 0, 1);
            Controls.Add(root);

            Load += delegate { LoadEntity(); };
        }

        private static void AddField(TableLayoutPanel fields, int row, string caption, Control editor)
        {
            var l = Caption(caption);
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 6, 12, 0);
            fields.Controls.Add(l, 0, row);
            fields.Controls.Add(editor, 1, row);
        }

        private void LoadEntity()
        {
            if (_id == 0)
            {
                _entity = new Enterprise();
                Text = "新增企业";
                return;
            }
            _entity = AppServices.Enterprises.GetById(_id);
            if (_entity == null) { _notFound = true; return; }
            Text = "编辑企业";
            _txtName.Text = _entity.Name ?? "";
            _txtContact.Text = _entity.ContactName ?? "";
            _txtPhone.Text = _entity.ContactPhone ?? "";
            _txtLegal.Text = _entity.LegalPerson ?? "";
            _txtLegalPhone.Text = _entity.LegalPhone ?? "";
            _txtRemark.Text = _entity.Remark ?? "";
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (_notFound) { Close(); return; }
            if (_entity == null) _entity = new Enterprise();
            if (_id == 0 && _entity.Id != 0) { Msg.Warn(this, "保存状态异常，请关闭后重试。"); return; }

            var edited = new Enterprise
            {
                Id = _id,
                Name = _txtName.Text,
                ContactName = _txtContact.Text,
                ContactPhone = _txtPhone.Text,
                LegalPerson = _txtLegal.Text,
                LegalPhone = _txtLegalPhone.Text,
                Remark = _txtRemark.Text,
                SpecialNeeds = _entity.SpecialNeeds // 特别需求不在此处修改，原样保留
            };
            try
            {
                long newId = AppServices.Enterprises.Save(edited);
                SavedId = newId;
                SavedName = edited.Name;
                Logger.Info((_id == 0 ? "新增" : "编辑") + "企业：" + edited.Name + "（Id=" + newId + "）");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (BusinessException ex)
            {
                Msg.Warn(this, ex.Message);
                _txtName.Focus();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存企业失败");
                Msg.Error(this, "保存企业失败：" + ex.Message);
            }
        }
    }
}
