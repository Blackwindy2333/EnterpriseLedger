using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    public class ExportResult
    {
        public string FilePath { get; set; }
        public int DetailCount { get; set; }
        public int PaymentCount { get; set; }
        public int SummaryCount { get; set; }
        public int VisitCount { get; set; }
        public decimal YearPaymentSum { get; set; }
        public decimal YearRentTotal { get; set; }
        public bool Reconciled { get; set; }
        public int Year { get; set; }
    }

    /// <summary>
    /// Excel 导出（ClosedXML）：一个 .xlsx 含 4 个 Sheet —— 明细 / 收款明细 / 汇总 / 走访记录。
    /// 关键约定：
    /// - 全部列宽显式设置，绝不调用 AdjustToContents()（规避 Win7 字体枚举权限问题）；
    /// - 明细按租金段一行（已收/未收/笔数/最后收款日为收款流水聚合值），收款明细为逐笔流水；
    /// - 逾期/部分付款整行浅红，待交/即将到期浅黄（颜色 + 文字状态双通道）；表头蓝底白字、冻结首行、自动筛选；
    /// - 导出后做年度对账自检：收款明细按收款日期所在年份合计 vs 汇总年度收租总额，不一致写 Warn 日志。
    /// </summary>
    public class ExcelExportService
    {
        // 配色：逾期红 / 待交黄 / 表头蓝 / 斑马纹灰 / 合计行底色
        private static readonly XLColor AlertBg = XLColor.FromArgb(255, 235, 235);
        private static readonly XLColor AlertFg = XLColor.FromArgb(180, 0, 0);
        private static readonly XLColor WarnBg = XLColor.FromArgb(255, 250, 220);
        private static readonly XLColor WarnFg = XLColor.FromArgb(140, 90, 0);
        private static readonly XLColor HeaderBg = XLColor.FromArgb(68, 114, 196);
        private static readonly XLColor ZebraBg = XLColor.FromArgb(248, 249, 250);
        private static readonly XLColor TotalBg = XLColor.FromArgb(232, 238, 248);
        private static readonly XLColor YearBg = XLColor.FromArgb(232, 245, 232);

        private readonly DbContext _db;

        public ExcelExportService(DbContext db) { _db = db; }

        public ExportResult Export(string filePath, int year)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new BusinessException("请指定导出文件路径。");
            if (filePath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new BusinessException("导出路径包含非法字符，请重新选择。");

            Logger.Info("开始导出 Excel：" + filePath + "，汇总年度=" + year);
            try
            {
                var snapshot = new LedgerQueryService(_db).Load();
                var payments = new PaymentRepository(_db).GetAll();
                var visits = new VisitRecordRepository(_db).GetAll();
                var summary = new SummaryService(_db).Build(year);

                var detail = BuildDetailRows(snapshot);
                var paymentRows = BuildPaymentRows(payments);
                var visitRows = BuildVisitRows(visits);

                string dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                using (var wb = new XLWorkbook())
                {
                    WriteDetailSheet(wb, detail);
                    WritePaymentSheet(wb, paymentRows);
                    WriteSummarySheet(wb, summary, year);
                    WriteVisitSheet(wb, visitRows);
                    wb.SaveAs(filePath);
                }

                // ★ 对账自检：用收款流水明细按收款日期重算年度合计，与汇总的年度收租总额比对
                decimal paySum = 0m;
                int yearCount = 0;
                foreach (var p in payments)
                {
                    if (p.PayDate.Year == year) { paySum += p.Amount; yearCount++; }
                }
                paySum = MoneyHelper.Round2(paySum);
                decimal sumTotal = summary.YearRentTotal;
                bool reconciled = paySum == sumTotal;
                if (!reconciled)
                {
                    Logger.Warn("★ 导出自检不一致！收款明细 " + year + " 年合计 " + paySum.ToString("0.00") + " ≠ 汇总年度总额 " + sumTotal.ToString("0.00"));
                }
                else
                {
                    Logger.Info("导出自检一致：" + year + " 年收款明细合计 = 汇总年度收租总额 = " + paySum.ToString("0.00") + "（" + yearCount + " 笔）");
                }

                var result = new ExportResult
                {
                    FilePath = filePath,
                    Year = year,
                    DetailCount = detail.Count,
                    PaymentCount = paymentRows.Count(x => !x.IsPlaceholder),
                    SummaryCount = summary.Floors.Count,
                    VisitCount = visitRows.Count(x => !x.IsPlaceholder),
                    YearPaymentSum = paySum,
                    YearRentTotal = sumTotal,
                    Reconciled = reconciled
                };
                Logger.Info("导出完成：" + filePath + " | 明细 " + result.DetailCount + " 行 | 收款明细 " + result.PaymentCount + " 行 | 汇总 " +
                            result.SummaryCount + " 行 | 走访 " + result.VisitCount + " 行 | " + year + " 年收款合计 " + paySum.ToString("0.00"));
                return result;
            }
            catch (BusinessException) { throw; }
            catch (Exception ex)
            {
                Logger.Error(ex, "导出 Excel 失败：" + filePath);
                throw new BusinessException("导出 Excel 失败：" + ex.Message + "\r\n请确认文件未被其他程序（如 Excel）打开，且目标目录有写入权限后重试。", ex);
            }
        }

        // =====================================================================
        // 行数据构建
        // =====================================================================

        private static List<DetailRow> BuildDetailRows(LedgerSnapshot snap)
        {
            var rows = new List<DetailRow>();
            foreach (var s in snap.Segments)
            {
                Contract c;
                snap.ContractMap.TryGetValue(s.ContractId, out c);
                Enterprise e = null;
                if (c != null) snap.EnterpriseMap.TryGetValue(c.EnterpriseId, out e);

                var floors = new List<string>();
                var roomNames = new List<string>();
                if (c != null && c.Rooms != null)
                {
                    foreach (var room in c.Rooms)
                    {
                        if (!string.IsNullOrEmpty(room.FloorName) && !floors.Contains(room.FloorName)) floors.Add(room.FloorName);
                        if (!string.IsNullOrEmpty(room.Name) && !roomNames.Contains(room.Name)) roomNames.Add(room.Name);
                    }
                }

                var st = RentStatusService.Evaluate(s, snap.Today, snap.AdvanceDays);
                decimal paid = s.PaidAmount;
                var row = new DetailRow
                {
                    EnterpriseName = e != null ? e.Name : s.EnterpriseName,
                    Floors = string.Join("、", floors),
                    RoomNames = string.Join("、", roomNames),
                    ContactName = e != null ? e.ContactName : "",
                    ContactPhone = e != null ? e.ContactPhone : "",
                    LegalPerson = e != null ? e.LegalPerson : "",
                    LegalPhone = e != null ? e.LegalPhone : "",
                    ContractNo = c != null ? c.ContractNo : s.ContractNo,
                    ContractStart = c != null ? c.StartDate : s.PeriodStart,
                    ContractEnd = c != null ? c.EndDate : s.PeriodEnd,
                    Deposit = c != null ? c.Deposit : 0m,
                    UnitPrice = c != null ? c.UnitPrice : null,
                    PeriodStart = s.PeriodStart,
                    PeriodEnd = s.PeriodEnd,
                    DueDate = s.DueDate,
                    AmountDue = s.AmountDue,
                    AmountPaid = MoneyHelper.Round2(paid),
                    Unpaid = MoneyHelper.Round2(s.UnpaidAmount),
                    PaymentCount = s.PaymentCount,
                    LastPayDate = s.LastPayDate,
                    Status = st.StatusText,
                    Remark = s.Remark,
                    Warning = st.IsOverdue || st.IsPartial,   // 红：逾期 / 部分付款
                    Hint = st.IsRemind && !(st.IsOverdue || st.IsPartial) // 黄：待交 / 即将到期 / 今天到期
                };
                rows.Add(row);
            }
            return rows;
        }

        private static List<PaymentRow> BuildPaymentRows(List<Payment> payments)
        {
            var rows = new List<PaymentRow>();
            foreach (var p in payments)
            {
                rows.Add(new PaymentRow
                {
                    EnterpriseName = p.EnterpriseName,
                    ContractNo = p.ContractNo,
                    PeriodStart = p.PeriodStart,
                    PeriodEnd = p.PeriodEnd,
                    DueDate = p.DueDate,
                    PayDate = p.PayDate,
                    Amount = p.Amount,
                    Remark = p.Remark,
                    IsPlaceholder = false
                });
            }
            if (rows.Count == 0)
                rows.Add(new PaymentRow { EnterpriseName = "（暂无收款记录）", IsPlaceholder = true });
            return rows;
        }

        private static List<VisitRow> BuildVisitRows(List<VisitRecord> visits)
        {
            var rows = new List<VisitRow>();
            foreach (var v in visits)
            {
                rows.Add(new VisitRow
                {
                    EnterpriseName = v.EnterpriseName,
                    VisitDate = v.VisitDate,
                    Content = v.Content,
                    IsPlaceholder = false
                });
            }
            if (rows.Count == 0)
                rows.Add(new VisitRow { EnterpriseName = "（暂无走访记录）", IsPlaceholder = true });
            return rows;
        }

        // =====================================================================
        // 通用样式
        // =====================================================================

        private static void ApplyCommonStyle(IXLWorksheet ws, int colCount, int lastRow)
        {
            // 表头
            var header = ws.Range(1, 1, 1, colCount);
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = HeaderBg;
            header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Row(1).Height = 24;

            // 冻结首行 + 自动筛选
            ws.SheetView.FreezeRows(1);
            ws.Range(1, 1, Math.Max(lastRow, 1), colCount).SetAutoFilter();

            // 边框
            var all = ws.Range(1, 1, Math.Max(lastRow, 1), colCount);
            all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            all.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
            all.Style.Border.OutsideBorderColor = XLColor.FromArgb(180, 180, 180);
            all.Style.Border.InsideBorderColor = XLColor.FromArgb(210, 210, 210);

            // 垂直居中 + 关闭自动换行（走访记录单独开启）
            all.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            all.Style.Alignment.WrapText = false;

            // 打印设置
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(1, 1);
            ws.PageSetup.Margins.Left = 0.3;
            ws.PageSetup.Margins.Right = 0.3;
            ws.PageSetup.Margins.Top = 0.5;
            ws.PageSetup.Margins.Bottom = 0.5;
        }

        // =====================================================================
        // 明细 Sheet
        // =====================================================================

        private static void WriteDetailSheet(XLWorkbook wb, List<DetailRow> rows)
        {
            var ws = wb.AddWorksheet("明细");

            string[] headers =
            {
                "企业名称", "楼层", "房号", "联系人", "联系电话", "法人", "法人电话",
                "合同编号", "合同起", "合同止", "押金", "单价(元/㎡/天)",
                "租金段起", "租金段止", "交租日期", "应收金额", "已收金额", "未收金额",
                "收款笔数", "最后收款日", "状态", "备注"
            };
            for (int i = 0; i < headers.Length; i++)
                ws.Cell(1, i + 1).Value = headers[i];

            int r = 2;
            if (rows.Count == 0)
            {
                ws.Cell(r, 1).Value = "（暂无租金段数据）";
                r++;
            }
            else
            {
                foreach (var d in rows)
                {
                    ws.Cell(r, 1).Value = d.EnterpriseName ?? "";
                    ws.Cell(r, 2).Value = d.Floors ?? "";
                    ws.Cell(r, 3).Value = d.RoomNames ?? "";
                    ws.Cell(r, 4).Value = d.ContactName ?? "";
                    ws.Cell(r, 5).Value = d.ContactPhone ?? "";
                    ws.Cell(r, 6).Value = d.LegalPerson ?? "";
                    ws.Cell(r, 7).Value = d.LegalPhone ?? "";
                    ws.Cell(r, 8).Value = d.ContractNo ?? "";
                    ws.Cell(r, 9).Value = d.ContractStart;
                    ws.Cell(r, 10).Value = d.ContractEnd;
                    ws.Cell(r, 11).Value = d.Deposit;
                    if (d.UnitPrice.HasValue) ws.Cell(r, 12).Value = d.UnitPrice.Value;
                    ws.Cell(r, 13).Value = d.PeriodStart;
                    ws.Cell(r, 14).Value = d.PeriodEnd;
                    ws.Cell(r, 15).Value = d.DueDate;
                    ws.Cell(r, 16).Value = d.AmountDue;
                    ws.Cell(r, 17).Value = d.AmountPaid;
                    ws.Cell(r, 18).Value = d.Unpaid;
                    ws.Cell(r, 19).Value = d.PaymentCount;
                    if (d.LastPayDate.HasValue) ws.Cell(r, 20).Value = d.LastPayDate.Value;
                    ws.Cell(r, 21).Value = d.Status ?? "";
                    ws.Cell(r, 22).Value = d.Remark ?? "";

                    var line = ws.Range(r, 1, r, headers.Length);
                    if (d.Warning)
                    {
                        line.Style.Fill.BackgroundColor = AlertBg;
                        line.Style.Font.FontColor = AlertFg;
                        ws.Cell(r, 21).Style.Font.Bold = true;
                    }
                    else if (d.Hint)
                    {
                        line.Style.Fill.BackgroundColor = WarnBg;
                        ws.Cell(r, 21).Style.Font.FontColor = WarnFg;
                        ws.Cell(r, 21).Style.Font.Bold = true;
                    }
                    else if (r % 2 == 1)
                    {
                        line.Style.Fill.BackgroundColor = ZebraBg;
                    }
                    r++;
                }
            }

            ApplyCommonStyle(ws, headers.Length, r - 1);

            for (int c = 9; c <= 10; c++) ws.Column(c).Style.NumberFormat.Format = "yyyy-MM-dd";
            ws.Column(11).Style.NumberFormat.Format = "0.00";
            ws.Column(12).Style.NumberFormat.Format = "0.0000";
            for (int c = 13; c <= 15; c++) ws.Column(c).Style.NumberFormat.Format = "yyyy-MM-dd";
            for (int c = 16; c <= 18; c++) ws.Column(c).Style.NumberFormat.Format = "0.00";
            ws.Column(19).Style.NumberFormat.Format = "0";
            ws.Column(20).Style.NumberFormat.Format = "yyyy-MM-dd";

            double[] widths =
            {
                22, 12, 16, 12, 16, 12, 16, 18, 13, 13, 12, 15,
                13, 13, 13, 13, 13, 13, 11, 13, 34, 30
            };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
        }

        // =====================================================================
        // 收款明细 Sheet
        // =====================================================================

        private static void WritePaymentSheet(XLWorkbook wb, List<PaymentRow> rows)
        {
            var ws = wb.AddWorksheet("收款明细");
            string[] headers = { "企业名称", "合同编号", "租金段起", "租金段止", "交租日期", "收款日期", "收款金额", "备注" };
            for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];

            int r = 2;
            var yearTotals = new SortedDictionary<int, decimal>();
            foreach (var p in rows)
            {
                ws.Cell(r, 1).Value = p.EnterpriseName ?? "";
                if (p.IsPlaceholder)
                {
                    r++;
                    continue;
                }
                ws.Cell(r, 2).Value = p.ContractNo ?? "";
                ws.Cell(r, 3).Value = p.PeriodStart;
                ws.Cell(r, 4).Value = p.PeriodEnd;
                ws.Cell(r, 5).Value = p.DueDate;
                ws.Cell(r, 6).Value = p.PayDate;
                ws.Cell(r, 7).Value = p.Amount;
                ws.Cell(r, 8).Value = p.Remark ?? "";
                int payYear = p.PayDate.Year;
                decimal yearSum;
                yearTotals.TryGetValue(payYear, out yearSum);
                yearTotals[payYear] = yearSum + p.Amount;
                if (r % 2 == 1)
                    ws.Range(r, 1, r, headers.Length).Style.Fill.BackgroundColor = ZebraBg;
                r++;
            }

            // 底部按年合计（与「汇总」的年度收租总额同源，导出后对账会再次校验）
            foreach (var kv in yearTotals)
            {
                ws.Cell(r, 1).Value = kv.Key + " 年合计";
                ws.Cell(r, 6).Value = "小计";
                ws.Cell(r, 7).Value = kv.Value;
                var totalLine = ws.Range(r, 1, r, headers.Length);
                totalLine.Style.Font.Bold = true;
                totalLine.Style.Fill.BackgroundColor = TotalBg;
                r++;
            }

            ApplyCommonStyle(ws, headers.Length, r - 1);

            for (int c = 3; c <= 6; c++) ws.Column(c).Style.NumberFormat.Format = "yyyy-MM-dd";
            ws.Column(7).Style.NumberFormat.Format = "0.00";

            double[] widths = { 22, 18, 13, 13, 13, 13, 13, 24 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
        }

        // =====================================================================
        // 汇总 Sheet
        // =====================================================================

        private static void WriteSummarySheet(XLWorkbook wb, SummaryResult bs, int year)
        {
            var ws = wb.AddWorksheet("汇总");

            // 标题（合并单元格）
            ws.Range(1, 1, 1, 5).Merge();
            ws.Cell(1, 1).Value = "面积与收租汇总（" + year + " 年度）";
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(1, 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Row(1).Height = 28;

            // 表头
            string[] headers = { "楼层", "已租面积(㎡)", "空置面积(㎡)", "总面积(㎡)", "入驻率" };
            for (int i = 0; i < headers.Length; i++) ws.Cell(2, i + 1).Value = headers[i];
            var hdr = ws.Range(2, 1, 2, 5);
            hdr.Style.Font.Bold = true;
            hdr.Style.Font.FontColor = XLColor.White;
            hdr.Style.Fill.BackgroundColor = HeaderBg;
            hdr.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            hdr.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            // 各楼层
            int r = 3;
            if (bs.Floors.Count == 0)
            {
                ws.Cell(r, 1).Value = "（暂无楼层数据）";
                r++;
            }
            else
            {
                foreach (var f in bs.Floors)
                {
                    ws.Cell(r, 1).Value = f.FloorName ?? "";
                    ws.Cell(r, 2).Value = f.RentedArea;
                    ws.Cell(r, 3).Value = f.VacantArea;
                    ws.Cell(r, 4).Value = f.TotalArea;
                    ws.Cell(r, 5).Value = f.OccupancyRate;
                    r++;
                }
            }

            // 全楼合计（加粗）
            ws.Cell(r, 1).Value = "全楼合计";
            ws.Cell(r, 2).Value = bs.BuildingTotal.RentedArea;
            ws.Cell(r, 3).Value = bs.BuildingTotal.VacantArea;
            ws.Cell(r, 4).Value = bs.BuildingTotal.TotalArea;
            ws.Cell(r, 5).Value = bs.BuildingTotal.OccupancyRate;
            var totalRow = ws.Range(r, 1, r, 5);
            totalRow.Style.Font.Bold = true;
            totalRow.Style.Fill.BackgroundColor = TotalBg;
            totalRow.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            int buildingTotalRow = r;
            r += 2;

            // 年度收租总额
            ws.Cell(r, 1).Value = "年度收租总额";
            ws.Cell(r, 2).Value = year.ToString() + " 年";
            ws.Cell(r, 3).Value = bs.YearRentTotal;
            ws.Cell(r, 4).Value = "共 " + bs.YearPaymentCount + " 笔";
            var yearRow = ws.Range(r, 1, r, 5);
            yearRow.Style.Font.Bold = true;
            yearRow.Style.Fill.BackgroundColor = YearBg;

            // 数字格式
            ws.Range(3, 2, buildingTotalRow, 4).Style.NumberFormat.Format = "0.00";
            ws.Range(3, 5, buildingTotalRow, 5).Style.NumberFormat.Format = "0.00%";
            ws.Range(r, 3, r, 3).Style.NumberFormat.Format = "0.00";

            ws.Row(2).Height = 24;
            ws.Range(2, 1, Math.Max(2, buildingTotalRow - 1), 5).SetAutoFilter();
            ws.Range(2, 1, r, 5).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            ws.Range(2, 1, r, 5).Style.Border.InsideBorder = XLBorderStyleValues.Hair;

            ws.SheetView.FreezeRows(2);
            double[] widths = { 18, 15, 15, 15, 12 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];

            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(2, 2);
        }

        // =====================================================================
        // 走访记录 Sheet
        // =====================================================================

        private static void WriteVisitSheet(XLWorkbook wb, List<VisitRow> rows)
        {
            var ws = wb.AddWorksheet("走访记录");
            string[] headers = { "企业名称", "走访日期", "走访内容" };
            for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];

            int r = 2;
            foreach (var v in rows)
            {
                ws.Cell(r, 1).Value = v.EnterpriseName ?? "";
                if (v.IsPlaceholder)
                {
                    r++;
                    continue;
                }
                if (v.VisitDate.HasValue) ws.Cell(r, 2).Value = v.VisitDate.Value;
                ws.Cell(r, 3).Value = v.Content ?? "";
                ws.Cell(r, 3).Style.Alignment.WrapText = true;
                r++;
            }

            ApplyCommonStyle(ws, headers.Length, r - 1);
            // ApplyCommonStyle 会统一关闭自动换行，这里为走访内容单独重新开启（长文本折行完整显示）
            ws.Column(3).Style.Alignment.WrapText = true;
            ws.Column(2).Style.NumberFormat.Format = "yyyy-MM-dd";
            ws.Column(1).Width = 22;
            ws.Column(2).Width = 13;
            ws.Column(3).Width = 80;
        }
    }

    // =========================================================================
    // 导出 DTO（纯数据类）
    // =========================================================================

    public class DetailRow
    {
        public string EnterpriseName { get; set; }
        public string Floors { get; set; }
        public string RoomNames { get; set; }
        public string ContactName { get; set; }
        public string ContactPhone { get; set; }
        public string LegalPerson { get; set; }
        public string LegalPhone { get; set; }
        public string ContractNo { get; set; }
        public DateTime ContractStart { get; set; }
        public DateTime ContractEnd { get; set; }
        public decimal Deposit { get; set; }
        public decimal? UnitPrice { get; set; }
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime DueDate { get; set; }
        public decimal AmountDue { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal Unpaid { get; set; }
        public int PaymentCount { get; set; }
        public DateTime? LastPayDate { get; set; }
        public string Status { get; set; }
        public string Remark { get; set; }
        public bool Warning { get; set; }
        public bool Hint { get; set; }
    }

    public class PaymentRow
    {
        public string EnterpriseName { get; set; }
        public string ContractNo { get; set; }
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime DueDate { get; set; }
        public DateTime PayDate { get; set; }
        public decimal Amount { get; set; }
        public string Remark { get; set; }
        public bool IsPlaceholder { get; set; }
    }

    public class VisitRow
    {
        public string EnterpriseName { get; set; }
        public DateTime? VisitDate { get; set; }
        public string Content { get; set; }
        public bool IsPlaceholder { get; set; }
    }
}
