using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Services
{
    /// <summary>企业资料业务规则。</summary>
    public class EnterpriseService
    {
        private readonly DbContext _db;
        private readonly EnterpriseRepository _repo;
        private readonly ContractRepository _contracts;

        public EnterpriseService(DbContext db)
        {
            _db = db;
            _repo = new EnterpriseRepository(db);
            _contracts = new ContractRepository(db);
        }

        public List<Enterprise> GetAll() { return _repo.GetAll(); }

        public Enterprise GetById(long id) { return _repo.GetById(id); }

        /// <summary>新增 / 修改企业（含特别需求：可随时修改、可清空）。</summary>
        public long Save(Enterprise e)
        {
            if (e == null) throw new BusinessException("企业数据不能为空。");
            e.Name = (e.Name ?? "").Trim();
            e.ContactName = TrimToNull(e.ContactName);
            e.ContactPhone = TrimToNull(e.ContactPhone);
            e.LegalPerson = TrimToNull(e.LegalPerson);
            e.LegalPhone = TrimToNull(e.LegalPhone);
            e.SpecialNeeds = string.IsNullOrWhiteSpace(e.SpecialNeeds) ? null : e.SpecialNeeds.Trim();
            e.Remark = TrimToNull(e.Remark);

            if (e.Name.Length == 0) throw new BusinessException("请填写企业名称。");
            if (e.Name.Length > 100) throw new BusinessException("企业名称不能超过 100 个字符。");
            if (e.ContactName != null && e.ContactName.Length > 50) throw new BusinessException("联系人不能超过 50 个字符。");
            if (e.ContactPhone != null && e.ContactPhone.Length > 50) throw new BusinessException("联系电话不能超过 50 个字符。");
            if (e.LegalPerson != null && e.LegalPerson.Length > 50) throw new BusinessException("法人不能超过 50 个字符。");
            if (e.LegalPhone != null && e.LegalPhone.Length > 50) throw new BusinessException("法人电话不能超过 50 个字符。");
            if (e.SpecialNeeds != null && e.SpecialNeeds.Length > 2000) throw new BusinessException("企业特别需求不能超过 2000 个字符。");
            if (e.Remark != null && e.Remark.Length > 1000) throw new BusinessException("备注不能超过 1000 个字符。");

            if (e.Id == 0) return _repo.Insert(e);
            _repo.Update(e);
            return e.Id;
        }

        public void Delete(long id)
        {
            Enterprise e = _repo.GetById(id);
            if (e == null) throw new BusinessException("该企业已不存在，可能已被删除。");
            var contracts = _contracts.GetByEnterprise(id);
            if (contracts.Count > 0)
                throw new BusinessException("企业「" + e.Name + "」名下还有 " + contracts.Count + " 份合同，不能直接删除企业。\r\n请先删除该企业的全部合同（或先删除合同下的租金段与收款记录），再删除企业。");
            _repo.Delete(id);
        }

        private static string TrimToNull(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }
    }
}
