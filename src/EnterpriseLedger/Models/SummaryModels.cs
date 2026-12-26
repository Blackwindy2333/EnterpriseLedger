using System.Collections.Generic;

namespace EnterpriseLedger.Models
{
    /// <summary>楼层汇总行（面积为 decimal，来自 Floor 的已租 / 空置手动值，不取 SQL SUM）。</summary>
    public class FloorSummary
    {
        public string FloorName { get; set; }
        public decimal RentedArea { get; set; }
        public decimal VacantArea { get; set; }
        public decimal TotalArea { get { return RentedArea + VacantArea; } }
        public decimal OccupancyRate
        {
            get { return TotalArea > 0m ? RentedArea / TotalArea : 0m; }
        }
    }

    /// <summary>年度汇总结果：各楼层行 + 全楼合计 + 年度收租总额 + 收款笔数。</summary>
    public class SummaryResult
    {
        public int Year { get; set; }
        public List<FloorSummary> Floors { get; set; } = new List<FloorSummary>();
        public FloorSummary BuildingTotal { get; set; } = new FloorSummary { FloorName = "全楼合计" };
        public decimal YearRentTotal { get; set; }
        public int YearPaymentCount { get; set; }
    }
}
