using System.Collections.Generic;

namespace EnterpriseLedger.Models
{
    /// <summary>企业。一家企业可有多份合同；特别需求为企业级自由文本，可随时修改清空。</summary>
    public class Enterprise
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string ContactName { get; set; }
        public string ContactPhone { get; set; }
        public string LegalPerson { get; set; }
        public string LegalPhone { get; set; }
        public string SpecialNeeds { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        // ---- 查询时计算的展示字段（不落库）----
        public string StatusSummary { get; set; }     // 左侧列表：状态摘要
        public int RoomCount { get; set; }            // 房号数量
        public int ContractCount { get; set; }
        public int OverdueRentCount { get; set; }     // 逾期未结清笔数
        public int DueSoonRentCount { get; set; }     // 待交笔数（含部分付款 / 即将到期）
        public int ExpiringContractCount { get; set; }// 合同即将到期份数
        public int ExpiredContractCount { get; set; } // 合同已过期份数
        public int SegmentCount { get; set; }         // 租金段总数
        public int StatusLevel { get; set; }          // 0=正常 1=需关注 2=告警
        public string RoomNames { get; set; }         // 当前房号
        public List<Contract> Contracts { get; set; } = new List<Contract>();
    }
}
