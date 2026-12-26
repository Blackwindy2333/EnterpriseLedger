using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Services
{
    /// <summary>走访记录业务规则。</summary>
    public class VisitService
    {
        private readonly VisitRecordRepository _repo;
        public VisitService(DbContext db) { _repo = new VisitRecordRepository(db); }

        public List<VisitRecord> GetByEnterprise(long enterpriseId) { return _repo.GetByEnterprise(enterpriseId); }

        public VisitRecord GetById(long id) { return _repo.GetById(id); }

        public long Save(VisitRecord v)
        {
            if (v == null) throw new BusinessException("走访记录不能为空。");
            v.Content = (v.Content ?? "").Trim();
            if (v.Content.Length == 0) throw new BusinessException("请填写走访内容。");
            if (v.Content.Length > 4000) throw new BusinessException("走访内容不能超过 4000 个字符。");
            if (v.VisitDate.HasValue) v.VisitDate = v.VisitDate.Value.Date;
            if (v.Id == 0) return _repo.Insert(v);
            VisitRecord old = _repo.GetById(v.Id);
            if (old == null) throw new BusinessException("该走访记录已不存在，可能已被删除。");
            v.EnterpriseId = old.EnterpriseId;
            _repo.Update(v);
            return v.Id;
        }

        public void Delete(long id)
        {
            VisitRecord old = _repo.GetById(id);
            if (old == null) throw new BusinessException("该走访记录已不存在，可能已被删除。");
            _repo.Delete(id);
        }
    }
}
