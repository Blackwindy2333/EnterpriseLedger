namespace EnterpriseLedger.Models
{
    /// <summary>楼层。面积模型C：已租面积、空置面积在楼层级手动填写；总面积 = 已租 + 空置（不落库）。</summary>
    public class Floor
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public decimal RentedArea { get; set; }
        public decimal VacantArea { get; set; }
        public int SortOrder { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        // ---- 查询时计算的只读字段（不落库）----
        public int RoomCount { get; set; }        // 房号数量
        public int OccupiedCount { get; set; }    // 已入驻房号数量

        /// <summary>总面积 = 已租面积 + 空置面积（decimal，视图/导出/汇总即时计算）。</summary>
        public decimal TotalArea { get { return RentedArea + VacantArea; } }

        /// <summary>入驻率 = 已租 / 总；总为 0 返回 0。</summary>
        public decimal OccupancyRate
        {
            get
            {
                decimal total = TotalArea;
                return total > 0m ? RentedArea / total : 0m;
            }
        }
    }
}
