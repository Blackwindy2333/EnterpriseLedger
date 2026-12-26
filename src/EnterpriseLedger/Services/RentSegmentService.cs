using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>租金段业务规则（方案B：只维护应收 / 交租日；实收来自收款流水）。</summary>
    public class RentSegmentService
    {
        private readonly DbContext _db;
        private readonly RentSegmentRepository _repo;
        private readonly ContractRepository _contracts;

        public RentSegmentService(DbContext db)
        {
            _db = db;
            _repo = new RentSegmentRepository(db);
            _contracts = new ContractRepository(db);
        }

        public List<RentSegment> GetByContract(long contractId) { return _repo.GetByContract(contractId); }

        public RentSegment GetById(long id) { return _repo.GetById(id); }

        public long Save(RentSegment s)
        {
            if (s == null) throw new BusinessException("租金段数据不能为空。");
            Contract c = _contracts.GetById(s.ContractId);
            if (c == null) throw new BusinessException("所属合同不存在，请刷新后重试。");

            s.PeriodStart = s.PeriodStart.Date;
            s.PeriodEnd = s.PeriodEnd.Date;
            s.DueDate = s.DueDate.Date;
            s.Remark = string.IsNullOrWhiteSpace(s.Remark) ? null : s.Remark.Trim();
            if (s.Remark != null && s.Remark.Length > 500) throw new BusinessException("备注不能超过 500 个字符。");
            if (s.PeriodEnd < s.PeriodStart) throw new BusinessException("租金段的结束日期不能早于开始日期。");
            if (s.PeriodStart < c.StartDate)
                throw new BusinessException("租金段的开始日期不能早于合同起始日期（" + DateHelper.Display(c.StartDate) + "）。");
            if (s.PeriodEnd > c.EndDate)
                throw new BusinessException("租金段的结束日期不能晚于合同结束日期（" + DateHelper.Display(c.EndDate) + "）。");
            if (s.AmountDue < 0m) throw new BusinessException("应收金额不能为负数。");
            s.AmountDue = MoneyHelper.Round2(s.AmountDue);
            if (s.AmountDue <= 0m) throw new BusinessException("应收金额必须大于 0。");
            if (s.AmountDue > 1000000000000m) throw new BusinessException("应收金额过大，请检查输入。");

            var existing = _repo.GetByContract(s.ContractId);
            foreach (var a in existing)
            {
                if (a.Id == s.Id) continue;
                if (a.PeriodStart <= s.PeriodEnd && s.PeriodStart <= a.PeriodEnd)
                    throw new BusinessException("租金段期间（" + DateHelper.Display(s.PeriodStart) + " ~ " + DateHelper.Display(s.PeriodEnd) + "）与本合同已有租金段（" +
                                                DateHelper.Display(a.PeriodStart) + " ~ " + DateHelper.Display(a.PeriodEnd) + "）重叠，请调整后再保存。");
            }

            if (s.Id != 0)
            {
                RentSegment old = _repo.GetById(s.Id);
                if (old == null) throw new BusinessException("该租金段已不存在，可能已被删除。");
                if (old.ContractId != s.ContractId) throw new BusinessException("租金段所属合同不可更改。");
                decimal paid = old.PaidAmount;
                if (paid > 0m && s.AmountDue < paid)
                    throw new BusinessException("应收金额不能小于已收金额 " + MoneyHelper.DisplayPlain(paid) + " 元（已有 " + old.PaymentCount + " 笔收款）。\r\n如确需调低应收，请先在「收款记录」中删除或调整多收的款项。");
                _repo.Update(s);
                return s.Id;
            }
            return _repo.Insert(s);
        }

        /// <summary>删除租金段（其下收款流水随之级联删除；UI 层在存在收款时会二次确认）。</summary>
        public void Delete(long id)
        {
            RentSegment s = _repo.GetById(id);
            if (s == null) throw new BusinessException("该租金段已不存在，可能已被删除。");
            _repo.Delete(id);
        }
    }
}
