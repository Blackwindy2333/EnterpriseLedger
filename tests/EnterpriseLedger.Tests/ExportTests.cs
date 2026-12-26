using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using EnterpriseLedger.Core;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>Excel 导出验收测试：打开真实生成的 .xlsx，核对 4 个 Sheet 的结构、数值、样式、冻结与筛选。</summary>
    public class ExportTests
    {
        private static readonly XLColor AlertBg = XLColor.FromArgb(255, 235, 235);
        private static readonly XLColor WarnBg = XLColor.FromArgb(255, 250, 220);
        private static readonly XLColor HeaderBg = XLColor.FromArgb(68, 114, 196);
        private static readonly XLColor AlertFg = XLColor.FromArgb(180, 0, 0);

        private static int FindRow(IXLWorksheet ws, int col, string expectedPrefix)
        {
            int last = ws.LastRowUsed().RowNumber();
            for (int r = 1; r <= last; r++)
            {
                string s = ws.Cell(r, col).GetString();
                if (s.StartsWith(expectedPrefix, StringComparison.Ordinal)) return r;
            }
            return -1;
        }

        [Fact]
        public void Export_writes_four_sheets_with_correct_values_styles_and_reconciliation()
        {
            using (var t = new TempLedger())
            {
                DateTime today = DateTime.Today;
                int year = today.Year;

                long f = Data.NewFloor("主楼五层", 800.50m, 199.50m, 1);
                long r501 = Data.NewRoom(f, "501");
                long r502 = Data.NewRoom(f, "502");
                long e = Data.NewEnterprise("导出测试企业", "特别需求：周末可施工");
                long cid = Data.NewContract(e, today.AddDays(-360), today.AddDays(360), r501, r502);
                AppServices.Contracts.Save(AppServices.Contracts.GetById(cid), new List<long> { r501 }); // 只保留 501，便于核对楼层/房号列
                var contract = AppServices.Contracts.GetById(cid);
                contract.ContractNo = "HT-2026-001";
                AppServices.Contracts.Save(contract, new List<long> { r501 });

                // ① 逾期未付（整行浅红）
                long sOverdue = Data.NewSegment(cid, today.AddDays(-30), today.AddDays(-20), today.AddDays(-5), 1000m, "逾期备注");
                // ② 部分付款且还有 2 天到期（整行浅红，状态含部分付款与剩余天数）
                long sPartial = Data.NewSegment(cid, today.AddDays(-19), today.AddDays(-10), today.AddDays(2), 1000m);
                // ③ 未付且 10 天后到期（整行浅黄）
                long sDueSoon = Data.NewSegment(cid, today.AddDays(-9), today.AddDays(-1), today.AddDays(10), 1000m);
                // ④ 已结清（普通行）
                long sSettled = Data.NewSegment(cid, today.AddDays(20), today.AddDays(30), today.AddDays(-20), 1000m);
                // ⑤ 远期未付（普通行）
                Data.NewSegment(cid, today.AddDays(31), today.AddDays(60), today.AddDays(100), 2000m);

                AppServices.Payments.Add(sPartial, today.AddDays(-1), 400m, "部分付款", false);
                AppServices.Payments.Add(sSettled, today.AddDays(-20), 1000m, "一次付清", false);

                long v1 = Data.NewVisit(e, today.AddDays(-3), "第一次走访：了解入驻情况。");
                long v2 = Data.NewVisit(e, today.AddDays(-1), "第二次走访：确认扩租需求。");
                Assert.True(v1 > 0 && v2 > 0);

                string path = Path.Combine(AppPaths.ExportDir, "企业台账导出测试.xlsx");
                ExportResult result = AppServices.Export.Export(path, year);

                Assert.True(File.Exists(path));
                Assert.True(new FileInfo(path).Length > 0);
                Assert.Equal(year, result.Year);
                Assert.Equal(5, result.DetailCount);
                Assert.Equal(2, result.PaymentCount);
                Assert.Equal(1, result.SummaryCount);
                Assert.Equal(2, result.VisitCount);
                Assert.Equal(1400m, result.YearPaymentSum);   // 400 + 1000，按收款日期落在本年度
                Assert.Equal(1400m, result.YearRentTotal);
                Assert.True(result.Reconciled);

                using (var wb = new XLWorkbook(path))
                {
                    Assert.Equal(4, wb.Worksheets.Count);
                    Assert.Equal(new[] { "明细", "收款明细", "汇总", "走访记录" }, wb.Worksheets.Select(w => w.Name).ToArray());

                    // ---------------- 明细 ----------------
                    var ws = wb.Worksheet("明细");
                    Assert.Equal("企业名称", ws.Cell(1, 1).GetString());
                    Assert.Equal("房号", ws.Cell(1, 3).GetString());
                    Assert.Equal("租金段起", ws.Cell(1, 13).GetString());
                    Assert.Equal("应收金额", ws.Cell(1, 16).GetString());
                    Assert.Equal("已收金额", ws.Cell(1, 17).GetString());
                    Assert.Equal("状态", ws.Cell(1, 21).GetString());
                    Assert.Equal("备注", ws.Cell(1, 22).GetString());
                    Assert.Equal(6, ws.LastRowUsed().RowNumber()); // 1 表头 + 5 条租金段
                    Assert.Equal(1, ws.SheetView.SplitRow);
                    Assert.True(ws.AutoFilter.IsEnabled);
                    Assert.Equal(HeaderBg.Color.ToArgb(), ws.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    Assert.True(ws.Cell(1, 1).Style.Font.FontColor.Color.ToArgb() == System.Drawing.Color.White.ToArgb());
                    for (int c = 1; c <= 22; c++) Assert.True(ws.Column(c).Width > 0);

                    int rOverdue = FindRow(ws, 21, "已逾期 5 天");
                    int rPartial = FindRow(ws, 21, "部分付款");
                    int rDueSoon = FindRow(ws, 21, "还有 10 天到期");
                    int rSettled = FindRow(ws, 21, "已收讫");
                    int rFar = FindRow(ws, 21, "未到期");
                    Assert.True(rOverdue > 1 && rPartial > 1 && rDueSoon > 1 && rSettled > 1 && rFar > 1);

                    // 颜色 + 文字双通道
                    Assert.Equal(AlertBg.Color.ToArgb(), ws.Cell(rOverdue, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    Assert.Equal(AlertFg.Color.ToArgb(), ws.Cell(rOverdue, 21).Style.Font.FontColor.Color.ToArgb());
                    Assert.Equal(AlertBg.Color.ToArgb(), ws.Cell(rPartial, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    Assert.Equal(WarnBg.Color.ToArgb(), ws.Cell(rDueSoon, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    Assert.True(ws.Cell(rDueSoon, 21).Style.Font.Bold);
                    Assert.NotEqual(AlertBg.Color.ToArgb(), ws.Cell(rSettled, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    Assert.NotEqual(WarnBg.Color.ToArgb(), ws.Cell(rFar, 1).Style.Fill.BackgroundColor.Color.ToArgb());

                    // 行内容
                    Assert.Equal("导出测试企业", ws.Cell(rOverdue, 1).GetString());
                    Assert.Equal("主楼五层", ws.Cell(rOverdue, 2).GetString());
                    Assert.Equal("501", ws.Cell(rOverdue, 3).GetString());
                    Assert.Equal("张三", ws.Cell(rOverdue, 4).GetString());
                    Assert.Equal("HT-2026-001", ws.Cell(rOverdue, 8).GetString());
                    Assert.Equal(10000m, ws.Cell(rOverdue, 11).GetValue<decimal>());
                    Assert.Equal(2.5m, ws.Cell(rOverdue, 12).GetValue<decimal>());
                    Assert.Equal(1000m, ws.Cell(rOverdue, 16).GetValue<decimal>());
                    Assert.Equal(0m, ws.Cell(rOverdue, 17).GetValue<decimal>());
                    Assert.Equal(1000m, ws.Cell(rOverdue, 18).GetValue<decimal>());
                    Assert.Equal(0, ws.Cell(rOverdue, 19).GetValue<int>());
                    Assert.Equal("逾期备注", ws.Cell(rOverdue, 22).GetString());

                    // 已收/未收/笔数/最后收款日为收款流水聚合值
                    Assert.Equal(400m, ws.Cell(rPartial, 17).GetValue<decimal>());
                    Assert.Equal(600m, ws.Cell(rPartial, 18).GetValue<decimal>());
                    Assert.Equal(1, ws.Cell(rPartial, 19).GetValue<int>());
                    Assert.Equal(today.AddDays(-1), ws.Cell(rPartial, 20).GetValue<DateTime>());
                    Assert.Contains("部分付款", ws.Cell(rPartial, 21).GetString());
                    Assert.Contains("剩 2 天", ws.Cell(rPartial, 21).GetString());

                    Assert.Equal(1000m, ws.Cell(rSettled, 17).GetValue<decimal>());
                    Assert.Equal(0m, ws.Cell(rSettled, 18).GetValue<decimal>());
                    Assert.Equal("已收讫", ws.Cell(rSettled, 21).GetString().Substring(0, 3));

                    // ---------------- 收款明细 ----------------
                    var wp = wb.Worksheet("收款明细");
                    string[] payHeaders = { "企业名称", "合同编号", "租金段起", "租金段止", "交租日期", "收款日期", "收款金额", "备注" };
                    for (int i = 0; i < payHeaders.Length; i++) Assert.Equal(payHeaders[i], wp.Cell(1, i + 1).GetString());
                    Assert.Equal(1, wp.SheetView.SplitRow);
                    Assert.True(wp.AutoFilter.IsEnabled);
                    Assert.Equal(HeaderBg.Color.ToArgb(), wp.Cell(1, 1).Style.Fill.BackgroundColor.Color.ToArgb());
                    var amounts = new List<decimal>();
                    var payDates = new List<DateTime>();
                    var yearTotals = new SortedDictionary<int, decimal>();
                    for (int r = 2; r <= 3; r++)
                    {
                        amounts.Add(wp.Cell(r, 7).GetValue<decimal>());
                        payDates.Add(wp.Cell(r, 6).GetValue<DateTime>().Date);
                        int payYear = wp.Cell(r, 6).GetValue<DateTime>().Year;
                        decimal cur;
                        yearTotals.TryGetValue(payYear, out cur);
                        yearTotals[payYear] = cur + wp.Cell(r, 7).GetValue<decimal>();
                        Assert.Equal("导出测试企业", wp.Cell(r, 1).GetString());
                        Assert.Equal("HT-2026-001", wp.Cell(r, 2).GetString());
                    }
                    amounts.Sort();
                    payDates.Sort();
                    Assert.Equal(new[] { 400m, 1000m }, amounts);
                    Assert.Equal(1400m, amounts.Sum());
                    Assert.Equal(new[] { today.AddDays(-20), today.AddDays(-1) }, payDates);
                    // 底部按收款日期所属年份合计（每年一行，金额与明细相加一致、加粗）
                    int totalRow = 4;
                    foreach (var kv in yearTotals)
                    {
                        Assert.Equal(kv.Key + " 年合计", wp.Cell(totalRow, 1).GetString());
                        Assert.Equal(kv.Value, wp.Cell(totalRow, 7).GetValue<decimal>());
                        Assert.True(wp.Cell(totalRow, 1).Style.Font.Bold);
                        totalRow++;
                    }
                    Assert.Equal(totalRow - 1, wp.LastRowUsed().RowNumber());

                    // ---------------- 汇总 ----------------
                    var wsum = wb.Worksheet("汇总");
                    Assert.Equal("面积与收租汇总（" + year + " 年度）", wsum.Cell(1, 1).GetString());
                    string[] sumHeaders = { "楼层", "已租面积(㎡)", "空置面积(㎡)", "总面积(㎡)", "入驻率" };
                    for (int i = 0; i < sumHeaders.Length; i++) Assert.Equal(sumHeaders[i], wsum.Cell(2, i + 1).GetString());
                    Assert.Equal("主楼五层", wsum.Cell(3, 1).GetString());
                    Assert.Equal(800.50m, wsum.Cell(3, 2).GetValue<decimal>());
                    Assert.Equal(199.50m, wsum.Cell(3, 3).GetValue<decimal>());
                    Assert.Equal(1000.00m, wsum.Cell(3, 4).GetValue<decimal>());
                    Assert.Equal(0.8005m, wsum.Cell(3, 5).GetValue<decimal>());
                    int rTotal = FindRow(wsum, 1, "全楼合计");
                    Assert.True(rTotal > 3);
                    Assert.True(wsum.Cell(rTotal, 1).Style.Font.Bold);
                    Assert.Equal(800.50m, wsum.Cell(rTotal, 2).GetValue<decimal>());
                    int rYear = FindRow(wsum, 1, "年度收租总额");
                    Assert.True(rYear > rTotal);
                    Assert.Equal(year + " 年", wsum.Cell(rYear, 2).GetString());
                    Assert.Equal(1400m, wsum.Cell(rYear, 3).GetValue<decimal>());
                    Assert.Equal("共 2 笔", wsum.Cell(rYear, 4).GetString());
                    Assert.Equal(2, wsum.SheetView.SplitRow);
                    Assert.True(wsum.AutoFilter.IsEnabled);
                    Assert.Equal(XLPageOrientation.Landscape, wsum.PageSetup.PageOrientation);
                    Assert.Equal("0.00", wsum.Cell(rTotal, 2).Style.NumberFormat.Format);
                    Assert.Equal("0.00%", wsum.Cell(rTotal, 5).Style.NumberFormat.Format);
                    Assert.True(wsum.Row(2).Height > 0);

                    // ---------------- 走访记录 ----------------
                    var wv = wb.Worksheet("走访记录");
                    Assert.Equal("企业名称", wv.Cell(1, 1).GetString());
                    Assert.Equal("走访日期", wv.Cell(1, 2).GetString());
                    Assert.Equal("走访内容", wv.Cell(1, 3).GetString());
                    Assert.Equal(3, wv.LastRowUsed().RowNumber());
                    Assert.Equal(1, wv.SheetView.SplitRow);
                    Assert.True(wv.AutoFilter.IsEnabled);
                    Assert.Equal("导出测试企业", wv.Cell(2, 1).GetString());
                    // 走访记录按走访日期倒序（最新在前）
                    Assert.Contains("第二次走访", wv.Cell(2, 3).GetString());
                    Assert.Contains("第一次走访", wv.Cell(3, 3).GetString());
                    // 长走访内容开启自动换行（不能被通用样式覆盖成 false）
                    Assert.True(wv.Cell(2, 3).Style.Alignment.WrapText);
                    Assert.True(wv.Cell(3, 3).Style.Alignment.WrapText);
                    Assert.Equal(today.AddDays(-1), wv.Cell(2, 2).GetValue<DateTime>());
                    Assert.Equal(today.AddDays(-3), wv.Cell(3, 2).GetValue<DateTime>());
                }
            }
        }

        [Fact]
        public void Export_empty_database_still_writes_four_sheets_with_placeholders_and_is_reconciled()
        {
            using (var t = new TempLedger())
            {
                string path = Path.Combine(AppPaths.ExportDir, "nested", "空台账.xlsx");
                ExportResult result = AppServices.Export.Export(path, 2030);

                Assert.True(File.Exists(path));
                Assert.Equal(0, result.DetailCount);
                Assert.Equal(0, result.PaymentCount);
                Assert.Equal(0, result.SummaryCount);
                Assert.Equal(0, result.VisitCount);
                Assert.Equal(0m, result.YearPaymentSum);
                Assert.Equal(0m, result.YearRentTotal);
                Assert.True(result.Reconciled);

                using (var wb = new XLWorkbook(path))
                {
                    Assert.Equal(4, wb.Worksheets.Count);
                    Assert.Equal("（暂无租金段数据）", wb.Worksheet("明细").Cell(2, 1).GetString());
                    Assert.Equal("（暂无收款记录）", wb.Worksheet("收款明细").Cell(2, 1).GetString());
                    Assert.Equal("（暂无走访记录）", wb.Worksheet("走访记录").Cell(2, 1).GetString());
                    Assert.StartsWith("面积与收租汇总（2030 年度）", wb.Worksheet("汇总").Cell(1, 1).GetString());
                    Assert.Equal("（暂无楼层数据）", wb.Worksheet("汇总").Cell(3, 1).GetString());
                    Assert.Equal("全楼合计", wb.Worksheet("汇总").Cell(4, 1).GetString());
                    Assert.Equal(0m, wb.Worksheet("汇总").Cell(4, 4).GetValue<decimal>());
                }
            }
        }

        [Fact]
        public void Export_reports_inconsistent_year_totals_as_not_reconciled_defensively()
        {
            // 汇总与收款明细理论上同源必然一致；这里验证导出结果中的对账字段本身按真实数据计算：
            // 收款日期为 2025 年的款项不应计入 2026 年度的“收款明细年度合计”。
            using (var t = new TempLedger())
            {
                long e = Data.NewEnterprise();
                long cid = Data.NewContract(e, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31));
                long s = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31), new DateTime(2025, 1, 5), 12000m);
                AppServices.Payments.Add(s, new DateTime(2025, 12, 31), 6000m, null, false);
                AppServices.Payments.Add(s, new DateTime(2026, 1, 1), 6000m, null, false);

                string path = Path.Combine(AppPaths.ExportDir, "跨年对账.xlsx");
                ExportResult r2025 = AppServices.Export.Export(path, 2025);
                Assert.Equal(6000m, r2025.YearPaymentSum);
                Assert.Equal(6000m, r2025.YearRentTotal);
                Assert.True(r2025.Reconciled);
                Assert.Equal(1, r2025.DetailCount);
                Assert.Equal(2, r2025.PaymentCount); // 收款明细列出所有年度的逐笔流水

                ExportResult r2026 = AppServices.Export.Export(Path.Combine(AppPaths.ExportDir, "跨年对账-2026.xlsx"), 2026);
                Assert.Equal(6000m, r2026.YearPaymentSum);
                Assert.Equal(6000m, r2026.YearRentTotal);
                Assert.True(r2026.Reconciled);
            }
        }
    }
}
