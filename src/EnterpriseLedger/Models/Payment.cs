using System;

namespace EnterpriseLedger.Models
{
    /// <summary>收款流水：一条租金段可对应多笔收款（分次付款 / 跨年付款）。</summary>
    public class Payment
    {
        public long Id { get; set; }
        public long SegmentId { get; set; }
        public DateTime PayDate { get; set; }
        public decimal Amount { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }

        // ---- 查询时连带加载（导出收款明细用，不落库）----
        public long ContractId { get; set; }
        public long EnterpriseId { get; set; }
        public string EnterpriseName { get; set; }
        public string ContractNo { get; set; }
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime DueDate { get; set; }
        public decimal AmountDue { get; set; }
    }
}
