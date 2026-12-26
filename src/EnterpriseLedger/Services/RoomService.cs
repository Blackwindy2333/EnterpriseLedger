using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Services
{
    /// <summary>房号管理业务规则。</summary>
    public class RoomService
    {
        private readonly DbContext _db;
        private readonly RoomRepository _repo;
        private readonly FloorRepository _floors;

        public RoomService(DbContext db)
        {
            _db = db;
            _repo = new RoomRepository(db);
            _floors = new FloorRepository(db);
        }

        public List<Room> GetAll() { return _repo.GetAll(); }

        public Room GetById(long id) { return _repo.GetById(id); }

        public long Save(Room r)
        {
            if (r == null) throw new BusinessException("房号数据不能为空。");
            r.Name = (r.Name ?? "").Trim();
            r.Remark = string.IsNullOrWhiteSpace(r.Remark) ? null : r.Remark.Trim();
            if (r.FloorId <= 0) throw new BusinessException("请选择所属楼层。");
            if (_floors.GetById(r.FloorId) == null) throw new BusinessException("所选楼层不存在，请刷新后重试。");
            if (r.Name.Length == 0) throw new BusinessException("请填写房号名称。");
            if (r.Name.Length > 50) throw new BusinessException("房号名称不能超过 50 个字符。");

            if (_repo.NameExists(r.FloorId, r.Name, r.Id))
                throw new BusinessException("同一楼层下已存在房号「" + r.Name + "」，请勿重复添加。");

            if (r.Id == 0) return _repo.Insert(r);
            _repo.Update(r);
            return r.Id;
        }

        public void Delete(long id)
        {
            Room r = _repo.GetById(id);
            if (r == null) throw new BusinessException("该房号已不存在，可能已被删除。");
            if (r.IsOccupied)
                throw new BusinessException("房号「" + r.FullName + "」已被企业「" + (r.CurrentEnterpriseName ?? "") + "」的合同占用，不能删除。\r\n请先在对应合同中取消该房号的占用后再删除。");
            _repo.Delete(id);
        }
    }
}
