using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>合同业务规则：保存、房号分配冲突校验、删除级联。</summary>
    public class ContractService
    {
        private readonly DbContext _db;
        private readonly ContractRepository _repo;
        private readonly ContractRoomRepository _roomLinks;
        private readonly RoomRepository _rooms;
        private readonly EnterpriseRepository _enterprises;
        private readonly RentSegmentRepository _segments;

        public ContractService(DbContext db)
        {
            _db = db;
            _repo = new ContractRepository(db);
            _roomLinks = new ContractRoomRepository(db);
            _rooms = new RoomRepository(db);
            _enterprises = new EnterpriseRepository(db);
            _segments = new RentSegmentRepository(db);
        }

        public List<Contract> GetByEnterprise(long enterpriseId)
        {
            var list = _repo.GetByEnterprise(enterpriseId);
            AttachRooms(list);
            return list;
        }

        public Contract GetById(long id)
        {
            var c = _repo.GetById(id);
            if (c != null) AttachRooms(new List<Contract> { c });
            return c;
        }

        private void AttachRooms(List<Contract> contracts)
        {
            if (contracts == null) return;
            foreach (var c in contracts)
            {
                c.Rooms = new List<Room>();
                var links = _roomLinks.GetByContract(c.Id);
                var names = new List<string>();
                foreach (var l in links)
                {
                    c.Rooms.Add(new Room
                    {
                        Id = l.RoomId,
                        FloorId = 0,
                        Name = l.RoomName,
                        FloorName = l.FloorName,
                        IsOccupied = true,
                        CurrentContractId = c.Id,
                        CurrentEnterpriseId = c.EnterpriseId,
                        CurrentEnterpriseName = c.EnterpriseName
                    });
                    names.Add(l.FloorName + "-" + l.RoomName);
                }
                c.RoomNames = string.Join("、", names);
            }
        }

        /// <summary>
        /// 保存合同并重新分配房号。
        /// 校验：止不早于起；押金/单价非负；租金段期限仍在合同期内；目标房号未被其他现行合同占用。
        /// </summary>
        public long Save(Contract c, IList<long> roomIds)
        {
            if (c == null) throw new BusinessException("合同数据不能为空。");
            if (_enterprises.GetById(c.EnterpriseId) == null) throw new BusinessException("所属企业不存在，请刷新后重试。");
            c.ContractNo = string.IsNullOrWhiteSpace(c.ContractNo) ? null : c.ContractNo.Trim();
            c.Remark = string.IsNullOrWhiteSpace(c.Remark) ? null : c.Remark.Trim();
            if (c.ContractNo != null && c.ContractNo.Length > 50) throw new BusinessException("合同编号不能超过 50 个字符。");
            if (c.Remark != null && c.Remark.Length > 1000) throw new BusinessException("备注不能超过 1000 个字符。");
            c.StartDate = c.StartDate.Date;
            c.EndDate = c.EndDate.Date;
            if (c.EndDate < c.StartDate) throw new BusinessException("合同结束日期不能早于起始日期。");
            if (c.Deposit < 0m) throw new BusinessException("押金不能为负数。");
            if (c.UnitPrice.HasValue && c.UnitPrice.Value < 0m) throw new BusinessException("单价不能为负数。");
            c.Deposit = MoneyHelper.Round2(c.Deposit);
            if (c.UnitPrice.HasValue) c.UnitPrice = MoneyHelper.Round4(c.UnitPrice.Value);

            // 修改时：已有租金段必须仍落在合同期限内
            if (c.Id != 0)
            {
                var segs = _segments.GetByContract(c.Id);
                foreach (var s in segs)
                {
                    if (s.PeriodStart < c.StartDate || s.PeriodEnd > c.EndDate)
                        throw new BusinessException("修改后的合同期限与已有租金段（" + DateHelper.Display(s.PeriodStart) + " ~ " + DateHelper.Display(s.PeriodEnd) + "）不匹配。\r\n请先调整或删除该租金段，再修改合同期限。");
                }
            }

            // 房号冲突预检（在写库之前给出精确到房号与占用企业的提示）
            if (roomIds == null) roomIds = new List<long>();
            var occupied = _roomLinks.GetAllCurrent();
            var seen = new HashSet<long>();
            foreach (long rid in roomIds)
            {
                if (!seen.Add(rid)) continue;
                foreach (var occ in occupied)
                {
                    if (occ.RoomId == rid && occ.ContractId != c.Id)
                        throw new BusinessException(string.Format(
                            "房号「{0}-{1}」已被企业「{2}」的合同（{3} ~ {4}）占用，不能重复分配给本合同。\r\n请先在对方合同中调整房号，或取消勾选该房号。",
                            occ.FloorName, occ.RoomName, occ.EnterpriseName,
                            DateHelper.Display(occ.StartDate), DateHelper.Display(occ.EndDate)));
                }
            }

            // 合同主表与房号关联必须在同一个事务里提交：任何一步失败都完整回滚，
            // 不会留下「合同已改、房号还是旧的」这类半成品数据。
            bool isNew = c.Id == 0;
            long id;
            using (var conn = _db.Open())
            {
                using (var tx = conn.BeginTransaction())
                {
                    try
                    {
                        if (isNew)
                        {
                            id = _repo.Insert(c, conn, tx);
                        }
                        else
                        {
                            _repo.Update(c, conn, tx);
                            id = c.Id;
                        }
                        _roomLinks.ReplaceForContract(id, roomIds, conn, tx);
                        tx.Commit();
                    }
                    catch
                    {
                        try { tx.Rollback(); } catch { }
                        if (isNew) c.Id = 0; // 回滚后新合同不存在，调用方重试时仍按新增处理
                        throw;
                    }
                }
            }

            if (isNew)
                Logger.Info("新增合同：Id=" + id + " 企业Id=" + c.EnterpriseId + " 编号=" + c.ContractNo + " " + c.StartDate.ToString("yyyy-MM-dd") + "~" + c.EndDate.ToString("yyyy-MM-dd"));
            else
                Logger.Info("修改合同：Id=" + id);
            Logger.Info("合同 Id=" + id + " 房号分配更新为 " + (roomIds == null ? 0 : roomIds.Count) + " 间");
            return id;
        }

        /// <summary>删除合同：级联删除租金段、收款流水、房号关联（单事务）。</summary>
        public void Delete(long id)
        {
            Contract c = _repo.GetById(id);
            if (c == null) throw new BusinessException("该合同已不存在，可能已被删除。");
            _repo.Delete(id);
        }
    }
}
