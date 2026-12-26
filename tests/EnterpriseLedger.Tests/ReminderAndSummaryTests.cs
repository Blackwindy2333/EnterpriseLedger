using System;
using System.Linq;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>提醒中心与年度汇总的集成测试：依赖数据库相对“今天”构造数据，验证打开即重算。</summary>
    public class ReminderAndSummaryTests
    {
        [Fact]
        public void Reminders_cover_overdue_partial_due_soon_and_contract_status_and_recompute_after_payment()
        {
            using (var t = new TempLedger())
            {
                DateTime today = DateTime.Today;
                long e = Data.NewEnterprise("提醒测试企业");
                long cid = Data.NewContract(e, today.AddDays(-200), today.AddDays(90));

                long sOverdue = Data.NewSegment(cid, today.AddDays(-90), today.AddDays(-61), today.AddDays(-10), 1000m);      // 逾期未付（红）
                long sPartialOverdue = Data.NewSegment(cid, today.AddDays(-60), today.AddDays(-31), today.AddDays(-5), 1000m); // 部分付款且逾期（红）
                long sDueSoon = Data.NewSegment(cid, today.AddDays(-30), today.AddDays(-2), today.AddDays(5), 1000m);          // 即将到期未付（黄）
                long sDueToday = Data.NewSegment(cid, today.AddDays(-1), today.AddDays(29), today, 1000m);                      // 今天到期（黄）
                long sSettled = Data.NewSegment(cid, today.AddDays(-120), today.AddDays(-91), today.AddDays(-2), 1000m);       // 已收讫（不提醒）
                long sFarUnpaid = Data.NewSegment(cid, today.AddDays(30), today.AddDays(60), today.AddDays(50), 1000m);        // 未到期（不提醒）
                long sPartialFar = Data.NewSegment(cid, today.AddDays(61), today.AddDays(89), today.AddDays(100), 1000m);      // 部分付款（始终红）

                AppServices.Payments.Add(sPartialOverdue, today.AddDays(-4), 300m, "部分", false);
                AppServices.Payments.Add(sSettled, today.AddDays(-3), 1000m, "结清", false);
                AppServices.Payments.Add(sPartialFar, today.AddDays(-1), 200m, "部分", false);

                long e2 = Data.NewEnterprise("合同已到期企业");
                long cExpired = Data.NewContract(e2, today.AddDays(-200), today.AddDays(-1));
                long e3 = Data.NewEnterprise("合同即将到期企业");
                long cExpiring = Data.NewContract(e3, today.AddDays(-200), today.AddDays(10));
                long e4 = Data.NewEnterprise("合同正常企业");
                Data.NewContract(e4, today.AddDays(-200), today.AddDays(31));

                ReminderBundle bundle = AppServices.Reminders.Build();

                // 5 条租金提醒（逾期、部分付款逾期、即将到期、今天到期、远期部分付款）；已收讫与远期未付不入列
                Assert.Equal(5, bundle.RentReminders.Count);
                Assert.DoesNotContain(bundle.RentReminders, r => r.SegmentId == sSettled);
                Assert.DoesNotContain(bundle.RentReminders, r => r.SegmentId == sFarUnpaid);

                var rOverdue = bundle.RentReminders.Single(r => r.SegmentId == sOverdue);
                Assert.Equal("租金逾期", rOverdue.Title);
                Assert.True(rOverdue.IsAlert);
                Assert.Equal(-10, rOverdue.Days);
                Assert.Equal(today.AddDays(-10), rOverdue.TargetDate);
                Assert.Contains("已逾期 10 天", rOverdue.Detail);
                Assert.Equal("提醒测试企业", rOverdue.EnterpriseName);
                Assert.Equal("HT-TEST-001", rOverdue.ContractNo);

                var rPartialOverdue = bundle.RentReminders.Single(r => r.SegmentId == sPartialOverdue);
                Assert.Equal("租金逾期", rPartialOverdue.Title);
                Assert.True(rPartialOverdue.IsAlert);
                Assert.Equal(-5, rPartialOverdue.Days);
                Assert.Contains("部分付款", rPartialOverdue.Detail);
                Assert.Contains("逾期 5 天", rPartialOverdue.Detail);
                Assert.Contains("700.00", rPartialOverdue.Detail);

                var rDueSoon = bundle.RentReminders.Single(r => r.SegmentId == sDueSoon);
                Assert.Equal("租金待交", rDueSoon.Title);
                Assert.False(rDueSoon.IsAlert);
                Assert.Equal(5, rDueSoon.Days);
                Assert.Contains("还有 5 天", rDueSoon.Detail);

                var rDueToday = bundle.RentReminders.Single(r => r.SegmentId == sDueToday);
                Assert.Equal("租金待交", rDueToday.Title);
                Assert.False(rDueToday.IsAlert);
                Assert.Equal(0, rDueToday.Days);
                Assert.Contains("今天到期", rDueToday.Detail);

                var rPartialFar = bundle.RentReminders.Single(r => r.SegmentId == sPartialFar);
                Assert.Equal("租金部分付款", rPartialFar.Title);
                Assert.True(rPartialFar.IsAlert);
                Assert.Equal(100, rPartialFar.Days);
                Assert.Contains("部分付款", rPartialFar.Detail);
                Assert.Contains("800.00", rPartialFar.Detail);

                // 合同提醒：2 条（已过期红 + 即将到期黄）；正常合同不提醒
                Assert.Equal(2, bundle.ContractReminders.Count);
                var cRed = bundle.ContractReminders.Single(r => r.ContractId == cExpired);
                Assert.Equal("合同已过期", cRed.Title);
                Assert.True(cRed.IsAlert);
                Assert.Equal(-1, cRed.Days);
                Assert.Contains("已过期 1 天", cRed.Detail);
                var cYellow = bundle.ContractReminders.Single(r => r.ContractId == cExpiring);
                Assert.Equal("合同即将到期", cYellow.Title);
                Assert.False(cYellow.IsAlert);
                Assert.Equal(10, cYellow.Days);
                Assert.Contains("还有 10 天到期", cYellow.Detail);

                // 需立即处理（红色）计数 = 3 条租金 + 1 条合同
                Assert.Equal(4, bundle.AlertCount);
                Assert.Equal(7, bundle.TotalCount);
                Assert.Equal(3, bundle.RentReminders.Count(r => r.IsAlert));
                Assert.Equal(1, bundle.ContractReminders.Count(r => r.IsAlert));

                // 排序：红色需立即处理的排在最前；同色按剩余天数升序（越紧急越靠前）
                var rentAlerts = bundle.RentReminders.Where(r => r.IsAlert).Select(r => r.SegmentId).ToList();
                Assert.Equal(new[] { sOverdue, sPartialOverdue, sPartialFar }, rentAlerts);
                Assert.True(bundle.RentReminders.Take(3).All(r => r.IsAlert));
                Assert.True(bundle.ContractReminders[0].IsAlert);

                // 打开即算、不保存已读：交清“即将到期”的租金后重算，该条不再提醒
                AppServices.Payments.Add(sDueSoon, today, 1000m, "到期前付清", false);
                ReminderBundle afterPay = AppServices.Reminders.Build();
                Assert.Equal(4, afterPay.RentReminders.Count);
                Assert.DoesNotContain(afterPay.RentReminders, r => r.SegmentId == sDueSoon);
                Assert.Equal(4, afterPay.AlertCount); // 3 条红色租金提醒 + 1 条合同已过期

                // 收款记录删除后重算，该条提醒重新出现
                long paidId = AppServices.Payments.GetBySegment(sDueSoon).Single().Id;
                AppServices.Payments.Delete(paidId);
                ReminderBundle afterDelete = AppServices.Reminders.Build();
                Assert.Equal(5, afterDelete.RentReminders.Count);
                Assert.Contains(afterDelete.RentReminders, r => r.SegmentId == sDueSoon && r.Title == "租金待交");
            }
        }

        [Fact]
        public void Reminders_respect_advance_days_setting()
        {
            using (var t = new TempLedger())
            {
                DateTime today = DateTime.Today;
                long e = Data.NewEnterprise("提前天数企业");
                long cid = Data.NewContract(e, today.AddDays(-10), today.AddDays(100));
                Data.NewSegment(cid, today, today.AddDays(30), today.AddDays(45), 1000m);

                // 默认 30 天：45 天后的交租日不提醒
                Assert.DoesNotContain(AppServices.Reminders.Build().RentReminders, r => r.ContractId == cid);

                AppServices.Settings.Save(new AppSettings { MaxAutoBackupCount = 10, LogMaxTotalBytes = 33554432L, RemindAdvanceDays = 60 });
                var bundle = AppServices.Reminders.Build();
                var rr = bundle.RentReminders.Single(x => x.ContractId == cid);
                Assert.Equal(45, rr.Days);
                Assert.False(rr.IsAlert);
                Assert.Contains("还有 45 天到期", rr.Detail);
            }
        }

        [Fact]
        public void Yearly_summary_groups_payments_by_pay_date_year_and_sums_floor_areas_with_decimal()
        {
            using (var t = new TempLedger())
            {
                Data.NewFloor("一楼", 300.33m, 99.67m, 1);
                Data.NewFloor("二楼", 100.10m, 49.90m, 2);

                long e = Data.NewEnterprise("年度汇总企业");
                long cid = Data.NewContract(e, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31));
                long s1 = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 6, 30), new DateTime(2025, 1, 10), 6000m);
                long s2 = Data.NewSegment(cid, new DateTime(2025, 7, 1), new DateTime(2025, 12, 31), new DateTime(2025, 7, 10), 3000m);
                long s3 = Data.NewSegment(cid, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), new DateTime(2026, 1, 10), 6000m);

                // 2025 年度的收款：只有 2025-06-01 这一笔 6000
                AppServices.Payments.Add(s1, new DateTime(2025, 6, 1), 6000m, "2025 年收款", false);
                // 2026 年度：6000（2026 年租金段） + 3000（2025 年租金段、但收款日期在 2026 年）
                AppServices.Payments.Add(s3, new DateTime(2026, 6, 1), 6000m, null, false);
                AppServices.Payments.Add(s2, new DateTime(2026, 1, 10), 3000m, "跨年收款", false);

                var y2025 = AppServices.Summary.Build(2025);
                Assert.Equal(2025, y2025.Year);
                Assert.Equal(6000m, y2025.YearRentTotal);
                Assert.Equal(1, y2025.YearPaymentCount);
                Assert.Equal(2, y2025.Floors.Count);
                Assert.Equal(9000m, AppServices.Summary.Build(2026).YearRentTotal);
                Assert.Equal(2, AppServices.Summary.Build(2026).YearPaymentCount);
                Assert.Equal(0m, AppServices.Summary.Build(2027).YearRentTotal);
                Assert.Equal(0, AppServices.Summary.Build(2027).YearPaymentCount);

                // 楼层面积：decimal 累加，不用 SQL SUM（浮点）
                var f1 = y2025.Floors.Single(f => f.FloorName == "一楼");
                Assert.Equal(300.33m, f1.RentedArea);
                Assert.Equal(99.67m, f1.VacantArea);
                Assert.Equal(400.00m, f1.TotalArea);
                Assert.Equal(0.750825m, f1.OccupancyRate);
                var f2 = y2025.Floors.Single(f => f.FloorName == "二楼");
                Assert.Equal(100.10m, f2.RentedArea);
                Assert.Equal(49.90m, f2.VacantArea);
                Assert.Equal(100.10m / 150m, f2.OccupancyRate);

                var total = y2025.BuildingTotal;
                Assert.Equal("全楼合计", total.FloorName);
                Assert.Equal(400.43m, total.RentedArea);
                Assert.Equal(149.57m, total.VacantArea);
                Assert.Equal(550.00m, total.TotalArea);
                Assert.Equal(400.43m / 550m, total.OccupancyRate);

                // 修改楼层面积后，历史年度汇总的面积部分随之变化（汇总实时计算，不落库）
                var floor1 = AppServices.Floors.GetAll().Single(f => f.Name == "一楼");
                floor1.VacantArea = 199.67m;
                AppServices.Floors.Save(floor1);
                Assert.Equal(650.00m, AppServices.Summary.Build(2025).BuildingTotal.TotalArea); // 500.00 + 二楼 150.00
                Assert.Equal(0.60066m, AppServices.Summary.Build(2025).Floors.Single(f => f.FloorName == "一楼").OccupancyRate); // 300.33 / 500.00
            }
        }
    }
}
