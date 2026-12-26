namespace EnterpriseLedger.Models
{
    /// <summary>房号。房号仅作标识，不带面积；一个房号同一时间只能被一份现行合同占用。</summary>
    public class Room
    {
        public long Id { get; set; }
        public long FloorId { get; set; }
        public string Name { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        // ---- 查询时连带加载（不落库）----
        public string FloorName { get; set; }
        public bool IsOccupied { get; set; }
        public long? CurrentContractId { get; set; }
        public long? CurrentEnterpriseId { get; set; }
        public string CurrentEnterpriseName { get; set; }

        /// <summary>例如：3F-301（楼层名 + 房号）。</summary>
        public string FullName
        {
            get { return (FloorName ?? "") + "-" + (Name ?? ""); }
        }

        public string StatusText
        {
            get { return IsOccupied ? "已入驻" : "空置"; }
        }
    }
}
