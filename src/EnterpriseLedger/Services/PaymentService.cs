using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>
    /// 收款流水业务规则：
    /// 一笔租金段可对应多笔收款（分次 / 跨年）；不限制超过应收，但超出时必须经用户二次确认（allowOverpay）。
    /// </summary>
    public class PaymentService
    {
        private const decimal Tolerance = 0.005m;
        private readonly DbContext _db;
        private readonly PaymentRepository _repo;
        private readonly RentSegmentRepository _segments;

        public PaymentService(DbContext db)
        {
            _db = db;
            _repo = new PaymentRepository(db);
            _segments = new RentSegmentRepository(db);
        }

        public List<Payment> GetBySegment(long segmentId) { return _repo.GetBySegment(segmentId); }

        /// <summary>计算"若本次收款金额为 newAmount，实收合计将超过应收多少元"；不超返回 0。</summary>
        public decimal GetOverpayAmount(long segmentId, decimal newAmount, long excludePaymentId)
        {
            RentSegment seg = _segments.GetById(segmentId);
            if (seg == null) return 0m;
            decimal paid = 0m;
            foreach (var p in seg.Payments)
            {
                if (excludePaymentId != 0 && p.Id == excludePaymentId) continue;
                paid += p.Amount;
            }
            decimal over = paid + MoneyHelper.Round2(newAmount) - seg.AmountDue;
            return over > Tolerance ? MoneyHelper.Round2(over) : 0m;
        }

        public long Add(long segmentId, DateTime payDate, decimal amount, string remark, bool allowOverpay)
        {
            RentSegment seg = _segments.GetById(segmentId);
            if (seg == null) throw new BusinessException("所属租金段不存在，请刷新后重试。");
            amount = NormalizeAmount(amount);
            decimal over = ComputeOverpay(seg, amount, 0);
            if (over > 0m && !allowOverpay)
                throw new BusinessException("本次收款后实收合计将超过应收金额，超出 " + MoneyHelper.DisplayPlain(over) + " 元。请确认后再保存。");

            var p = new Payment
            {
                SegmentId = segmentId,
                PayDate = payDate.Date,
                Amount = amount,
                Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim()
            };
            if (p.Remark != null && p.Remark.Length > 200) throw new BusinessException("备注不能超过 200 个字符。");
            return _repo.Insert(p);
        }

        public void Update(Payment p, bool allowOverpay)
        {
            if (p == null) throw new BusinessException("收款记录不能为空。");
            Payment old = _repo.GetById(p.Id);
            if (old == null) throw new BusinessException("该收款记录已不存在，可能已被删除。");
            p.Amount = NormalizeAmount(p.Amount);
            p.PayDate = p.PayDate.Date;
            p.Remark = string.IsNullOrWhiteSpace(p.Remark) ? null : p.Remark.Trim();
            if (p.Remark != null && p.Remark.Length > 200) throw new BusinessException("备注不能超过 200 个字符。");
            p.SegmentId = old.SegmentId;

            RentSegment seg = _segments.GetById(old.SegmentId);
            if (seg == null) throw new BusinessException("所属租金段不存在，请刷新后重试。");
            decimal over = ComputeOverpay(seg, p.Amount, p.Id);
            if (over > 0m && !allowOverpay)
                throw new BusinessException("修改后实收合计将超过应收金额，超出 " + MoneyHelper.DisplayPlain(over) + " 元。请确认后再保存。");
            _repo.Update(p);
        }

        public void Delete(long id)
        {
            Payment old = _repo.GetById(id);
            if (old == null) throw new BusinessException("该收款记录已不存在，可能已被删除。");
            _repo.Delete(id);
        }

        private static decimal ComputeOverpay(RentSegment seg, decimal newAmount, long excludePaymentId)
        {
            decimal paid = 0m;
            foreach (var p in seg.Payments)
            {
                if (excludePaymentId != 0 && p.Id == excludePaymentId) continue;
                paid += p.Amount;
            }
            decimal over = paid + newAmount - seg.AmountDue;
            return over > Tolerance ? MoneyHelper.Round2(over) : 0m;
        }

        /// <summary>
        /// 金额先四舍五入到分，再校验是否仍大于 0：
        /// 0.004 这类小于半分的输入舍入后会变成 0.00，必须拒绝而不是写入一笔 0 元收款。
        /// </summary>
        private static decimal NormalizeAmount(decimal amount)
        {
            if (amount > 1000000000000m) throw new BusinessException("收款金额过大，请检查输入。");
            if (amount <= 0m) throw new BusinessException("收款金额必须大于 0。");
            decimal rounded = MoneyHelper.Round2(amount);
            if (rounded <= 0m) throw new BusinessException("收款金额精确到分后必须大于 0（至少 0.01 元）。");
            if (rounded > 1000000000000m) throw new BusinessException("收款金额过大，请检查输入。");
            return rounded;
        }
    }
}
