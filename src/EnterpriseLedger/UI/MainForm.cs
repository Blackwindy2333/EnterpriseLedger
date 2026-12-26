using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.UI
{
    /// <summary>
    /// 主窗体：左侧企业列表（搜索 / 状态筛选），右侧企业资料、合同、租金段（含收款记录入口）、走访记录与特别需求。
    /// 所有派生状态来自 LedgerQueryService 的一次性快照，任何数据变更后 ReloadAll 重新计算。
    /// </summary>
    public class MainForm : Form
    {
        // ---- 菜单 ----
        private MenuStrip _menu;
        private ToolStripMenuItem _miExportThisYear;
        private ToolStripMenuItem _miBackupNow;

        // ---- 工具栏 / 状态栏 ----
        private Button _btnNewEnterprise, _btnEditEnterprise, _btnDelEnterprise, _btnReminder, _btnRefresh;
        private TextBox _txtSearch;
        private ComboBox _cboFilter;
        private StatusStrip _status;
        private ToolStripStatusLabel _slEnt, _slOverdue, _slPending, _slExpiring, _slYear;

        // ---- 左侧 ----
        private BufferedDataGridView _gridEnterprise;
        private Label _lblEntCount;

        // ---- 右侧 ----
        private Label _lblEntName, _lblContact, _lblContactPhone, _lblLegal, _lblLegalPhone, _lblRemark;
        private BufferedDataGridView _gridContracts, _gridSegments, _gridVisits;
        private TextBox _txtNeeds;
        private Label _lblNeedsHint;
        private Button _btnAddContract, _btnEditContract, _btnDelContract;
        private Button _btnAddSegment, _btnEditSegment, _btnDelSegment, _btnManagePayments;
        private Button _btnAddVisit, _btnEditVisit, _btnDelVisit;
        private Button _btnSaveNeeds, _btnClearNeeds;
        private SplitContainer _split;

        // ---- 状态 ----
        private LedgerSnapshot _snapshot;
        private bool _loading;
        private bool _needsDirty;
        private bool _settingNeeds;
        private long _boundEnterpriseId;
        private string _boundNeedsText = "";
        private long? _pendingJumpEnterpriseId;
        private bool _reminderShownOnce;
        private bool _enterpriseChangeScheduled;
        // 最近一次成功刷新时生效的搜索/筛选条件（保存失败时用于把控件恢复成与列表一致的状态）
        private string _appliedKeyword = "";
        private int _appliedFilterIndex;

        public MainForm()
        {
            Theme.ApplyForm(this);
            Text = "企业台账管理系统";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1280, 800);
            MinimumSize = new Size(1024, 680);
            KeyPreview = true;

            BuildUi();

            Load += MainForm_Load;
            Shown += MainForm_Shown;
            FormClosing += MainForm_FormClosing;
            KeyDown += MainForm_KeyDown;
        }

        // ==================================================================
        // 界面搭建
        // ==================================================================

        private static ToolStripMenuItem MenuItem(string text, EventHandler onClick, Keys shortcut = Keys.None)
        {
            var mi = new ToolStripMenuItem(text);
            mi.ShortcutKeys = shortcut;
            if (onClick != null) mi.Click += onClick;
            return mi;
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.BackColor = Theme.WindowBack;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // ---------- 菜单 ----------
            _menu = new MenuStrip();
            _menu.BackColor = Color.White;
            _menu.Padding = new Padding(6, 2, 0, 2);

            var miFile = new ToolStripMenuItem("文件(&F)");
            miFile.DropDownItems.Add(MenuItem("提醒中心(&R)...", OnReminderClick));
        miFile.DropDownItems.Add(MenuItem("刷新全部数据(&U)", OnRefreshClick));
            miFile.DropDownItems.Add(new ToolStripSeparator());
            miFile.DropDownItems.Add(MenuItem("退出(&X)", delegate { Close(); }));

            var miEnt = new ToolStripMenuItem("企业(&E)");
            miEnt.DropDownItems.Add(MenuItem("新增企业(&N)...", OnNewEnterpriseClick, Keys.Control | Keys.N));
            miEnt.DropDownItems.Add(MenuItem("编辑企业(&E)...", OnEditEnterpriseClick, Keys.Control | Keys.E));
            miEnt.DropDownItems.Add(MenuItem("删除企业(&D)", OnDeleteEnterpriseClick));

            var miRoom = new ToolStripMenuItem("楼层房号(&B)");
            miRoom.DropDownItems.Add(MenuItem("楼层管理(&F)...", delegate { OnManageFloors(); }));
            miRoom.DropDownItems.Add(MenuItem("房号管理(&R)...", delegate { OnManageRooms(); }));

            var miSummary = new ToolStripMenuItem("汇总(&S)");
            miSummary.DropDownItems.Add(MenuItem("费用汇总 / 年度收租(&S)...", delegate { OnSummaryClick(); }));

            var miExport = new ToolStripMenuItem("导出(&X)");
        _miExportThisYear = MenuItem("导出今年 Excel 台账(&E)...", delegate { OnExportClick(DateTime.Today.Year); });
        // 菜单文字在每次展开时按“当前年份”刷新，避免程序跨年长驻时文字与实际导出年份不一致
        miExport.DropDownOpening += delegate { _miExportThisYear.Text = "导出 " + DateTime.Today.Year + " 年 Excel 台账(&E)..."; };
            miExport.DropDownItems.Add(_miExportThisYear);

            var miBackup = new ToolStripMenuItem("备份(&K)");
            _miBackupNow = MenuItem("立即备份(&N)", OnManualBackupClick);
            miBackup.DropDownItems.Add(_miBackupNow);
            miBackup.DropDownItems.Add(MenuItem("备份管理（恢复 / 删除）(&M)...", delegate { OnBackupManageClick(); }));

            var miSettings = new ToolStripMenuItem("设置(&T)");
            miSettings.DropDownItems.Add(MenuItem("系统设置(&S)...", delegate { OnSettingsClick(); }));

            _menu.Items.AddRange(new ToolStripItem[] { miFile, miEnt, miRoom, miSummary, miExport, miBackup, miSettings });
            root.Controls.Add(_menu, 0, 0);

            // ---------- 工具栏 ----------
            var bar = new Panel();
            bar.Dock = DockStyle.Fill;
            bar.BackColor = Color.White;
            bar.Padding = new Padding(8, 6, 8, 6);
            bar.Margin = new Padding(0);

            var flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.WrapContents = false;
            flow.BackColor = Color.Transparent;
            flow.Margin = new Padding(0);

            _btnNewEnterprise = Theme.MakeButton("＋ 新增企业", true, 100);
            _btnEditEnterprise = Theme.MakeButton("编辑", false, 70);
            _btnDelEnterprise = Theme.MakeButton("删除", false, 70);
            _btnNewEnterprise.Click += OnNewEnterpriseClick;
            _btnEditEnterprise.Click += OnEditEnterpriseClick;
            _btnDelEnterprise.Click += OnDeleteEnterpriseClick;

            var lblSearch = new Label();
            lblSearch.Text = "搜索";
            lblSearch.AutoSize = true;
            lblSearch.ForeColor = Theme.TextMuted;
            lblSearch.Margin = new Padding(18, 8, 4, 0);

            _txtSearch = Theme.MakeTextBox(200);
            _txtSearch.Margin = new Padding(0, 2, 8, 0);
            _txtSearch.TextChanged += delegate { if (!_loading) OnSearchOrFilterChanged(); };

            var lblFilter = new Label();
            lblFilter.Text = "状态筛选";
            lblFilter.AutoSize = true;
            lblFilter.ForeColor = Theme.TextMuted;
            lblFilter.Margin = new Padding(6, 8, 4, 0);

            _cboFilter = new ComboBox();
            _cboFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboFilter.Width = 130;
            _cboFilter.Font = Theme.BaseFont;
            _cboFilter.Margin = new Padding(0, 2, 8, 0);
            _cboFilter.Items.AddRange(new object[] { "全部", "有逾期", "有待交", "合同将到期", "正常" });
            _cboFilter.SelectedIndex = 0;
            _cboFilter.SelectedIndexChanged += delegate { if (!_loading) OnSearchOrFilterChanged(); };

            _btnReminder = Theme.MakeButton("提醒", false, 90);
            _btnReminder.Margin = new Padding(10, 0, 8, 0);
            _btnReminder.Click += OnReminderClick;
            _btnRefresh = Theme.MakeButton("刷新", false, 70);
            _btnRefresh.Click += OnRefreshClick;

            flow.Controls.AddRange(new Control[]
            {
                _btnNewEnterprise, _btnEditEnterprise, _btnDelEnterprise, lblSearch, _txtSearch, lblFilter, _cboFilter, _btnReminder, _btnRefresh
            });
            bar.Controls.Add(flow);
            root.Controls.Add(bar, 0, 1);

            // ---------- 主体 ----------
            _split = new SplitContainer();
            // 说明：SplitContainer 默认宽度仅 150 像素，必须先给定初始尺寸再设置
            // Panel1MinSize / Panel2MinSize，否则构造函数内会抛出
            // “SplitterDistance 必须在 Panel1MinSize 和 Width - Panel2MinSize 之间”。
            _split.Size = new Size(1200, 640);
            _split.Dock = DockStyle.Fill;
            _split.BackColor = Theme.WindowBack;
            _split.SplitterWidth = 6;
            _split.Panel1MinSize = 300;
            _split.Panel2MinSize = 500;
            _split.SplitterDistance = 390;
            _split.Margin = new Padding(0);

            BuildLeftPanel();
            BuildRightPanel();
            root.Controls.Add(_split, 0, 2);

            // ---------- 状态栏 ----------
            _status = new StatusStrip();
            _status.BackColor = Color.FromArgb(233, 239, 247);
            _status.ForeColor = Theme.TextMain;
            _status.SizingGrip = false;
            _status.Font = Theme.BaseFont;
            _slEnt = NewStatusLabel();
            _slOverdue = NewStatusLabel();
            _slPending = NewStatusLabel();
            _slExpiring = NewStatusLabel();
            _slYear = NewStatusLabel();
            _status.Items.AddRange(new ToolStripItem[] { _slEnt, _slOverdue, _slPending, _slExpiring, _slYear });
            _status.Dock = DockStyle.Fill;
            root.Controls.Add(_status, 0, 3);

            Controls.Add(root);
            MainMenuStrip = _menu;
        }

        private static ToolStripStatusLabel NewStatusLabel()
        {
            var l = new ToolStripStatusLabel();
            l.AutoSize = true;
            l.Margin = new Padding(4, 3, 18, 3);
            l.ForeColor = Theme.TextMain;
            return l;
        }

        private static Label InfoCaption(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = Theme.TextMuted;
            l.BackColor = Color.Transparent;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 0, 2, 0);
            return l;
        }

        private static Label InfoValue(Label target)
        {
            target.AutoSize = false;
            target.Dock = DockStyle.Fill;
            target.TextAlign = ContentAlignment.MiddleLeft;
            target.AutoEllipsis = true;
            target.ForeColor = Theme.TextMain;
            target.BackColor = Color.Transparent;
            target.Margin = new Padding(0, 0, 8, 0);
            target.Text = "—";
            return target;
        }

        private static Panel MakeTopBar(string hint, params Button[] buttons)
        {
            var p = new Panel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Color.White;
            p.Margin = new Padding(0);

            var lbl = new Label();
            lbl.Dock = DockStyle.Fill;
            lbl.AutoEllipsis = true;
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            lbl.ForeColor = Theme.TextMuted;
            lbl.Font = Theme.SmallFont;
            lbl.BackColor = Color.Transparent;
            lbl.Text = hint;
            lbl.Margin = new Padding(0);
            p.Controls.Add(lbl);

            var flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Right;
            flow.AutoSize = true;
            flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flow.WrapContents = false;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.BackColor = Color.Transparent;
            flow.Margin = new Padding(0);
            foreach (var b in buttons)
            {
                b.Height = 28;
                b.Margin = new Padding(6, 1, 0, 0);
                flow.Controls.Add(b);
            }
            p.Controls.Add(flow);
            return p;
        }

        private void BuildLeftPanel()
        {
            var left = new Panel();
            left.Dock = DockStyle.Fill;
            left.BackColor = Theme.WindowBack;
            left.Padding = new Padding(8, 8, 2, 8);

            var tbl = new TableLayoutPanel();
            tbl.Dock = DockStyle.Fill;
            tbl.ColumnCount = 1;
            tbl.RowCount = 2;
            tbl.BackColor = Color.White;
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var head = new Panel();
            head.Dock = DockStyle.Fill;
            head.BackColor = Theme.HeaderBack;
            head.Margin = new Padding(0);
            var lblTitle = new Label();
            lblTitle.Text = "企业列表";
            lblTitle.Font = Theme.BoldFont;
            lblTitle.ForeColor = Theme.HeaderFore;
            lblTitle.Dock = DockStyle.Fill;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.Padding = new Padding(8, 0, 0, 0);
            lblTitle.BackColor = Color.Transparent;
            _lblEntCount = new Label();
            _lblEntCount.Text = "共 0 家";
            _lblEntCount.Font = Theme.SmallFont;
            _lblEntCount.ForeColor = Theme.TextMuted;
            _lblEntCount.Dock = DockStyle.Right;
            _lblEntCount.TextAlign = ContentAlignment.MiddleRight;
            _lblEntCount.AutoSize = false;
            _lblEntCount.Width = 90;
            _lblEntCount.Padding = new Padding(0, 0, 8, 0);
            _lblEntCount.BackColor = Color.Transparent;
            head.Controls.Add(lblTitle);
            head.Controls.Add(_lblEntCount);

            _gridEnterprise = new BufferedDataGridView();
            Theme.StyleGrid(_gridEnterprise);
            _gridEnterprise.Dock = DockStyle.Fill;
            _gridEnterprise.Margin = new Padding(0);
            Theme.AddTextColumn(_gridEnterprise, "colEntName", "企业名称", 40F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 80;
            Theme.AddTextColumn(_gridEnterprise, "colEntRooms", "房号", 20F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 40;
            Theme.AddTextColumn(_gridEnterprise, "colEntStatus", "状态摘要", 40F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 70;
            // 注意：DataGridView 的 SelectionChanged 在 CurrentRow 更新之前触发（此时读到的是上一行），
            // 不能用它判断“当前选中的企业”；CurrentCellChanged 触发时 CurrentRow 已是新行。
            _gridEnterprise.CurrentCellChanged += OnEnterpriseSelectionChanged;
            _gridEnterprise.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OnEditEnterpriseClick(s, EventArgs.Empty); };

            tbl.Controls.Add(head, 0, 0);
            tbl.Controls.Add(_gridEnterprise, 0, 1);
            left.Controls.Add(tbl);
            _split.Panel1.Controls.Add(left);
        }

        private void BuildRightPanel()
        {
            var right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Theme.WindowBack;
            right.Padding = new Padding(4, 8, 8, 8);
            right.ColumnCount = 1;
            right.RowCount = 4;
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 188F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 180F));

            // ----- 企业基本信息 -----
            var gbInfo = Theme.MakeGroup("企业基本信息");
            gbInfo.Dock = DockStyle.Fill;
            gbInfo.Margin = new Padding(0, 0, 0, 6);

            var info = new TableLayoutPanel();
            info.Dock = DockStyle.Fill;
            info.BackColor = Color.White;
            info.ColumnCount = 8;
            info.RowCount = 3;
            info.Padding = new Padding(4, 2, 4, 0);
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16F));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18F));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            info.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            _lblEntName = new Label();
            InfoValue(_lblEntName);
            _lblEntName.Font = Theme.TitleFont;
            _lblEntName.ForeColor = Theme.PrimaryDark;
            _lblContact = InfoValue(new Label());
            _lblContactPhone = InfoValue(new Label());
            _lblLegal = InfoValue(new Label());
            _lblLegalPhone = InfoValue(new Label());
            _lblRemark = InfoValue(new Label());
            _lblRemark.TextAlign = ContentAlignment.TopLeft;
            _lblRemark.Padding = new Padding(0, 4, 0, 0);

            info.Controls.Add(InfoCaption("企业名称"), 0, 0);
            info.Controls.Add(_lblEntName, 1, 0);
            info.SetColumnSpan(_lblEntName, 7);
            info.Controls.Add(InfoCaption("联系人"), 0, 1);
            info.Controls.Add(_lblContact, 1, 1);
            info.Controls.Add(InfoCaption("联系电话"), 2, 1);
            info.Controls.Add(_lblContactPhone, 3, 1);
            info.Controls.Add(InfoCaption("法人"), 4, 1);
            info.Controls.Add(_lblLegal, 5, 1);
            info.Controls.Add(InfoCaption("法人电话"), 6, 1);
            info.Controls.Add(_lblLegalPhone, 7, 1);
            info.Controls.Add(InfoCaption("备注"), 0, 2);
            info.Controls.Add(_lblRemark, 1, 2);
            info.SetColumnSpan(_lblRemark, 7);
            gbInfo.Controls.Add(info);
            right.Controls.Add(gbInfo, 0, 0);

            // ----- 合同信息 -----
            var gbContracts = Theme.MakeGroup("合同信息");
            gbContracts.Dock = DockStyle.Fill;
            gbContracts.Margin = new Padding(0, 0, 0, 6);
            var tblContracts = new TableLayoutPanel();
            tblContracts.Dock = DockStyle.Fill;
            tblContracts.BackColor = Color.White;
            tblContracts.ColumnCount = 1;
            tblContracts.RowCount = 2;
            tblContracts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblContracts.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            tblContracts.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            _btnAddContract = Theme.MakeButton("新增合同", true, 84);
            _btnEditContract = Theme.MakeButton("编辑", false, 60);
            _btnDelContract = Theme.MakeButton("删除", false, 60);
            _btnAddContract.Click += delegate { OnNewContractClick(); };
            _btnEditContract.Click += delegate { OnEditContractClick(); };
            _btnDelContract.Click += delegate { OnDeleteContractClick(); };

            tblContracts.Controls.Add(MakeTopBar("同一企业可签多份合同（各自独立录入租金段，不自动累加）", _btnAddContract, _btnEditContract, _btnDelContract), 0, 0);

            _gridContracts = new BufferedDataGridView();
            Theme.StyleGrid(_gridContracts);
            _gridContracts.Dock = DockStyle.Fill;
            _gridContracts.Margin = new Padding(0);
            Theme.AddTextColumn(_gridContracts, "colConNo", "合同编号", 13F, DataGridViewContentAlignment.MiddleLeft, null, true);
            Theme.AddTextColumn(_gridContracts, "colConStart", "起始日期", 11F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd");
            Theme.AddTextColumn(_gridContracts, "colConEnd", "结束日期", 11F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd");
            Theme.AddTextColumn(_gridContracts, "colConDeposit", "押金", 10F, DataGridViewContentAlignment.MiddleRight, "N2");
            Theme.AddTextColumn(_gridContracts, "colConPrice", "单价", 9F, DataGridViewContentAlignment.MiddleRight, "0.00##");
            Theme.AddTextColumn(_gridContracts, "colConRooms", "房号", 26F, DataGridViewContentAlignment.MiddleLeft, null, true);
            Theme.AddTextColumn(_gridContracts, "colConStatus", "状态", 12F, DataGridViewContentAlignment.MiddleCenter);
            _gridContracts.CurrentCellChanged += OnContractSelectionChanged;
            _gridContracts.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OnEditContractClick(); };

            tblContracts.Controls.Add(_gridContracts, 0, 1);
            gbContracts.Controls.Add(tblContracts);
            right.Controls.Add(gbContracts, 0, 1);

            // ----- 租金段 -----
            var gbSegments = Theme.MakeGroup("租金段与收款（实收 = 各笔收款之和）");
            gbSegments.Dock = DockStyle.Fill;
            gbSegments.Margin = new Padding(0, 0, 0, 6);
            var tblSegments = new TableLayoutPanel();
            tblSegments.Dock = DockStyle.Fill;
            tblSegments.BackColor = Color.White;
            tblSegments.ColumnCount = 1;
            tblSegments.RowCount = 2;
            tblSegments.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblSegments.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            tblSegments.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            _btnAddSegment = Theme.MakeButton("新增租金段", true, 92);
            _btnEditSegment = Theme.MakeButton("编辑", false, 60);
            _btnDelSegment = Theme.MakeButton("删除", false, 60);
            _btnManagePayments = Theme.MakeButton("收款记录", true, 84);
            _btnAddSegment.Click += delegate { OnNewSegmentClick(); };
            _btnEditSegment.Click += delegate { OnEditSegmentClick(); };
            _btnDelSegment.Click += delegate { OnDeleteSegmentClick(); };
            _btnManagePayments.Click += delegate { OnManagePaymentsClick(); };

            tblSegments.Controls.Add(MakeTopBar("一行 = 一个租金段（期间 / 交租日期 / 应收金额）；实收与欠款由收款流水汇总得出", _btnAddSegment, _btnEditSegment, _btnDelSegment, _btnManagePayments), 0, 0);

            _gridSegments = new BufferedDataGridView();
            Theme.StyleGrid(_gridSegments);
            _gridSegments.Dock = DockStyle.Fill;
            _gridSegments.Margin = new Padding(0);
            Theme.AddTextColumn(_gridSegments, "colSegStart", "期间开始", 10F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 70;
            Theme.AddTextColumn(_gridSegments, "colSegEnd", "期间结束", 10F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 70;
            Theme.AddTextColumn(_gridSegments, "colSegDue", "交租日期", 10F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 70;
            Theme.AddTextColumn(_gridSegments, "colSegDueAmount", "应收金额", 10F, DataGridViewContentAlignment.MiddleRight, "N2").MinimumWidth = 60;
            Theme.AddTextColumn(_gridSegments, "colSegPaid", "已收金额", 10F, DataGridViewContentAlignment.MiddleRight, "N2").MinimumWidth = 60;
            Theme.AddTextColumn(_gridSegments, "colSegUnpaid", "未收金额", 10F, DataGridViewContentAlignment.MiddleRight, "N2").MinimumWidth = 60;
            Theme.AddTextColumn(_gridSegments, "colSegCount", "收款笔数", 7F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 50;
            Theme.AddTextColumn(_gridSegments, "colSegLastPay", "最后收款日", 11F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 70;
            Theme.AddTextColumn(_gridSegments, "colSegStatus", "状态", 12F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 64;
            Theme.AddTextColumn(_gridSegments, "colSegDays", "剩余天数", 11F, DataGridViewContentAlignment.MiddleCenter).MinimumWidth = 64;
            _gridSegments.CurrentCellChanged += delegate { if (!_loading) UpdateSegmentButtons(); };
            _gridSegments.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OnManagePaymentsClick(); };
            _gridSegments.CellFormatting += GridSegments_CellFormatting;

            tblSegments.Controls.Add(_gridSegments, 0, 1);
            gbSegments.Controls.Add(tblSegments);
            right.Controls.Add(gbSegments, 0, 2);

            // ----- 底部：走访记录 + 特别需求 -----
            var bottom = new TableLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.BackColor = Theme.WindowBack;
            bottom.ColumnCount = 2;
            bottom.RowCount = 1;
            bottom.Margin = new Padding(0);
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var gbVisits = Theme.MakeGroup("走访记录（双击行编辑）");
            gbVisits.Dock = DockStyle.Fill;
            gbVisits.Margin = new Padding(0, 0, 6, 0);
            var tblVisits = new TableLayoutPanel();
            tblVisits.Dock = DockStyle.Fill;
            tblVisits.BackColor = Color.White;
            tblVisits.ColumnCount = 1;
            tblVisits.RowCount = 2;
            tblVisits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblVisits.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            tblVisits.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _btnAddVisit = Theme.MakeButton("新增", true, 60);
            _btnEditVisit = Theme.MakeButton("编辑", false, 60);
            _btnDelVisit = Theme.MakeButton("删除", false, 60);
            _btnAddVisit.Click += delegate { OnNewVisitClick(); };
            _btnEditVisit.Click += delegate { OnEditVisitClick(); };
            _btnDelVisit.Click += delegate { OnDeleteVisitClick(); };
            tblVisits.Controls.Add(MakeTopBar("记录日期与走访内容，内容非空", _btnAddVisit, _btnEditVisit, _btnDelVisit), 0, 0);

            _gridVisits = new BufferedDataGridView();
            Theme.StyleGrid(_gridVisits);
            _gridVisits.Dock = DockStyle.Fill;
            _gridVisits.Margin = new Padding(0);
            Theme.AddTextColumn(_gridVisits, "colVisitDate", "走访日期", 24F, DataGridViewContentAlignment.MiddleCenter, "yyyy-MM-dd").MinimumWidth = 84;
            Theme.AddTextColumn(_gridVisits, "colVisitContent", "内容摘要", 76F, DataGridViewContentAlignment.MiddleLeft, null, true).MinimumWidth = 100;
            _gridVisits.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OnEditVisitClick(); };
            tblVisits.Controls.Add(_gridVisits, 0, 1);
            gbVisits.Controls.Add(tblVisits);
            bottom.Controls.Add(gbVisits, 0, 0);

            var gbNeeds = Theme.MakeGroup("企业特别需求");
            gbNeeds.Dock = DockStyle.Fill;
            gbNeeds.Margin = new Padding(0);
            var tblNeeds = new TableLayoutPanel();
            tblNeeds.Dock = DockStyle.Fill;
            tblNeeds.BackColor = Color.White;
            tblNeeds.ColumnCount = 1;
            tblNeeds.RowCount = 3;
            tblNeeds.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblNeeds.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            tblNeeds.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tblNeeds.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            _lblNeedsHint = new Label();
            _lblNeedsHint.Text = "可随时修改；离开输入框自动保存，清空需确认";
            _lblNeedsHint.Dock = DockStyle.Fill;
            _lblNeedsHint.AutoEllipsis = true;
            _lblNeedsHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblNeedsHint.ForeColor = Theme.TextMuted;
            _lblNeedsHint.Font = Theme.SmallFont;
            _lblNeedsHint.BackColor = Color.Transparent;
            _lblNeedsHint.Margin = new Padding(0);
            _txtNeeds = Theme.MakeTextBox(200, true);
            _txtNeeds.Dock = DockStyle.Fill;
            _txtNeeds.MaxLength = 2000;
            _txtNeeds.Margin = new Padding(0, 2, 0, 4);
            _txtNeeds.TextChanged += delegate { if (!_settingNeeds) _needsDirty = true; };
            _txtNeeds.Leave += delegate { SaveNeedsIfChanged(); };
            _btnSaveNeeds = Theme.MakeButton("保存", true, 66);
            _btnSaveNeeds.Height = 28;
            _btnSaveNeeds.Click += delegate { if (SaveNeedsIfChanged()) { if (_boundEnterpriseId != 0) { _needsDirty = false; _lblNeedsHint.Text = "已保存 " + DateTime.Now.ToString("HH:mm:ss") + "（离开输入框也会自动保存）"; } } };
            _btnClearNeeds = Theme.MakeButton("清空", false, 66);
            _btnClearNeeds.Height = 28;
            _btnClearNeeds.Click += delegate { OnClearNeedsClick(); };
            var needsBar = Theme.MakeButtonBar(_btnSaveNeeds, _btnClearNeeds);
            needsBar.Dock = DockStyle.Fill;
            needsBar.Margin = new Padding(0, 3, 0, 0);
            tblNeeds.Controls.Add(_lblNeedsHint, 0, 0);
            tblNeeds.Controls.Add(_txtNeeds, 0, 1);
            tblNeeds.Controls.Add(needsBar, 0, 2);
            gbNeeds.Controls.Add(tblNeeds);
            bottom.Controls.Add(gbNeeds, 1, 0);

            right.Controls.Add(bottom, 0, 3);
            _split.Panel2.Controls.Add(right);
        }

        // ==================================================================
        // 生命周期
        // ==================================================================

        private void MainForm_Load(object sender, EventArgs e)
        {
            ClampSplitter();
            _txtNeeds.Enabled = false;
            _btnSaveNeeds.Enabled = false;
            _btnClearNeeds.Enabled = false;
            _miExportThisYear.Text = "导出 " + DateTime.Today.Year + " 年 Excel 台账(&E)...";
            ReloadAll(null, null, null);
        }

        /// <summary>窗口尺寸变化后把分隔条位置限制在合法范围内，避免拖动或缩放时抛异常。</summary>
        private void ClampSplitter()
        {
            int width = _split.Width;
            if (width <= 0) return;
            int min = _split.Panel1MinSize;
            int max = width - _split.Panel2MinSize - _split.SplitterWidth;
            if (max < min) return;
            int wanted = _split.SplitterDistance;
            if (wanted < min) wanted = min;
            if (wanted > max) wanted = max;
            if (wanted != _split.SplitterDistance) _split.SplitterDistance = wanted;
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            if (_reminderShownOnce) return;
            _reminderShownOnce = true;
            BeginInvoke((Action)ShowReminder);
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_needsDirty)
            {
                bool ok = SaveNeedsIfChanged();
                if (!ok)
                {
                    if (!Msg.Confirm(this, "特别需求未能保存，仍要退出吗？")) e.Cancel = true;
                }
            }
            if (!e.Cancel) Logger.Info("主窗体关闭");
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5 && !e.Control && !e.Alt && !e.Shift) { e.Handled = true; OnRefreshClick(sender, EventArgs.Empty); }
        }

        // ==================================================================
        // 选择辅助
        // ==================================================================

        private long GetSelectedEnterpriseId()
        {
            var row = _gridEnterprise.CurrentRow;
            var ent = row == null ? null : row.Tag as Enterprise;
            return ent == null ? 0 : ent.Id;
        }

        private Enterprise GetSelectedEnterprise()
        {
            var row = _gridEnterprise.CurrentRow;
            return row == null ? null : row.Tag as Enterprise;
        }

        private Contract GetSelectedContract()
        {
            var row = _gridContracts.CurrentRow;
            return row == null ? null : row.Tag as Contract;
        }

        private RentSegment GetSelectedSegment()
        {
            var row = _gridSegments.CurrentRow;
            return row == null ? null : row.Tag as RentSegment;
        }

        private VisitRecord GetSelectedVisit()
        {
            var row = _gridVisits.CurrentRow;
            return row == null ? null : row.Tag as VisitRecord;
        }

        private static DataGridViewRow FindRow(DataGridView g, long id)
        {
            foreach (DataGridViewRow r in g.Rows)
            {
                if (r.Tag == null) continue;
                if (r.Tag is Enterprise && ((Enterprise)r.Tag).Id == id) return r;
                if (r.Tag is Contract && ((Contract)r.Tag).Id == id) return r;
                if (r.Tag is RentSegment && ((RentSegment)r.Tag).Id == id) return r;
                if (r.Tag is VisitRecord && ((VisitRecord)r.Tag).Id == id) return r;
            }
            return null;
        }

        private static void SelectRow(DataGridView g, long id)
        {
            if (g.Rows.Count == 0) return;
            DataGridViewRow target = id == 0 ? null : FindRow(g, id);
            if (target == null) target = g.Rows[0];
            g.ClearSelection();
            g.CurrentCell = target.Cells[0];
            target.Selected = true;
        }

        private static void SelectRow(DataGridView g, DataGridViewRow target)
        {
            if (target == null) return;
            g.ClearSelection();
            g.CurrentCell = target.Cells[0];
            target.Selected = true;
        }

        // ==================================================================
        // 刷新 / 绑定
        // ==================================================================

        private void ReloadAll(long? keepEnterpriseId, long? keepContractId, long? keepSegmentId)
        {
            // 特别需求有未保存内容时先尝试保存；保存失败就中止本次刷新，
            // 否则下面的 BindEnterpriseDetails → SetNeedsText 会把用户的编辑静默覆盖成库中旧值。
            if (!_loading && _boundEnterpriseId != 0 && _needsDirty)
            {
                if (!SaveNeedsIfChanged()) return;
            }
            long entId = keepEnterpriseId ?? GetSelectedEnterpriseId();
            long conId = keepContractId ?? 0;
            long segId = keepSegmentId ?? 0;
            if (keepContractId == null)
            {
                var cc = GetSelectedContract();
                conId = cc == null ? 0 : cc.Id;
            }
            if (keepSegmentId == null)
            {
                var ss = GetSelectedSegment();
                segId = ss == null ? 0 : ss.Id;
            }

            try
            {
                _snapshot = AppServices.Query.Load();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载台账数据失败");
                Msg.Error(this, "加载台账数据失败：" + ex.Message);
                return;
            }

            bool old = _loading;
            _loading = true;

            BindEnterpriseGrid(entId);
            var e = GetSelectedEnterprise();
            BindEnterpriseDetails(e, conId);
            _loading = old;
            _appliedKeyword = _txtSearch.Text ?? "";
            _appliedFilterIndex = _cboFilter.SelectedIndex < 0 ? 0 : _cboFilter.SelectedIndex;

            Validate();
            LoadSegmentsForSelectedContract(segId);
            UpdateStatusBar();
            UpdateReminderButton();
            UpdateSegmentButtons();
        }

        private void BindEnterpriseGrid(long keepEnterpriseId)
        {
            _gridEnterprise.Rows.Clear();
            if (_snapshot == null) { _lblEntCount.Text = "共 0 家"; return; }

            string kw = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            int filterIdx = _cboFilter.SelectedIndex < 0 ? 0 : _cboFilter.SelectedIndex;
            var visible = new List<Enterprise>();
            foreach (var e in _snapshot.Enterprises)
            {
                if (!MatchFilter(e, filterIdx)) continue;
                if (kw.Length > 0 && !MatchesKeyword(e, kw)) continue;
                visible.Add(e);
            }

            int i = 0;
            foreach (var e in visible)
            {
                var row = Theme.AddGridRow(_gridEnterprise, e,
                    e.Name ?? "",
                    DescribeRooms(e.RoomNames),
                    e.StatusSummary ?? "");
                if (e.StatusLevel == 2) Theme.ColorRow(row, Theme.DangerBack, Theme.Danger);
                else if (e.StatusLevel == 1) Theme.ColorRow(row, Theme.WarningBack, Theme.Warning);
                else Theme.ApplyAlternate(_gridEnterprise, row, i);
                row.Cells[0].ToolTipText = e.Name ?? "";
                row.Cells[1].ToolTipText = e.RoomNames ?? "";
                row.Cells[2].ToolTipText = e.StatusSummary ?? "";
                i++;
            }
            _lblEntCount.Text = "共 " + visible.Count + " 家" + (visible.Count != _snapshot.Enterprises.Count ? "（共 " + _snapshot.Enterprises.Count + " 家）" : "");
            SelectRow(_gridEnterprise, keepEnterpriseId);
        }

        private static bool MatchFilter(Enterprise e, int filterIdx)
        {
            switch (filterIdx)
            {
                case 1: return e.OverdueRentCount > 0;
                case 2: return e.DueSoonRentCount > 0;
                case 3: return e.ExpiringContractCount > 0;
                case 4: return e.StatusLevel == 0;
                default: return true;
            }
        }

        private bool MatchesKeyword(Enterprise e, string kw)
        {
            if (Contains(e.Name, kw)) return true;
            if (Contains(e.ContactName, kw)) return true;
            if (Contains(e.LegalPerson, kw)) return true;
            if (Contains(e.ContactPhone, kw)) return true;
            if (Contains(e.LegalPhone, kw)) return true;
            if (Contains(e.RoomNames, kw)) return true;
            if (_snapshot != null && _snapshot.ContractsByEnterprise.ContainsKey(e.Id))
            {
                foreach (var c in _snapshot.ContractsByEnterprise[e.Id])
                {
                    if (Contains(c.ContractNo, kw)) return true;
                }
            }
            return false;
        }

        private static bool Contains(string text, string kw)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string DescribeRooms(string roomNames)
        {
            if (string.IsNullOrEmpty(roomNames)) return "—";
            return roomNames;
        }

        private void BindEnterpriseDetails(Enterprise e, long keepContractId)
        {
            _gridContracts.Rows.Clear();
            _gridSegments.Rows.Clear();
            _gridVisits.Rows.Clear();

            if (e == null)
            {
                _boundEnterpriseId = 0;
                _lblEntName.Text = "—";
                _lblContact.Text = "—";
                _lblContactPhone.Text = "—";
                _lblLegal.Text = "—";
                _lblLegalPhone.Text = "—";
                _lblRemark.Text = "—";
                SetNeedsText("");
                _txtNeeds.Enabled = false;
                _btnSaveNeeds.Enabled = false;
                _btnClearNeeds.Enabled = false;
                return;
            }

            _lblEntName.Text = e.Name ?? "—";
            _lblContact.Text = NullToDash(e.ContactName);
            _lblContactPhone.Text = NullToDash(e.ContactPhone);
            _lblLegal.Text = NullToDash(e.LegalPerson);
            _lblLegalPhone.Text = NullToDash(e.LegalPhone);
            _lblRemark.Text = NullToDash(e.Remark);

            // 合同
            List<Contract> contracts = null;
            if (_snapshot != null) _snapshot.ContractsByEnterprise.TryGetValue(e.Id, out contracts);
            if (contracts != null)
            {
                int i = 0;
                foreach (var c in contracts)
                {
                    var cs = ContractStatusService.Evaluate(c, _snapshot.Today, _snapshot.AdvanceDays);
                    var row = Theme.AddGridRow(_gridContracts, c,
                        NullToDash(c.ContractNo),
                        c.StartDate,
                        c.EndDate,
                        c.Deposit,
                        c.UnitPrice.HasValue ? (object)c.UnitPrice.Value : null,
                        DescribeRooms(c.RoomNames),
                        cs.ShortStatus);
                    if (cs.IsExpired) Theme.ColorRow(row, Theme.DangerBack, Theme.Danger);
                    else if (cs.IsExpiring) Theme.ColorRow(row, Theme.WarningBack, Theme.Warning);
                    else Theme.ApplyAlternate(_gridContracts, row, i);
                    row.Cells[4].ToolTipText = c.UnitPrice.HasValue ? "单价（元/㎡/天）：" + MoneyHelper.DisplayRate(c.UnitPrice.Value) : "未填写单价";
                    row.Cells[5].ToolTipText = c.RoomNames ?? "";
                    row.Cells[6].ToolTipText = cs.StatusText + (c.EnterpriseContractCount > 1 ? "；该企业共 " + c.EnterpriseContractCount + " 份合同（各自独立）" : "");
                    i++;
                }
            }
            SelectRow(_gridContracts, keepContractId);

            // 走访记录
            BindVisits(e.Id);

            // 特别需求
            _boundEnterpriseId = e.Id;
            SetNeedsText(e.SpecialNeeds ?? "");
            _txtNeeds.Enabled = true;
            _btnSaveNeeds.Enabled = true;
            _btnClearNeeds.Enabled = true;
            _lblNeedsHint.Text = "可随时修改；离开输入框自动保存，清空需确认";
        }

        private void BindVisits(long enterpriseId)
        {
            _gridVisits.Rows.Clear();
            List<VisitRecord> visits;
            try { visits = AppServices.Visits.GetByEnterprise(enterpriseId); }
            catch (Exception ex)
            {
                Logger.Error(ex, "加载走访记录失败");
                return;
            }
            foreach (var v in visits)
            {
                string summary = (v.Content ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (summary.Length > 40) summary = summary.Substring(0, 40) + "…";
                var row = Theme.AddGridRow(_gridVisits, v, v.VisitDate, summary);
                if (!v.VisitDate.HasValue) row.Cells[0].Value = "未填日期";
                row.Cells[1].ToolTipText = v.Content ?? "";
            }
        }

        private void SetNeedsText(string text)
        {
            _settingNeeds = true;
            try
            {
                _txtNeeds.Text = text ?? "";
                _needsDirty = false;
                _boundNeedsText = (text ?? "").Trim();
            }
            finally { _settingNeeds = false; }
        }

        private void OnSearchOrFilterChanged()
        {
            if (_loading) return;
            // 搜索 / 筛选会重建左侧企业列表：统一走 ReloadAll，
            // 在 _loading 保护下完成清空 → 填充 → 重选 → 重新绑定右侧详情，
            // 避免在 DataGridView 自身的行集合变更过程中被重入。
            if (!SaveNeedsIfChanged())
            {
                // 保存失败：把搜索框/筛选下拉恢复到与列表一致的旧条件，避免“控件显示新条件、列表还是旧数据”
                bool old = _loading;
                _loading = true;
                try
                {
                    _txtSearch.Text = _appliedKeyword;
                    _cboFilter.SelectedIndex = _appliedFilterIndex;
                }
                finally { _loading = old; }
                return;
            }
            // 搜索/筛选只改变左侧企业列表：保留当前企业下已选中的合同与租金段，不要把选中重置到第一项
            var curContract = GetSelectedContract();
            var curSegment = GetSelectedSegment();
            ReloadAll(GetSelectedEnterpriseId(), curContract == null ? 0 : curContract.Id, curSegment == null ? 0 : curSegment.Id);
        }

        private void OnEnterpriseSelectionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            long id = GetSelectedEnterpriseId();
            if (id == _boundEnterpriseId) return;
            if (_enterpriseChangeScheduled) return;
            // 重要：SelectionChanged 可能在 DataGridView 内部切换 CurrentCell 的过程中触发，
            // 此刻同步清空 / 重建行集合会与控件随后的内部收尾（按旧行索引取消选中）互相覆盖，
            // 导致右侧仍停留在上一家企业。因此把“切换企业”推迟到消息循环空闲时统一处理。
            _enterpriseChangeScheduled = true;
            BeginInvoke((Action)ProcessPendingEnterpriseSelection);
        }

        private void ProcessPendingEnterpriseSelection()
        {
            _enterpriseChangeScheduled = false;
            if (_loading || IsDisposed || !IsHandleCreated) return;
            long id = GetSelectedEnterpriseId();
            if (id == _boundEnterpriseId) return;
            if (!SaveNeedsIfChanged())
            {
                // 上一家企业的特别需求保存失败：恢复到仍绑定的企业，避免右侧与选中行不一致。
                bool old = _loading;
                _loading = true;
                try { SelectRow(_gridEnterprise, _boundEnterpriseId); }
                finally { _loading = old; }
                return;
            }
            ReloadAll(id, 0, 0);
        }

        private void OnContractSelectionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            LoadSegmentsForSelectedContract(0);
            UpdateSegmentButtons();
        }

        private void LoadSegmentsForSelectedContract(long keepSegmentId)
        {
            bool old = _loading;
            _loading = true;
            _gridSegments.Rows.Clear();
            var c = GetSelectedContract();
            if (c != null && _snapshot != null)
            {
                List<RentSegment> segs;
                if (_snapshot.SegmentsByContract.TryGetValue(c.Id, out segs))
                {
                    int i = 0;
                    foreach (var s in segs)
                    {
                        var st = RentStatusService.Evaluate(s, _snapshot.Today, _snapshot.AdvanceDays);
                        DateTime? lastPay = null;
                        if (s.Payments != null)
                        {
                            foreach (var p in s.Payments) { if (!lastPay.HasValue || p.PayDate > lastPay.Value) lastPay = p.PayDate; }
                        }
                        string daysText = st.IsSettled ? "—"
                            : (st.DaysToDue < 0 ? "逾期 " + (-st.DaysToDue) + " 天"
                            : (st.DaysToDue == 0 ? "今天到期" : "剩 " + st.DaysToDue + " 天"));

                        var row = Theme.AddGridRow(_gridSegments, s,
                            s.PeriodStart,
                            s.PeriodEnd,
                            s.DueDate,
                            s.AmountDue,
                            st.PaidAmount,
                            st.UnpaidAmount,
                            st.PaymentCount,
                            lastPay.HasValue ? (object)lastPay.Value : null,
                            st.ShortStatus,
                            daysText);

                        string key = RentStatusService.ColorKey(st);
                        if (key == "red") Theme.ColorRow(row, Theme.DangerBack, Theme.Danger);
                        else if (key == "yellow") Theme.ColorRow(row, Theme.WarningBack, Theme.Warning);
                        else Theme.ApplyAlternate(_gridSegments, row, i);

                        row.Cells["colSegStatus"].ToolTipText = st.StatusText + "；应收 " + MoneyHelper.DisplayPlain(s.AmountDue) + " 元，已收 " + st.PaymentCount + " 笔计 " + MoneyHelper.DisplayPlain(st.PaidAmount) + " 元";
                        row.Cells["colSegDueAmount"].ToolTipText = "应收金额 " + MoneyHelper.DisplayPlain(s.AmountDue) + " 元";
                        row.Cells["colSegUnpaid"].ToolTipText = st.UnpaidAmount < 0 ? "超收 " + MoneyHelper.DisplayPlain(-st.UnpaidAmount) + " 元" : "未收金额 " + MoneyHelper.DisplayPlain(st.UnpaidAmount) + " 元";
                        if (st.IsSettled) row.Cells["colSegStatus"].Style.ForeColor = Theme.Success;
                        if (!string.IsNullOrEmpty(s.Remark)) row.Cells["colSegStatus"].ToolTipText += "\r\n备注：" + s.Remark;
                        i++;
                    }
                }
            }
            _loading = old;
            SelectRow(_gridSegments, keepSegmentId);
            UpdateSegmentButtons();
        }

        /// <summary>日期列统一按 yyyy-MM-dd 显示（ToString("d") 会随区域设置变化）。</summary>
        private void GridSegments_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.ColumnIndex < 0 || e.RowIndex < 0) return;
            var col = _gridSegments.Columns[e.ColumnIndex];
            if (col.Name == "colSegStart" || col.Name == "colSegEnd" || col.Name == "colSegDue")
            {
                if (e.Value is DateTime) e.Value = ((DateTime)e.Value).ToString("yyyy-MM-dd");
                e.FormattingApplied = true;
            }
        }

        private void UpdateSegmentButtons()
        {
            bool hasSeg = _gridSegments.CurrentRow != null;
            _btnEditSegment.Enabled = hasSeg;
            _btnDelSegment.Enabled = hasSeg;
            _btnManagePayments.Enabled = hasSeg;
        }

        private void UpdateStatusBar()
        {
            if (_snapshot == null) return;
            _slEnt.Text = "共 " + _snapshot.Enterprises.Count + " 家企业";
            _slOverdue.Text = "逾期 " + _snapshot.TotalOverdueSegments + " 笔";
            _slPending.Text = "待交 " + _snapshot.TotalPendingSegments + " 笔";
            _slExpiring.Text = "合同将到期 " + _snapshot.TotalExpiringContracts + " 份";
            _slYear.Text = "当前年：" + DateTime.Today.Year;
            _slOverdue.ForeColor = _snapshot.TotalOverdueSegments > 0 ? Theme.Danger : Theme.TextMuted;
            _slPending.ForeColor = _snapshot.TotalPendingSegments > 0 ? Theme.Warning : Theme.TextMuted;
            _slExpiring.ForeColor = _snapshot.TotalExpiringContracts > 0 ? Theme.Warning : Theme.TextMuted;
        }

        private void UpdateReminderButton()
        {
            try
            {
                int n = 0;
                if (_snapshot != null) n = ReminderService.Build(_snapshot).TotalCount;
                _btnReminder.Text = n > 0 ? "提醒 (" + n + ")" : "提醒";
            }
            catch { _btnReminder.Text = "提醒"; }
        }

        private static string NullToDash(string s) { return string.IsNullOrWhiteSpace(s) ? "—" : s; }

        // ==================================================================
        // 特别需求
        // ==================================================================

        private bool SaveNeedsIfChanged()
        {
            if (_boundEnterpriseId == 0) return true;
            string text = (_txtNeeds.Text ?? "").Trim();
            if (!_needsDirty && text == _boundNeedsText) return true;
            if (text == _boundNeedsText) { _needsDirty = false; return true; }
            try
            {
                var ent = AppServices.Enterprises.GetById(_boundEnterpriseId);
                if (ent == null) { _needsDirty = false; return true; }
                ent.SpecialNeeds = text.Length == 0 ? null : text;
                AppServices.Enterprises.Save(ent);
                _boundNeedsText = text;
                _needsDirty = false;
                if (_snapshot != null && _snapshot.EnterpriseMap.ContainsKey(_boundEnterpriseId))
                    _snapshot.EnterpriseMap[_boundEnterpriseId].SpecialNeeds = ent.SpecialNeeds;
                _lblNeedsHint.Text = "已自动保存 " + DateTime.Now.ToString("HH:mm:ss");
                return true;
            }
            catch (BusinessException ex)
            {
                Msg.Warn(this, ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "保存企业特别需求失败");
                Msg.Error(this, "保存特别需求失败：" + ex.Message);
                return false;
            }
        }

        private void OnClearNeedsClick()
        {
            if (_boundEnterpriseId == 0) return;
            string cur = (_txtNeeds.Text ?? "").Trim();
            if (cur.Length == 0 && string.IsNullOrEmpty(_boundNeedsText)) { _lblNeedsHint.Text = "特别需求已为空"; return; }
            if (!Msg.Confirm(this, "确定清空当前企业的「特别需求」吗？\r\n清空后将立即保存，且不可恢复。")) return;
            _settingNeeds = true;
            _txtNeeds.Text = "";
            _settingNeeds = false;
            _needsDirty = true;
            if (SaveNeedsIfChanged())
            {
                _lblNeedsHint.Text = "特别需求已清空并保存 " + DateTime.Now.ToString("HH:mm:ss");
            }
            else
            {
                // 保存失败：恢复原文本
                SetNeedsText(_boundNeedsText);
            }
        }

        // ==================================================================
        // 企业操作
        // ==================================================================

        private void OnNewEnterpriseClick(object sender, EventArgs e)
        {
            try
            {
                // 快捷键（Ctrl+N）不会先触发特别需求输入框的 Leave，必须在此显式保存上一家企业的未保存编辑
                if (!SaveNeedsIfChanged()) return;
                using (var f = new EnterpriseEditForm(0))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("新增企业：" + f.SavedName + "（Id=" + f.SavedId + "）");
                    ResetSearchAndFilterQuietly();
                    ReloadAll(f.SavedId, 0, 0);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "新增企业"); }
        }

        private void OnEditEnterpriseClick(object sender, EventArgs e)
        {
            var ent = GetSelectedEnterprise();
            if (ent == null) { Msg.Info(this, "请先在左侧列表中选择一家企业。"); return; }
            try
            {
                if (!SaveNeedsIfChanged()) return;
                using (var f = new EnterpriseEditForm(ent.Id))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("编辑企业：" + ent.Name + "（Id=" + ent.Id + "）");
                    ReloadAll(ent.Id, GetSelectedContract() == null ? 0 : GetSelectedContract().Id, GetSelectedSegment() == null ? 0 : GetSelectedSegment().Id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "编辑企业"); }
        }

        private void OnDeleteEnterpriseClick(object sender, EventArgs e)
        {
            var ent = GetSelectedEnterprise();
            if (ent == null) { Msg.Info(this, "请先在左侧列表中选择一家企业。"); return; }
            try
            {
                if (ent.Contracts != null && ent.Contracts.Count > 0)
                {
                    Msg.Warn(this, "企业「" + ent.Name + "」名下还有 " + ent.Contracts.Count + " 份合同，不能直接删除企业。\r\n请先删除该企业的全部合同（会一并删除合同下的租金段与收款记录），再删除企业。");
                    return;
                }
                if (!Msg.Confirm(this, "确定删除企业「" + ent.Name + "」吗？\r\n删除后不可恢复（其走访记录与特别需求也会一并删除）。")) return;
                AppServices.Enterprises.Delete(ent.Id);
                Logger.Info("删除企业：" + ent.Name + "（Id=" + ent.Id + "）");
                ReloadAll(0, 0, 0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex) { HandleUiError(ex, "删除企业"); }
        }

        private void ResetSearchAndFilterQuietly()
        {
            bool old = _loading;
            _loading = true;
            try
            {
                if (_txtSearch.Text.Length > 0) _txtSearch.Text = "";
                if (_cboFilter.SelectedIndex != 0) _cboFilter.SelectedIndex = 0;
            }
            finally { _loading = old; }
        }

        // ==================================================================
        // 合同操作
        // ==================================================================

        private void OnNewContractClick()
        {
            var ent = GetSelectedEnterprise();
            if (ent == null) { Msg.Info(this, "请先在左侧列表中选择一家企业，再为其新增合同。"); return; }
            try
            {
                using (var f = new ContractEditForm(ent.Id, 0))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("新增合同：企业=" + ent.Name + "，合同编号=" + (f.SavedContractNo ?? "") + "（Id=" + f.SavedId + "）");
                    ReloadAll(ent.Id, f.SavedId, 0);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "新增合同"); }
        }

        private void OnEditContractClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            if (ent == null || c == null) { Msg.Info(this, "请先选择企业并在合同列表中选择一份合同。"); return; }
            try
            {
                using (var f = new ContractEditForm(ent.Id, c.Id))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("编辑合同：Id=" + c.Id + "，编号=" + (f.SavedContractNo ?? ""));
                    // 合同未变时保留原来选中的租金段，避免编辑保存后操作对象悄悄跳回第一条
                    var curSeg = GetSelectedSegment();
                    ReloadAll(ent.Id, c.Id, curSeg == null ? 0 : curSeg.Id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "编辑合同"); }
        }

        private void OnDeleteContractClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            if (ent == null || c == null) { Msg.Info(this, "请先选择要删除的合同。"); return; }
            try
            {
                int segCount = 0, payCount = 0;
                if (_snapshot != null && _snapshot.SegmentsByContract.ContainsKey(c.Id))
                {
                    foreach (var s in _snapshot.SegmentsByContract[c.Id])
                    {
                        segCount++;
                        if (s.Payments != null) payCount += s.Payments.Count;
                    }
                }
                string text = "确定删除合同「" + NullToDash(c.ContractNo) + "」（" + c.StartDate.ToString("yyyy-MM-dd") + " ~ " + c.EndDate.ToString("yyyy-MM-dd") + "）吗？\r\n\r\n" +
                              "将同时删除该合同下的 " + segCount + " 个租金段、" + payCount + " 笔收款记录以及房号关联，删除后不可恢复！";
                if (!Msg.Confirm(this, text)) return;
                AppServices.Contracts.Delete(c.Id);
                Logger.Info("删除合同：Id=" + c.Id + "，编号=" + (c.ContractNo ?? "") + "（级联租金段 " + segCount + "，收款 " + payCount + "）");
                ReloadAll(ent.Id, 0, 0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex) { HandleUiError(ex, "删除合同"); }
        }

        // ==================================================================
        // 租金段 / 收款
        // ==================================================================

        private void OnNewSegmentClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            if (ent == null || c == null) { Msg.Info(this, "请先选择一份合同，再为其新增租金段。"); return; }
            try
            {
                using (var f = new RentSegmentEditForm(c.Id, 0))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("新增租金段：合同Id=" + c.Id + "，租金段Id=" + f.SavedId);
                    ReloadAll(ent.Id, c.Id, f.SavedId);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "新增租金段"); }
        }

        private void OnEditSegmentClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            var s = GetSelectedSegment();
            if (ent == null || c == null || s == null) { Msg.Info(this, "请先选择要编辑的租金段。"); return; }
            try
            {
                using (var f = new RentSegmentEditForm(c.Id, s.Id))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("编辑租金段：Id=" + s.Id);
                    ReloadAll(ent.Id, c.Id, s.Id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "编辑租金段"); }
        }

        private void OnDeleteSegmentClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            var s = GetSelectedSegment();
            if (ent == null || c == null || s == null) { Msg.Info(this, "请先选择要删除的租金段。"); return; }
            try
            {
                int n = s.Payments == null ? 0 : s.Payments.Count;
                string text = "确定删除租金段（" + s.PeriodStart.ToString("yyyy-MM-dd") + " ~ " + s.PeriodEnd.ToString("yyyy-MM-dd") + "，应收 " + MoneyHelper.DisplayPlain(s.AmountDue) + " 元）吗？";
                if (n > 0) text += "\r\n\r\n该租金段下已有 " + n + " 笔收款记录，将一并删除且不可恢复！";
                if (!Msg.Confirm(this, text)) return;
                AppServices.Segments.Delete(s.Id);
                Logger.Info("删除租金段：Id=" + s.Id + "（级联收款 " + n + " 笔）");
                ReloadAll(ent.Id, c.Id, 0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex) { HandleUiError(ex, "删除租金段"); }
        }

        private void OnManagePaymentsClick()
        {
            var ent = GetSelectedEnterprise();
            var c = GetSelectedContract();
            var s = GetSelectedSegment();
            if (ent == null || c == null || s == null) { Msg.Info(this, "请先选择一个租金段，再打开收款记录。"); return; }
            try
            {
                using (var f = new PaymentManageForm(s.Id))
                {
                    f.ShowDialog(this);
                }
                ReloadAll(ent.Id, c.Id, s.Id);
            }
            catch (Exception ex) { HandleUiError(ex, "收款记录"); }
        }

        // ==================================================================
        // 走访记录
        // ==================================================================

        private void OnNewVisitClick()
        {
            var ent = GetSelectedEnterprise();
            if (ent == null) { Msg.Info(this, "请先选择一家企业。"); return; }
            try
            {
                using (var f = new VisitRecordEditForm(ent.Id, 0))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("新增走访记录：企业Id=" + ent.Id + "，记录Id=" + f.SavedId);
                    BindVisits(ent.Id);
                    SelectVisits(f.SavedId);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "新增走访记录"); }
        }

        private void OnEditVisitClick()
        {
            var ent = GetSelectedEnterprise();
            var v = GetSelectedVisit();
            if (ent == null || v == null) { Msg.Info(this, "请先选择一条走访记录。"); return; }
            try
            {
                using (var f = new VisitRecordEditForm(ent.Id, v.Id))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    Logger.Info("编辑走访记录：Id=" + v.Id);
                    BindVisits(ent.Id);
                    SelectVisits(v.Id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "编辑走访记录"); }
        }

        private void OnDeleteVisitClick()
        {
            var ent = GetSelectedEnterprise();
            var v = GetSelectedVisit();
            if (ent == null || v == null) { Msg.Info(this, "请先选择要删除的走访记录。"); return; }
            try
            {
                string preview = (v.Content ?? "").Replace("\r", " ").Replace("\n", " ");
                if (preview.Length > 30) preview = preview.Substring(0, 30) + "…";
                if (!Msg.Confirm(this, "确定删除这条走访记录吗？\r\n\r\n" + (v.VisitDate.HasValue ? v.VisitDate.Value.ToString("yyyy-MM-dd") + "：" : "") + preview + "\r\n\r\n删除后不可恢复。")) return;
                AppServices.Visits.Delete(v.Id);
                Logger.Info("删除走访记录：Id=" + v.Id);
                BindVisits(ent.Id);
                SelectVisits(0);
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex) { HandleUiError(ex, "删除走访记录"); }
        }

        private void SelectVisits(long id)
        {
            bool old = _loading;
            _loading = true;
            try { SelectRow(_gridVisits, id); }
            finally { _loading = old; }
        }

        // ==================================================================
        // 菜单 / 工具栏动作
        // ==================================================================

        private void OnRefreshClick(object sender, EventArgs e)
        {
            if (!SaveNeedsIfChanged()) return;
            ReloadAll(GetSelectedEnterpriseId(), GetSelectedContract() == null ? 0 : GetSelectedContract().Id, GetSelectedSegment() == null ? 0 : GetSelectedSegment().Id);
        }

        private void OnReminderClick(object sender, EventArgs e)
        {
            ShowReminder();
        }

        private void ShowReminder()
        {
            try
            {
                var bundle = AppServices.Reminders.Build();
                _pendingJumpEnterpriseId = null;
                using (var f = new ReminderForm(bundle, delegate(long eid) { _pendingJumpEnterpriseId = eid; }))
                {
                    f.ShowDialog(this);
                }
                if (_pendingJumpEnterpriseId.HasValue)
                {
                    long id = _pendingJumpEnterpriseId.Value;
                    _pendingJumpEnterpriseId = null;
                    JumpToEnterprise(id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "打开提醒中心"); }
        }

        private void JumpToEnterprise(long enterpriseId)
        {
            if (_snapshot == null || !_snapshot.EnterpriseMap.ContainsKey(enterpriseId))
            {
                ReloadAll(enterpriseId, 0, 0);
                return;
            }
            if (FindRow(_gridEnterprise, enterpriseId) == null)
            {
                ResetSearchAndFilterQuietly();
                bool old = _loading;
                _loading = true;
                try { BindEnterpriseGrid(enterpriseId); }
                finally { _loading = old; }
            }
            var row = FindRow(_gridEnterprise, enterpriseId);
            if (row == null) return;
            if (GetSelectedEnterpriseId() == enterpriseId)
            {
                // 已在当前企业：确保合同/租金段是最新的
                ReloadAll(enterpriseId, 0, 0);
                return;
            }
            SelectRow(_gridEnterprise, enterpriseId);
            // SelectRow 会触发 SelectionChanged → OnEnterpriseSelectionChanged → 重新加载右侧
        }

        private void OnManageFloors()
        {
            try { using (var f = new FloorManageForm()) f.ShowDialog(this); ReloadAll(GetSelectedEnterpriseId(), GetSelectedContract() == null ? 0 : GetSelectedContract().Id, GetSelectedSegment() == null ? 0 : GetSelectedSegment().Id); }
            catch (Exception ex) { HandleUiError(ex, "楼层管理"); }
        }

        private void OnManageRooms()
        {
            try { using (var f = new RoomManageForm()) f.ShowDialog(this); ReloadAll(GetSelectedEnterpriseId(), GetSelectedContract() == null ? 0 : GetSelectedContract().Id, GetSelectedSegment() == null ? 0 : GetSelectedSegment().Id); }
            catch (Exception ex) { HandleUiError(ex, "房号管理"); }
        }

        private void OnSummaryClick()
        {
            try { using (var f = new SummaryForm()) f.ShowDialog(this); }
            catch (Exception ex) { HandleUiError(ex, "汇总"); }
        }

        private void OnExportClick(int year)
        {
            using (var sfd = new SaveFileDialog())
            {
                sfd.Title = "导出 Excel 台账（" + year + " 年）";
                sfd.Filter = "Excel 工作簿 (*.xlsx)|*.xlsx";
                sfd.InitialDirectory = AppPaths.ExportDir;
                sfd.FileName = "企业台账_" + year + "年_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xlsx";
                sfd.OverwritePrompt = true;
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                ExportTo(sfd.FileName, year);
            }
        }

        private void ExportTo(string path, int year)
        {
            Cursor old = Cursor;
            Cursor = Cursors.WaitCursor;
            try
            {
                var r = AppServices.Export.Export(path, year);
                Logger.Info("导出 Excel 台账：year=" + year + "，file=" + r.FilePath + "，明细 " + r.DetailCount + "，收款 " + r.PaymentCount + "，汇总 " + r.SummaryCount + "，走访 " + r.VisitCount + "，年度租金 " + r.YearRentTotal + "，年度收款 " + r.YearPaymentSum + "，核对一致=" + r.Reconciled);
                string text = "导出成功！\r\n\r\n文件：" + r.FilePath +
                              "\r\n年度：" + r.Year + " 年" +
                              "\r\n应收费明细：" + r.DetailCount + " 行" +
                              "\r\n收款流水明细：" + r.PaymentCount + " 行" +
                              "\r\n汇总统计：" + r.SummaryCount + " 行" +
                              "\r\n走访记录：" + r.VisitCount + " 行" +
                              "\r\n\r\n年度收租合计（按收款日期）：" + r.YearPaymentSum.ToString("N2") + " 元" +
                              "\r\n汇总表年度收租总额：" + r.YearRentTotal.ToString("N2") + " 元" +
                              "\r\n\r\n" + (r.Reconciled ? "✔ 收款明细年度合计与汇总表年度收租总额核对一致。" : "✘ 警告：收款明细年度合计与汇总表年度收租总额不一致，请勿使用该导出结果并联系维护人员！");
                Msg.Info(this, text);
                if (Msg.Confirm(this, "是否立即打开导出的 Excel 文件？"))
                {
                    try { Process.Start(new ProcessStartInfo(r.FilePath) { UseShellExecute = true }); }
                    catch (Exception ex) { Msg.Warn(this, "无法自动打开文件，请手动打开：" + r.FilePath + "\r\n" + ex.Message); }
                }
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex)
            {
                Logger.Error(ex, "导出 Excel 失败");
                Msg.Error(this, "导出失败：" + ex.Message + "\r\n\r\n请确认目标文件未被其他程序（如 Excel）占用，且目标目录有写入权限。");
            }
            finally { Cursor = old; }
        }

        private void OnManualBackupClick(object sender, EventArgs e)
        {
            try
            {
                if (!SaveNeedsIfChanged()) return;
                Cursor old = Cursor;
                Cursor = Cursors.WaitCursor;
                try
                {
                    var r = AppServices.Backups.ManualBackup();
                    Cursor = old;
                    Msg.Info(this, "手动备份成功！\r\n\r\n文件：" + (r.Backup != null ? r.Backup.FileName : "") +
                                  "\r\n位置：" + AppPaths.BackupDir + "\r\n\r\n手动备份不计入自动备份保留数量，不会被自动清理，会一直保留直到您手动删除。");
                }
                finally { Cursor = old; }
            }
            catch (BusinessException ex) { Msg.Warn(this, ex.Message); }
            catch (Exception ex) { HandleUiError(ex, "手动备份"); }
        }

        private void OnBackupManageClick()
        {
            try
            {
                if (!SaveNeedsIfChanged()) return;
                using (var f = new BackupForm())
                {
                    f.ShowDialog(this);
                    if (f.RestoreCompleted)
                    {
                        Logger.Info("已从备份恢复数据，程序自动关闭；请重新启动程序以重新加载全部界面。");
                        Close();
                        Application.Exit();
                        return;
                    }
                }
            }
            catch (Exception ex) { HandleUiError(ex, "备份管理"); }
        }

        private void OnSettingsClick()
        {
            try
            {
                using (var f = new SettingsForm())
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    ReloadAll(GetSelectedEnterpriseId(), GetSelectedContract() == null ? 0 : GetSelectedContract().Id, GetSelectedSegment() == null ? 0 : GetSelectedSegment().Id);
                }
            }
            catch (Exception ex) { HandleUiError(ex, "系统设置"); }
        }

        private void HandleUiError(Exception ex, string action)
        {
            if (ex is BusinessException)
            {
                Msg.Warn(this, ex.Message);
                return;
            }
            Logger.Error(ex, action + " 失败");
            Msg.Error(this, action + "失败：" + ex.Message + "\r\n\r\n详细信息已写入 Logs 目录。");
        }
    }
}
