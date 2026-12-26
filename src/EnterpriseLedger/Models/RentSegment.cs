using System;
using System.Collections.Generic;

namespace EnterpriseLedger.Models
{
    /// <summary>
    /// 租金段（方案B）：只存应收（AmountDue）与交租日期（DueDate），不存实收金额/实收日期。
    /// 实收由 Payment 收款流水聚合得出，支持一条租金段分多次 / 跨年付款。
    /// </summary>
    public class RentSegment
    {
        public long Id { get; set; }
        public long ContractId { get; set; }
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime DueDate { get; set; }
        public decimal AmountDue { get; set; }
        public string Remark { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }

        // ---- 查询时连带加载（不落库）----
        public long EnterpriseId { get; set; }
        public string EnterpriseName { get; set; }
        public string ContractNo { get; set; }
        public List<Payment> Payments { get; set; } = new List<Payment>();

        /// <summary>实收合计 = 该租金段所有收款流水金额之和（C# decimal 累加）。</summary>
        public decimal PaidAmount
        {
            get
            {
                decimal sum = 0m;
                if (Payments != null)
                    foreach (var p in Payments) sum += p.Amount;
                return sum;
            }
        }

        public decimal UnpaidAmount { get { return AmountDue - PaidAmount; } }
        public int PaymentCount { get { return Payments == null ? 0 : Payments.Count; } }

        /// <summary>最后收款日 = 该租金段所有收款流水中最大的收款日期；无流水返回 null。</summary>
        public DateTime? LastPayDate
        {
            get
            {
                if (Payments == null || Payments.Count == 0) return null;
                DateTime max = Payments[0].PayDate;
                for (int i = 1; i < Payments.Count; i++)
                    if (Payments[i].PayDate > max) max = Payments[i].PayDate;
                return max;
            }
        }
    }
}
