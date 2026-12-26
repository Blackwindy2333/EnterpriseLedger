using System;

namespace EnterpriseLedger.Models
{
    /// <summary>合同-房号 关联。IsCurrent=1 表示现行占用；部分唯一索引保证一个房号只有一条现行记录。</summary>
    public class ContractRoom
    {
        public long Id { get; set; }
        public long ContractId { get; set; }
        public long RoomId { get; set; }
        public int IsCurrent { get; set; }
        public string CreatedAt { get; set; }

        // ---- 查询时连带加载（不落库）----
        public string RoomName { get; set; }
        public string FloorName { get; set; }
        public long EnterpriseId { get; set; }
        public string EnterpriseName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string ContractNo { get; set; }
    }
}
