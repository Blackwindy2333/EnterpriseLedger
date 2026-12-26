using System;
using System.Collections.Generic;

namespace EnterpriseLedger.Models
{
    /// <summary>合同。每份合同独立一行，不累加；UnitPrice 仅显示参照，不参与任何计算。</summary>
    public class Contract
    {
        public long Id { get; set; }
        public long EnterpriseId { get; set; }
        public string ContractNo { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal Deposit { get; set; }
        public decimal? UnitPrice { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        // ---- 查询时连带加载（不落库）----
        public string EnterpriseName { get; set; }
        public List<Room> Rooms { get; set; } = new List<Room>();
        public string RoomNames { get; set; }
        public int EnterpriseContractCount { get; set; }  // 该企业名下合同数（界面提示"不累加"）
    }
}
