using System;
using System.Collections.Generic;

namespace EnterpriseLedger.Models
{
    public enum ReminderType
    {
        Rent = 0,
        Contract = 1
    }

    /// <summary>提醒项（租金提醒 / 合同到期提醒）。</summary>
    public class ReminderItem
    {
        public ReminderType Type { get; set; }
        public long EnterpriseId { get; set; }
        public long ContractId { get; set; }
        public long SegmentId { get; set; }
        public string EnterpriseName { get; set; }
        public string ContractNo { get; set; }
        public string RoomNames { get; set; }
        public string Title { get; set; }          // 租金逾期 / 租金待交 / 合同已过期 / 合同即将到期
        public string Detail { get; set; }         // 如：已逾期 12 天（应收 12,000.00 元，未收 12,000.00 元）
        public DateTime TargetDate { get; set; }
        public int Days { get; set; }              // 距目标日天数（负=已过）
        public bool IsAlert { get; set; }          // true=红色需立即处理
        public string Key { get; set; }
    }

    public class ReminderBundle
    {
        public List<ReminderItem> RentReminders { get; set; } = new List<ReminderItem>();
        public List<ReminderItem> ContractReminders { get; set; } = new List<ReminderItem>();
        public int AlertCount { get; set; }
        public int TotalCount { get { return RentReminders.Count + ContractReminders.Count; } }
    }
}
