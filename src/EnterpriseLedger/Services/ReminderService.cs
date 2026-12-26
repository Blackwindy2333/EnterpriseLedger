using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>
    /// 提醒计算（打开即算，不保存已读/忽略状态）：
    /// - 租金提醒：逾期、部分付款、即将到期（交租日距今 0..提前天数 天，含当天）
    /// - 合同到期提醒：已过期、即将到期（结束日距今 0..提前天数 天，含当天）
    /// 红色（IsAlert）：逾期 / 部分付款 / 合同已过期；黄色：待交 / 合同即将到期。
    /// </summary>
    public class ReminderService
    {
        private readonly DbContext _db;
        public ReminderService(DbContext db) { _db = db; }

        public ReminderBundle Build()
        {
            var snapshot = new LedgerQueryService(_db).Load();
            return Build(snapshot);
        }

        public static ReminderBundle Build(LedgerSnapshot snap)
        {
            var bundle = new ReminderBundle();
            DateTime today = snap.Today;
            int advanceDays = snap.AdvanceDays;

            // ---- 租金提醒 ----
            foreach (var s in snap.Segments)
            {
                var st = RentStatusService.Evaluate(s, today, advanceDays);
                if (!st.NeedAlert && !st.IsRemind) continue;

                string title;
                if (st.IsOverdue) title = "租金逾期";
                else if (st.IsPartial) title = "租金部分付款";
                else title = "租金待交";

                Contract c;
                snap.ContractMap.TryGetValue(s.ContractId, out c);
                bundle.RentReminders.Add(new ReminderItem
                {
                    Type = ReminderType.Rent,
                    EnterpriseId = s.EnterpriseId,
                    ContractId = s.ContractId,
                    SegmentId = s.Id,
                    EnterpriseName = s.EnterpriseName,
                    ContractNo = s.ContractNo,
                    RoomNames = c != null ? c.RoomNames : "",
                    Title = title,
                    Detail = st.StatusText,
                    TargetDate = s.DueDate,
                    Days = st.DaysToDue,
                    IsAlert = st.NeedAlert,
                    Key = "rent-" + s.Id
                });
            }

            // ---- 合同到期提醒 ----
            foreach (var c in snap.Contracts)
            {
                var cs = ContractStatusService.Evaluate(c, today, advanceDays);
                if (!cs.IsExpired && !cs.IsExpiring) continue;

                string detail = cs.IsExpired
                    ? "已过期 " + (-cs.DaysToEnd) + " 天（止 " + DateHelper.Display(c.EndDate) + "）"
                    : (cs.DaysToEnd == 0
                        ? "今天到期（止 " + DateHelper.Display(c.EndDate) + "）"
                        : "还有 " + cs.DaysToEnd + " 天到期（止 " + DateHelper.Display(c.EndDate) + "）");

                bundle.ContractReminders.Add(new ReminderItem
                {
                    Type = ReminderType.Contract,
                    EnterpriseId = c.EnterpriseId,
                    ContractId = c.Id,
                    ContractNo = c.ContractNo,
                    EnterpriseName = c.EnterpriseName,
                    RoomNames = c.RoomNames,
                    Title = cs.IsExpired ? "合同已过期" : "合同即将到期",
                    Detail = detail,
                    TargetDate = c.EndDate,
                    Days = cs.DaysToEnd,
                    IsAlert = cs.IsExpired,
                    Key = "contract-" + c.Id
                });
            }

            Comparison<ReminderItem> cmp = delegate(ReminderItem a, ReminderItem b)
            {
                int x = b.IsAlert.CompareTo(a.IsAlert);
                if (x != 0) return x;
                x = a.Days.CompareTo(b.Days);
                if (x != 0) return x;
                x = a.TargetDate.CompareTo(b.TargetDate);
                if (x != 0) return x;
                return string.CompareOrdinal(a.EnterpriseName ?? "", b.EnterpriseName ?? "");
            };
            bundle.RentReminders.Sort(cmp);
            bundle.ContractReminders.Sort(cmp);
            bundle.AlertCount = 0;
            foreach (var r in bundle.RentReminders) if (r.IsAlert) bundle.AlertCount++;
            foreach (var r in bundle.ContractReminders) if (r.IsAlert) bundle.AlertCount++;
            return bundle;
        }
    }
}
