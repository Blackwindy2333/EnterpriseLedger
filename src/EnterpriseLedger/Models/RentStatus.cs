namespace EnterpriseLedger.Models
{
    /// <summary>租金段状态（由 RentStatusService.Evaluate 一次计算，界面 / 提醒 / 导出共用）。</summary>
    public class RentStatus
    {
        public decimal PaidAmount { get; set; }      // 已收
        public decimal UnpaidAmount { get; set; }    // 未收（可能为负=超收）
        public int PaymentCount { get; set; }
        public int DaysToDue { get; set; }           // 距交租日天数（负=已过）
        public bool IsSettled { get; set; }          // 已结清（实收 >= 应收）
        public bool IsPartial { get; set; }          // 部分付款（0 < 实收 < 应收）
        public bool IsOverdue { get; set; }          // 逾期（含"部分付款且已过交租日"）
        public bool IsDueSoon { get; set; }          // 即将到期（未收且 0 <= 距交租日 <= 提前天数）
        public bool IsRemind { get; set; }           // 是否需要提醒
        public string StatusText { get; set; }       // 展示文案
        public string ShortStatus { get; set; }      // 短状态：已结清 / 部分付款 / 已逾期 / 即将到期 / 待交 / 未到期
        public bool NeedAlert { get; set; }          // 提醒中心"需处理"：逾期 / 部分付款
    }
}
