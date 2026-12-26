using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>楼层管理业务规则。</summary>
    public class FloorService
    {
        private readonly FloorRepository _repo;
        public FloorService(DbContext db) { _repo = new FloorRepository(db); }

        public List<Floor> GetAll() { return _repo.GetAll(); }

        public Floor GetById(long id) { return _repo.GetById(id); }

        public long Save(Floor f)
        {
            if (f == null) throw new BusinessException("楼层数据不能为空。");
            f.Name = (f.Name ?? "").Trim();
            if (f.Name.Length == 0) throw new BusinessException("请填写楼层名称。");
            if (f.Name.Length > 50) throw new BusinessException("楼层名称不能超过 50 个字符。");
            if (f.RentedArea < 0m) throw new BusinessException("已租面积不能为负数。");
            if (f.VacantArea < 0m) throw new BusinessException("空置面积不能为负数。");
            if (f.RentedArea > 100000000m || f.VacantArea > 100000000m) throw new BusinessException("面积数值过大，请检查输入。");
            f.RentedArea = MoneyHelper.Round2(f.RentedArea);
            f.VacantArea = MoneyHelper.Round2(f.VacantArea);
            f.Remark = string.IsNullOrWhiteSpace(f.Remark) ? null : f.Remark.Trim();

            if (_repo.NameExists(f.Name, f.Id))
                throw new BusinessException("楼层「" + f.Name + "」已存在，请勿重复添加。");

            if (f.Id == 0) return _repo.Insert(f);
            _repo.Update(f);
            return f.Id;
        }

        public void Delete(long id)
        {
            Floor f = _repo.GetById(id);
            if (f == null) throw new BusinessException("该楼层已不存在，可能已被删除。");
            if (f.RoomCount > 0)
                throw new BusinessException("楼层「" + f.Name + "」下还有 " + f.RoomCount + " 个房号，请先在「房号管理」中删除这些房号，再删除楼层。");
            _repo.Delete(id);
        }
    }
}
