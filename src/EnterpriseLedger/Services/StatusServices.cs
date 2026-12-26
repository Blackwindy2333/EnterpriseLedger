using System;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>合同有效期状态（即将到期 / 已过期 / 正常）。</summary>
    public class ContractStatusInfo
    {
        public int DaysToEnd;
        public bool IsExpired;
        public bool IsExpiring;
        public string ShortStatus;
        public string StatusText;
    }

    /// <summary>
    /// 租金状态判定：纯函数，一次计算多次复用（界面颜色 / 提醒中心 / 导出 / 主列表统计共用同一结论）。
    /// 规则：实收 = Σ收款流水（decimal）；实收 >= 应收 → 已收讫；0 < 实收 < 应收 → 部分付款；
    ///       未结清且交租日已过 → 逾期；未收且 0 <= 距交租日 <= 提前天数 → 即将到期；其余 → 未到期。
    ///       部分付款始终需要提醒（未结清且已有收款但不足额）。
    /// </summary>
    public static class RentStatusService
    {
        public static RentStatus Evaluate(RentSegment s, DateTime today, int advanceDays)
        {
            decimal paid = 0m;
            int count = 0;
            if (s.Payments != null)
            {
                foreach (var p in s.Payments)
                {
                    paid += p.Amount;
                    count++;
                }
            }
            decimal due = s.AmountDue;
            decimal unpaid = due - paid;
            int days = (s.DueDate.Date - today.Date).Days;

            var r = new RentStatus
            {
                PaidAmount = paid,
                UnpaidAmount = unpaid,
                PaymentCount = count,
                DaysToDue = days
            };

            // 1) 已收讫（含超收）
            if (paid >= due)
            {
                r.IsSettled = true;
                r.IsRemind = false;
                r.NeedAlert = false;
                r.ShortStatus = "已收讫";
                r.StatusText = paid > due
                    ? "已收讫（超收 " + MoneyHelper.DisplayPlain(paid - due) + " 元）"
                    : "已收讫（" + count + " 笔）";
                return r;
            }

            bool partial = paid > 0m;
            r.IsPartial = partial;
            r.NeedAlert = partial; // 部分付款：未结清，始终红色提醒

            if (days < 0)
            {
                r.IsOverdue = true;
                r.IsRemind = true;
                r.NeedAlert = true;
                r.ShortStatus = partial ? "部分付款" : "已逾期";
                r.StatusText = partial
                    ? "部分付款（已收 " + count + " 笔），逾期 " + (-days) + " 天，欠 " + MoneyHelper.DisplayPlain(unpaid) + " 元"
                    : "已逾期 " + (-days) + " 天（应收 " + MoneyHelper.DisplayPlain(due) + " 元）";
            }
            else if (days == 0)
            {
                r.IsDueSoon = true;
                r.IsRemind = true;
                r.ShortStatus = partial ? "部分付款" : "今天到期";
                r.StatusText = partial
                    ? "部分付款（已收 " + count + " 笔），今天到期，欠 " + MoneyHelper.DisplayPlain(unpaid) + " 元"
                    : "今天到期（应收 " + MoneyHelper.DisplayPlain(due) + " 元）";
            }
            else if (days <= advanceDays)
            {
                r.IsDueSoon = true;
                r.IsRemind = true;
                r.ShortStatus = partial ? "部分付款" : "即将到期";
                r.StatusText = partial
                    ? "部分付款（已收 " + count + " 笔），剩 " + days + " 天，欠 " + MoneyHelper.DisplayPlain(unpaid) + " 元"
                    : "还有 " + days + " 天到期（应收 " + MoneyHelper.DisplayPlain(due) + " 元）";
            }
            else
            {
                r.IsDueSoon = false;
                r.IsRemind = false;
                r.ShortStatus = partial ? "部分付款" : "未到期";
                r.StatusText = partial
                    ? "部分付款（已收 " + count + " 笔），欠 " + MoneyHelper.DisplayPlain(unpaid) + " 元"
                    : "未到期（应收 " + MoneyHelper.DisplayPlain(due) + " 元）";
            }
            return r;
        }

        /// <summary>界面颜色分类：red=逾期/部分付款，yellow=即将到期（含今天到期），normal=普通。</summary>
        public static string ColorKey(RentStatus s)
        {
            if (s == null) return "normal";
            if (s.NeedAlert) return "red";
            if (s.IsDueSoon) return "yellow";
            return "normal";
        }
    }

    /// <summary>合同到期状态判定（与租金状态同样一次计算多处复用）。</summary>
    public static class ContractStatusService
    {
        public static ContractStatusInfo Evaluate(Contract c, DateTime today, int advanceDays)
        {
            int days = (c.EndDate.Date - today.Date).Days;
            var info = new ContractStatusInfo { DaysToEnd = days };
            if (days < 0)
            {
                info.IsExpired = true;
                info.ShortStatus = "已过期";
                info.StatusText = "已过期 " + (-days) + " 天";
            }
            else if (days == 0)
            {
                info.IsExpiring = true;
                info.ShortStatus = "今天到期";
                info.StatusText = "今天到期";
            }
            else if (days <= advanceDays)
            {
                info.IsExpiring = true;
                info.ShortStatus = "即将到期";
                info.StatusText = "还有 " + days + " 天到期";
            }
            else
            {
                info.ShortStatus = "履行中";
                info.StatusText = "履行中（剩 " + days + " 天）";
            }
            return info;
        }
    }
}
