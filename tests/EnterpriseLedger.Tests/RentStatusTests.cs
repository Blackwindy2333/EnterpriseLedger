using System;
using System.Collections.Generic;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>租金 / 合同状态判定的纯函数测试（不触碰数据库，使用固定“今天”保证可重复）。</summary>
    public class RentStatusTests
    {
        private static readonly DateTime Today = new DateTime(2026, 6, 15);

        private static RentSegment Seg(decimal due, DateTime dueDate, params decimal[] pays)
        {
            var s = new RentSegment { Id = 1, AmountDue = due, DueDate = dueDate };
            for (int i = 0; i < pays.Length; i++)
                s.Payments.Add(new Payment { Id = i + 1, SegmentId = 1, Amount = pays[i], PayDate = Today });
            return s;
        }

        [Fact]
        public void Settled_exact_amount_shows_shouqi_with_payment_count()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(-100), 6000m, 6000m), Today, 30);

            Assert.True(st.IsSettled);
            Assert.False(st.IsOverdue);
            Assert.False(st.IsPartial);
            Assert.False(st.IsRemind);
            Assert.False(st.NeedAlert);
            Assert.Equal(12000m, st.PaidAmount);
            Assert.Equal(0m, st.UnpaidAmount);
            Assert.Equal(2, st.PaymentCount);
            Assert.Equal("已收讫", st.ShortStatus);
            Assert.StartsWith("已收讫", st.StatusText);
            Assert.Contains("2 笔", st.StatusText);
            Assert.Equal("normal", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Settled_overpayment_is_still_settled_and_mentions_extra()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(-10), 13000m), Today, 30);

            Assert.True(st.IsSettled);
            Assert.False(st.NeedAlert);
            Assert.False(st.IsRemind);
            Assert.Equal(-1000m, st.UnpaidAmount);
            Assert.Equal("已收讫", st.ShortStatus);
            Assert.Contains("超收", st.StatusText);
            Assert.Contains("1000.00", st.StatusText);
        }

        [Fact]
        public void Partial_payment_before_due_date_is_alert_and_carries_remaining_days()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(10), 5000m), Today, 30);

            Assert.True(st.IsPartial);
            Assert.True(st.NeedAlert);
            Assert.True(st.IsDueSoon);
            Assert.True(st.IsRemind);
            Assert.False(st.IsOverdue);
            Assert.False(st.IsSettled);
            Assert.Equal("部分付款", st.ShortStatus);
            Assert.Contains("部分付款", st.StatusText);
            Assert.Contains("7000.00", st.StatusText); // 未收 12000 - 5000 = 7000
            Assert.Equal("red", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Partial_payment_far_before_due_date_still_needs_alert_but_is_not_due_soon()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(100), 5000m), Today, 30);

            Assert.True(st.IsPartial);
            Assert.True(st.NeedAlert);
            Assert.False(st.IsDueSoon);
            Assert.False(st.IsOverdue);
            Assert.Equal("部分付款", st.ShortStatus);
            Assert.Contains("7000.00", st.StatusText);
            Assert.Equal("red", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Partial_payment_after_due_date_is_overdue_and_reports_overdue_days_and_shortfall()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(-5), 4000m), Today, 30);

            Assert.True(st.IsPartial);
            Assert.True(st.IsOverdue);
            Assert.True(st.NeedAlert);
            Assert.True(st.IsRemind);
            Assert.Equal("部分付款", st.ShortStatus);
            Assert.Contains("逾期 5 天", st.StatusText);
            Assert.Contains("8000.00", st.StatusText);
            Assert.Equal("red", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Unpaid_after_due_date_is_overdue_with_days()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(-12)), Today, 30);

            Assert.True(st.IsOverdue);
            Assert.True(st.NeedAlert);
            Assert.True(st.IsRemind);
            Assert.False(st.IsPartial);
            Assert.Equal("已逾期", st.ShortStatus);
            Assert.Contains("12 天", st.StatusText);
            Assert.Equal("red", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Unpaid_due_today_is_due_soon_and_yellow()
        {
            var st = RentStatusService.Evaluate(Seg(12000m, Today), Today, 30);

            Assert.True(st.IsDueSoon);
            Assert.True(st.IsRemind);
            Assert.False(st.IsOverdue);
            Assert.False(st.NeedAlert);
            Assert.Equal("今天到期", st.ShortStatus);
            Assert.Equal("yellow", RentStatusService.ColorKey(st));
        }

        [Fact]
        public void Unpaid_within_advance_days_is_due_soon_boundary_inclusive()
        {
            var onBoundary = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(30)), Today, 30);
            var oneDayBeyond = RentStatusService.Evaluate(Seg(12000m, Today.AddDays(31)), Today, 30);

            Assert.True(onBoundary.IsDueSoon);
            Assert.True(onBoundary.IsRemind);
            Assert.False(onBoundary.NeedAlert);
            Assert.Equal("即将到期", onBoundary.ShortStatus);
            Assert.Contains("还有 30 天", onBoundary.StatusText);
            Assert.Equal("yellow", RentStatusService.ColorKey(onBoundary));

            Assert.False(oneDayBeyond.IsDueSoon);
            Assert.False(oneDayBeyond.IsRemind);
            Assert.False(oneDayBeyond.NeedAlert);
            Assert.Equal("未到期", oneDayBeyond.ShortStatus);
            Assert.Contains("12000.00", oneDayBeyond.StatusText);
            Assert.Equal("normal", RentStatusService.ColorKey(oneDayBeyond));
        }

        [Fact]
        public void Advance_days_zero_only_treats_today_as_due()
        {
            var today = RentStatusService.Evaluate(Seg(100m, Today), Today, 0);
            var tomorrow = RentStatusService.Evaluate(Seg(100m, Today.AddDays(1)), Today, 0);

            Assert.True(today.IsDueSoon);
            Assert.True(today.IsRemind);
            Assert.False(tomorrow.IsDueSoon);
            Assert.False(tomorrow.IsRemind);
        }

        [Fact]
        public void Larger_advance_setting_brings_more_segments_into_reminder_window()
        {
            var s = Seg(100m, Today.AddDays(45));
            Assert.False(RentStatusService.Evaluate(s, Today, 30).IsRemind);
            Assert.True(RentStatusService.Evaluate(s, Today, 45).IsRemind);
        }

        [Fact]
        public void Contract_status_expired_expiring_and_normal()
        {
            var expired = ContractStatusService.Evaluate(new Contract { EndDate = Today.AddDays(-3) }, Today, 30);
            var today = ContractStatusService.Evaluate(new Contract { EndDate = Today }, Today, 30);
            var soon = ContractStatusService.Evaluate(new Contract { EndDate = Today.AddDays(10) }, Today, 30);
            var normal = ContractStatusService.Evaluate(new Contract { EndDate = Today.AddDays(31) }, Today, 30);

            Assert.True(expired.IsExpired);
            Assert.False(expired.IsExpiring);
            Assert.Equal("已过期", expired.ShortStatus);
            Assert.Contains("3 天", expired.StatusText);

            Assert.True(today.IsExpiring);
            Assert.Equal("今天到期", today.ShortStatus);

            Assert.True(soon.IsExpiring);
            Assert.False(soon.IsExpired);
            Assert.Equal("即将到期", soon.ShortStatus);
            Assert.Contains("10 天", soon.StatusText);

            Assert.False(normal.IsExpiring);
            Assert.False(normal.IsExpired);
            Assert.Equal("履行中", normal.ShortStatus);
        }
    }
}
