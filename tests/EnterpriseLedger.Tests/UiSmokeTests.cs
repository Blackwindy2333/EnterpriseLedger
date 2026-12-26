using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using EnterpriseLedger.UI;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>
    /// 界面冒烟测试：在 STA 线程上真实创建并显示各个窗体（不进入模态消息循环），
    /// 验证主窗体加载数据、搜索 / 筛选、特别需求自动保存以及全部编辑对话框能够正常打开。
    /// 这些测试不依赖人工点击，专门捕获构造函数 / Load / Shown 中的运行时异常。
    /// </summary>
    public class UiSmokeTests
    {
        private sealed class Seed
        {
            public long EnterpriseA, EnterpriseB, FloorId, RoomA, RoomB, RoomC;
            public long ContractA, ContractB, SegOverdue, SegPartial, SegPaid, SegUpcoming, Visit;
        }

        // ==================================================================
        // 辅助
        // ==================================================================

        private static Exception _pendingUiException;
        private static bool _threadExceptionHooked;

        private static void OnUiThreadException(object sender, ThreadExceptionEventArgs e)
        {
            if (_pendingUiException == null) _pendingUiException = e.Exception;
        }

        /// <summary>
        /// 在独立的 STA 线程上执行界面代码。WinForms 事件处理器里抛出的异常会被
        /// Application.ThreadException 捕获并记录（默认模式），随后使测试失败；
        /// 不采用 ThrowException 模式，因为它会让测试宿主进程直接崩溃。
        /// </summary>
        private static void RunSta(Action body, int timeoutMs = 30000)
        {
            Exception error = null;
            var thread = new Thread(delegate()
            {
                try
                {
                    if (!_threadExceptionHooked)
                    {
                        Application.ThreadException += OnUiThreadException;
                        _threadExceptionHooked = true;
                    }
                    Application.EnableVisualStyles();
                    _pendingUiException = null;
                    body();
                    Application.DoEvents();
                    if (_pendingUiException != null)
                    {
                        var ex = _pendingUiException;
                        _pendingUiException = null;
                        throw new Exception("UI 事件处理器抛出异常：" + ex, ex);
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            if (!thread.Join(timeoutMs))
                throw new TimeoutException("UI 冒烟测试在 " + timeoutMs + "ms 内未结束：可能弹出了模态提示框。");
            if (error != null) throw new Exception("UI 线程抛出异常：" + error, error);
            if (_pendingUiException != null)
            {
                var ex = _pendingUiException;
                _pendingUiException = null;
                throw new Exception("UI 线程事件处理器抛出异常：" + ex, ex);
            }
        }

        private static void Pump(int ms = 180)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if (_pendingUiException != null)
                {
                    var ex = _pendingUiException;
                    _pendingUiException = null;
                    throw new Exception("UI 事件处理器抛出异常：" + ex, ex);
                }
                Thread.Sleep(10);
            } while (sw.ElapsedMilliseconds < ms);
        }

        private static T Field<T>(object target, string name) where T : class
        {
            var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.True(f != null, "找不到字段 " + name);
            return f.GetValue(target) as T;
        }

        private static Seed SeedUiData()
        {
            var today = DateTime.Today;
            var s = new Seed();
            s.EnterpriseA = Data.NewEnterprise("华东精密机械有限公司", "需要 200KVA 电力增容；\r\n配合消防验收");
            s.EnterpriseB = Data.NewEnterprise("新锐科技有限公司");
            s.FloorId = Data.NewFloor("1F", 900m, 300m, 1);
            s.RoomA = Data.NewRoom(s.FloorId, "101");
            s.RoomB = Data.NewRoom(s.FloorId, "102");
            s.RoomC = Data.NewRoom(s.FloorId, "103");
            s.ContractA = Data.NewContract(s.EnterpriseA, today.AddDays(-300), today.AddDays(200), s.RoomA);
            s.ContractB = Data.NewContract(s.EnterpriseB, today.AddDays(-350), today.AddDays(10), s.RoomB, s.RoomC);

            // 企业 A：1 笔逾期、1 笔部分付款（待交）、1 笔已收讫
            s.SegOverdue = Data.NewSegment(s.ContractA, today.AddDays(-80), today.AddDays(-50), today.AddDays(-10), 30000m, "第一季度租金");
            s.SegPartial = Data.NewSegment(s.ContractA, today.AddDays(-49), today.AddDays(30), today.AddDays(5), 20000m, null);
            AppServices.Payments.Add(s.SegPartial, today.AddDays(-2), 5000m, "首笔款", false);
            s.SegPaid = Data.NewSegment(s.ContractA, today.AddDays(31), today.AddDays(120), today.AddDays(100), 15000m, null);
            AppServices.Payments.Add(s.SegPaid, today.AddDays(-1), 15000m, "全额收款", false);

            // 企业 B：合同 10 天后到期，1 笔待交租金
            s.SegUpcoming = Data.NewSegment(s.ContractB, today.AddDays(-30), today.AddDays(10), today.AddDays(5), 12000m, null);

            s.Visit = Data.NewVisit(s.EnterpriseA, today.AddDays(-3), "上门走访，了解经营情况，企业反映订单充足。");
            return s;
        }

        /// <summary>打开主窗体；通过私有标记跳过启动时的“提醒中心”模态弹窗，避免测试被阻塞。</summary>
        private static MainForm OpenMainForTest()
        {
            var f = new MainForm();
            var flag = typeof(MainForm).GetField("_reminderShownOnce", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(flag);
            flag.SetValue(f, true);
            f.Show();
            Pump(250);
            return f;
        }

        private static void SelectEnterpriseRow(MainForm f, long enterpriseId)
        {
            var grid = Field<DataGridView>(f, "_gridEnterprise");
            DataGridViewRow target = null;
            foreach (DataGridViewRow r in grid.Rows)
            {
                var e = r.Tag as Enterprise;
                if (e != null && e.Id == enterpriseId) { target = r; break; }
            }
            Assert.True(target != null, "企业列表里找不到 Id=" + enterpriseId);
            grid.ClearSelection();
            grid.CurrentCell = target.Cells[0];
            target.Selected = true;
            Pump(220);
        }

        private static void OpenCloseAndAssert(string label, Form form, string expectedTitle, int pumpMs = 200)
        {
            form.Show();
            Pump(pumpMs);
            try
            {
                Assert.True(form.Visible, label + " 未能显示");
                Assert.Equal(expectedTitle, form.Text);
                Assert.True(form.Controls.Count > 0, label + " 没有任何子控件");
            }
            finally
            {
                form.Close();
                form.Dispose();
            }
        }

        private static Form NewNestedForm(Type outer, string nestedName, params object[] args)
        {
            var t = outer.GetNestedType(nestedName, BindingFlags.NonPublic);
            Assert.True(t != null, "找不到嵌套窗体类型 " + nestedName);
            return (Form)Activator.CreateInstance(t,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null);
        }

        // ==================================================================
        // 主窗体
        // ==================================================================

        [Fact]
        public void MainForm_loads_seeded_data_into_grids_and_status_bar()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    using (var f = OpenMainForTest())
                    {
                        try
                        {
                            Assert.Equal("企业台账管理系统", f.Text);
                            var gridEnt = Field<DataGridView>(f, "_gridEnterprise");
                            Assert.Equal(2, gridEnt.Rows.Count);
                            Assert.Equal("共 2 家", Field<Label>(f, "_lblEntCount").Text);
                            Assert.Equal("共 2 家企业", Field<ToolStripStatusLabel>(f, "_slEnt").Text);
                            Assert.Equal("逾期 1 笔", Field<ToolStripStatusLabel>(f, "_slOverdue").Text);
                            Assert.Equal("待交 2 笔", Field<ToolStripStatusLabel>(f, "_slPending").Text);
                            Assert.Equal("合同将到期 1 份", Field<ToolStripStatusLabel>(f, "_slExpiring").Text);
                            Assert.Contains("提醒", Field<Button>(f, "_btnReminder").Text);

                            // 企业 A：合同 1 份、租金段 3 个（逾期 / 部分付款 / 已收讫）、走访 1 条、特别需求显示
                            SelectEnterpriseRow(f, s.EnterpriseA);
                            Assert.Equal("华东精密机械有限公司", Field<Label>(f, "_lblEntName").Text);
                            Assert.Contains("200KVA", Field<TextBox>(f, "_txtNeeds").Text);
                            Assert.Equal(1, Field<DataGridView>(f, "_gridContracts").Rows.Count);
                            Assert.Equal(3, Field<DataGridView>(f, "_gridSegments").Rows.Count);
                            Assert.Equal(1, Field<DataGridView>(f, "_gridVisits").Rows.Count);

                            // 企业 B：合同 1 份、租金段 1 个、无走访
                            SelectEnterpriseRow(f, s.EnterpriseB);
                            Assert.Equal("新锐科技有限公司", Field<Label>(f, "_lblEntName").Text);
                            Assert.Equal(1, Field<DataGridView>(f, "_gridContracts").Rows.Count);
                            Assert.Equal(1, Field<DataGridView>(f, "_gridSegments").Rows.Count);
                            Assert.Equal(0, Field<DataGridView>(f, "_gridVisits").Rows.Count);
                        }
                        finally
                        {
                            f.Close();
                        }
                    }
                });
            }
        }

        [Fact]
        public void MainForm_search_and_filter_keep_row_counts_consistent()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    using (var f = OpenMainForTest())
                    {
                        try
                        {
                            var gridEnt = Field<DataGridView>(f, "_gridEnterprise");
                            var txtSearch = Field<TextBox>(f, "_txtSearch");
                            var cboFilter = Field<ComboBox>(f, "_cboFilter");
                            Assert.Equal(2, gridEnt.Rows.Count);

                            // 关键字搜索：按企业名称模糊匹配
                            txtSearch.Text = "华东";
                            Pump(200);
                            Assert.Equal(1, gridEnt.Rows.Count);
                            Assert.Equal("共 1 家（共 2 家）", Field<Label>(f, "_lblEntCount").Text);

                            // 关键字也能匹配房号
                            txtSearch.Text = "103";
                            Pump(200);
                            Assert.Equal(1, gridEnt.Rows.Count);

                            // 无结果
                            txtSearch.Text = "不存在的企业";
                            Pump(200);
                            Assert.Equal(0, gridEnt.Rows.Count);

                            // 清空搜索恢复全部
                            txtSearch.Text = "";
                            Pump(200);
                            Assert.Equal(2, gridEnt.Rows.Count);

                            // 状态筛选：有逾期 → 只有企业 A
                            cboFilter.SelectedIndex = 1;
                            Pump(200);
                            Assert.Equal(1, gridEnt.Rows.Count);

                            // 合同将到期 → 只有企业 B
                            cboFilter.SelectedIndex = 3;
                            Pump(200);
                            Assert.Equal(1, gridEnt.Rows.Count);

                            // 恢复全部
                            cboFilter.SelectedIndex = 0;
                            Pump(200);
                            Assert.Equal(2, gridEnt.Rows.Count);
                        }
                        finally
                        {
                            f.Close();
                        }
                    }
                });
            }
        }

        [Fact]
        public void MainForm_switching_contract_reloads_rent_segments_of_that_contract()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                var today = DateTime.Today;
                long roomD = Data.NewRoom(s.FloorId, "104");
                long contractC = Data.NewContract(s.EnterpriseA, today.AddDays(-60), today.AddDays(300), roomD);
                long segC = Data.NewSegment(contractC, today.AddDays(-60), today.AddDays(20), today.AddDays(15), 7777m, "第二份合同租金");

                RunSta(delegate()
                {
                    using (var f = OpenMainForTest())
                    {
                        try
                        {
                            // 先选 B 再回 A，确保经过一次真正的 CurrentCellChanged 切换
                            SelectEnterpriseRow(f, s.EnterpriseB);
                            Assert.Equal("新锐科技有限公司", Field<Label>(f, "_lblEntName").Text);

                            SelectEnterpriseRow(f, s.EnterpriseA);
                            Assert.Equal("华东精密机械有限公司", Field<Label>(f, "_lblEntName").Text);
                            var gridContracts = Field<DataGridView>(f, "_gridContracts");
                            var gridSegments = Field<DataGridView>(f, "_gridSegments");
                            Assert.Equal(2, gridContracts.Rows.Count);

                            DataGridViewRow rowA = null, rowC = null;
                            foreach (DataGridViewRow r in gridContracts.Rows)
                            {
                                var c = r.Tag as Contract;
                                if (c == null) continue;
                                if (c.Id == s.ContractA) rowA = r;
                                if (c.Id == contractC) rowC = r;
                            }
                            Assert.True(rowA != null && rowC != null, "合同列表应包含该企业的两份合同");

                            // 选中第一份合同 → 只显示它自己的 3 个租金段
                            gridContracts.ClearSelection();
                            gridContracts.CurrentCell = rowA.Cells[0];
                            Pump(250);
                            Assert.Equal(3, gridSegments.Rows.Count);
                            foreach (DataGridViewRow r in gridSegments.Rows)
                            {
                                var seg = r.Tag as RentSegment;
                                Assert.True(seg != null && seg.ContractId == s.ContractA, "租金段应属于被选中的合同 A");
                            }

                            // 切换到第二份合同 → 租金段随之切换为新合同的 1 个租金段
                            gridContracts.CurrentCell = rowC.Cells[0];
                            Pump(250);
                            Assert.Equal(1, gridSegments.Rows.Count);
                            var shown = gridSegments.Rows[0].Tag as RentSegment;
                            Assert.True(shown != null, "租金段行应带 RentSegment 标签");
                            Assert.Equal(segC, shown.Id);
                            Assert.Equal(contractC, shown.ContractId);
                            Assert.Equal(7777m, shown.AmountDue);
                            // 合同切换后，收款 / 删除等操作按钮的状态也应刷新（不抛异常，且“删除租金段”因未选中而禁用或可用均可）
                            Assert.NotNull(Field<Button>(f, "_btnAddSegment"));
                        }
                        finally
                        {
                            f.Close();
                        }
                    }
                });
            }
        }

        [Fact]
        public void MainForm_special_needs_auto_save_persists_immediately()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    using (var f = OpenMainForTest())
                    {
                        try
                        {
                            SelectEnterpriseRow(f, s.EnterpriseA);
                            var txt = Field<TextBox>(f, "_txtNeeds");
                            Assert.Equal("需要 200KVA 电力增容；\r\n配合消防验收", txt.Text);

                            txt.Text = "新的特别需求：屋顶广告位一块";
                            var save = typeof(MainForm).GetMethod("SaveNeedsIfChanged", BindingFlags.Instance | BindingFlags.NonPublic);
                            Assert.NotNull(save);
                            bool ok = (bool)save.Invoke(f, null);
                            Assert.True(ok, "特别需求自动保存返回了失败");
                            Assert.Equal("新的特别需求：屋顶广告位一块", AppServices.Enterprises.GetById(s.EnterpriseA).SpecialNeeds);
                        }
                        finally
                        {
                            f.Close();
                        }
                    }
                });
            }
        }

        // ==================================================================
        // 编辑对话框
        // ==================================================================

        [Fact]
        public void Enterprise_and_contract_dialogs_open_for_new_and_existing_records()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    OpenCloseAndAssert("新增企业", new EnterpriseEditForm(0), "新增企业");
                    OpenCloseAndAssert("编辑企业", new EnterpriseEditForm(s.EnterpriseA), "编辑企业");
                    OpenCloseAndAssert("新增合同", new ContractEditForm(s.EnterpriseA, 0), "新增合同");
                    OpenCloseAndAssert("编辑合同", new ContractEditForm(s.EnterpriseA, s.ContractA), "编辑合同");
                    OpenCloseAndAssert("新增租金段", new RentSegmentEditForm(s.ContractA, 0), "新增租金段");
                    OpenCloseAndAssert("编辑租金段", new RentSegmentEditForm(s.ContractA, s.SegPartial), "编辑租金段");
                    OpenCloseAndAssert("新增走访记录", new VisitRecordEditForm(s.EnterpriseA, 0), "新增走访记录");
                    OpenCloseAndAssert("编辑走访记录", new VisitRecordEditForm(s.EnterpriseA, s.Visit), "编辑走访记录");
                });
            }
        }

        [Fact]
        public void Payment_and_reminder_forms_open_with_seeded_data()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    using (var pm = new PaymentManageForm(s.SegPartial))
                    {
                        pm.Show();
                        Pump(220);
                        try
                        {
                            Assert.Equal("收款记录", pm.Text);
                            var grids = FindControls<DataGridView>(pm);
                            Assert.True(grids.Count >= 1, "收款记录窗体应包含收款列表");
                            Assert.True(grids[0].Rows.Count >= 1, "部分付款的租金段应有 1 条收款记录");
                        }
                        finally { pm.Close(); }
                    }

                    var bundle = AppServices.Reminders.Build();
                    long jumped = 0;
                    using (var rf = new ReminderForm(bundle, delegate(long eid) { jumped = eid; }))
                    {
                        rf.Show();
                        Pump(200);
                        try
                        {
                            Assert.Equal("提醒中心", rf.Text);
                        }
                        finally { rf.Close(); }
                    }
                    Assert.Equal(0, jumped);
                });
            }
        }

        [Fact]
        public void Management_and_utility_dialogs_open_without_exception()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    OpenCloseAndAssert("楼层管理", new FloorManageForm(), "楼层管理");
                    OpenCloseAndAssert("房号管理", new RoomManageForm(), "房号管理");
                    OpenCloseAndAssert("费用汇总", new SummaryForm(), "费用汇总 / 年度收租");
                    OpenCloseAndAssert("备份管理", new BackupForm(), "备份管理");
                    OpenCloseAndAssert("系统设置", new SettingsForm(), "系统设置");
                });
            }
        }

        [Fact]
        public void Nested_edit_dialogs_open_for_new_and_existing_records()
        {
            using (var ledger = new TempLedger())
            {
                var s = SeedUiData();
                RunSta(delegate()
                {
                    var floor = AppServices.Floors.GetById(s.FloorId);
                    var room = AppServices.Rooms.GetById(s.RoomA);
                    var seg = AppServices.Segments.GetById(s.SegPartial);
                    var payment = AppServices.Payments.GetBySegment(s.SegPartial)[0];
                    Func<Payment, bool> onSave = delegate(Payment p) { return true; };

                    OpenCloseAndAssert("新增楼层", NewNestedForm(typeof(FloorManageForm), "FloorEditForm", new object[] { null }), "新增楼层");
                    OpenCloseAndAssert("编辑楼层", NewNestedForm(typeof(FloorManageForm), "FloorEditForm", new object[] { floor }), "编辑楼层");
                    OpenCloseAndAssert("新增房号", NewNestedForm(typeof(RoomManageForm), "RoomEditForm", new object[] { null, s.FloorId }), "新增房号");
                    OpenCloseAndAssert("编辑房号", NewNestedForm(typeof(RoomManageForm), "RoomEditForm", new object[] { room, s.FloorId }), "编辑房号");
                    OpenCloseAndAssert("新增收款", NewNestedForm(typeof(PaymentManageForm), "PaymentEditForm", new object[] { seg, null, onSave }), "新增收款");
                    OpenCloseAndAssert("编辑收款", NewNestedForm(typeof(PaymentManageForm), "PaymentEditForm", new object[] { seg, payment, onSave }), "编辑收款");
                });
            }
        }

        private static List<T> FindControls<T>(Control root) where T : Control
        {
            var result = new List<T>();
            foreach (Control c in root.Controls)
            {
                var hit = c as T;
                if (hit != null) result.Add(hit);
                result.AddRange(FindControls<T>(c));
            }
            return result;
        }
    }
}
