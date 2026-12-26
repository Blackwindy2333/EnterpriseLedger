using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Services
{
    /// <summary>
    /// 主列表快照：一次查询（企业 / 合同 / 现行房号关联 / 租金段+收款）→ 在内存中多次计算。
    /// 避免逐企业逐合同反复查库（N+1）。
    /// </summary>
    public class LedgerSnapshot
    {
        public DateTime Today;
        public int AdvanceDays;
        public List<Enterprise> Enterprises = new List<Enterprise>();
        public List<Contract> Contracts = new List<Contract>();
        public List<ContractRoom> CurrentRooms = new List<ContractRoom>();
        public List<RentSegment> Segments = new List<RentSegment>();

        public Dictionary<long, Enterprise> EnterpriseMap = new Dictionary<long, Enterprise>();
        public Dictionary<long, Contract> ContractMap = new Dictionary<long, Contract>();
        public Dictionary<long, List<Contract>> ContractsByEnterprise = new Dictionary<long, List<Contract>>();
        public Dictionary<long, List<RentSegment>> SegmentsByContract = new Dictionary<long, List<RentSegment>>();
        public Dictionary<long, List<ContractRoom>> RoomsByContract = new Dictionary<long, List<ContractRoom>>();
        public Dictionary<long, List<ContractRoom>> RoomsByEnterprise = new Dictionary<long, List<ContractRoom>>();

        // 全局统计（状态栏）
        public int TotalOverdueSegments;
        public int TotalPendingSegments;
        public int TotalExpiringContracts;
        public int TotalExpiredContracts;
    }

    public class LedgerQueryService
    {
        private readonly DbContext _db;
        private readonly EnterpriseRepository _enterprises;
        private readonly ContractRepository _contracts;
        private readonly ContractRoomRepository _roomLinks;
        private readonly RentSegmentRepository _segments;

        public LedgerQueryService(DbContext db)
        {
            _db = db;
            _enterprises = new EnterpriseRepository(db);
            _contracts = new ContractRepository(db);
            _roomLinks = new ContractRoomRepository(db);
            _segments = new RentSegmentRepository(db);
        }

        public LedgerSnapshot Load()
        {
            int advanceDays = new SettingService(_db).GetRemindAdvanceDays();
            return Build(_enterprises.GetAll(), _contracts.GetAll(), _roomLinks.GetAllCurrent(), _segments.GetAll(), DateTime.Today, advanceDays);
        }

        /// <summary>纯内存装饰：把已加载的列表拼装并计算状态（也便于测试直接注入数据）。</summary>
        public static LedgerSnapshot Build(List<Enterprise> enterprises, List<Contract> contracts, List<ContractRoom> currentRooms,
                                           List<RentSegment> segments, DateTime today, int advanceDays)
        {
            if (enterprises == null) enterprises = new List<Enterprise>();
            if (contracts == null) contracts = new List<Contract>();
            if (currentRooms == null) currentRooms = new List<ContractRoom>();
            if (segments == null) segments = new List<RentSegment>();
            today = today.Date;

            var snap = new LedgerSnapshot
            {
                Today = today,
                AdvanceDays = advanceDays,
                Enterprises = enterprises,
                Contracts = contracts,
                CurrentRooms = currentRooms,
                Segments = segments
            };

            foreach (var e in enterprises) snap.EnterpriseMap[e.Id] = e;
            foreach (var c in contracts) snap.ContractMap[c.Id] = c;

            foreach (var link in currentRooms)
            {
                List<ContractRoom> l1;
                if (!snap.RoomsByContract.TryGetValue(link.ContractId, out l1)) { l1 = new List<ContractRoom>(); snap.RoomsByContract[link.ContractId] = l1; }
                l1.Add(link);
                List<ContractRoom> l2;
                if (!snap.RoomsByEnterprise.TryGetValue(link.EnterpriseId, out l2)) { l2 = new List<ContractRoom>(); snap.RoomsByEnterprise[link.EnterpriseId] = l2; }
                l2.Add(link);
            }

            foreach (var s in segments)
            {
                List<RentSegment> ls;
                if (!snap.SegmentsByContract.TryGetValue(s.ContractId, out ls)) { ls = new List<RentSegment>(); snap.SegmentsByContract[s.ContractId] = ls; }
                ls.Add(s);
            }

            foreach (var c in contracts)
            {
                List<Contract> lc;
                if (!snap.ContractsByEnterprise.TryGetValue(c.EnterpriseId, out lc)) { lc = new List<Contract>(); snap.ContractsByEnterprise[c.EnterpriseId] = lc; }
                lc.Add(c);

                c.Rooms = new List<Room>();
                var names = new List<string>();
                List<ContractRoom> links;
                if (snap.RoomsByContract.TryGetValue(c.Id, out links))
                {
                    foreach (var l in links)
                    {
                        c.Rooms.Add(new Room
                        {
                            Id = l.RoomId, Name = l.RoomName, FloorName = l.FloorName, IsOccupied = true,
                            CurrentContractId = c.Id, CurrentEnterpriseId = c.EnterpriseId, CurrentEnterpriseName = c.EnterpriseName
                        });
                        names.Add(l.FloorName + "-" + l.RoomName);
                    }
                }
                c.RoomNames = string.Join("、", names);
            }

            foreach (var e in enterprises)
            {
                List<Contract> ec;
                if (!snap.ContractsByEnterprise.TryGetValue(e.Id, out ec)) ec = new List<Contract>();
                e.Contracts = ec;
                e.ContractCount = ec.Count;

                List<ContractRoom> er;
                var roomNames = new List<string>();
                var roomIds = new HashSet<long>();
                if (snap.RoomsByEnterprise.TryGetValue(e.Id, out er))
                {
                    foreach (var l in er)
                    {
                        if (roomIds.Add(l.RoomId)) roomNames.Add(l.FloorName + "-" + l.RoomName);
                    }
                }
                e.RoomCount = roomIds.Count;
                e.RoomNames = string.Join("、", roomNames);

                int overdue = 0, pending = 0, expiring = 0, expired = 0, segCount = 0;
                foreach (var c in ec)
                {
                    var cs = ContractStatusService.Evaluate(c, today, advanceDays);
                    if (cs.IsExpired) { expired++; snap.TotalExpiredContracts++; }
                    else if (cs.IsExpiring) { expiring++; snap.TotalExpiringContracts++; }

                    List<RentSegment> segs;
                    if (!snap.SegmentsByContract.TryGetValue(c.Id, out segs)) continue;
                    foreach (var s in segs)
                    {
                        segCount++;
                        var st = RentStatusService.Evaluate(s, today, advanceDays);
                        if (st.IsOverdue) { overdue++; snap.TotalOverdueSegments++; }
                        else if (st.IsRemind || st.NeedAlert) { pending++; snap.TotalPendingSegments++; }
                    }
                }
                e.OverdueRentCount = overdue;
                e.DueSoonRentCount = pending;
                e.ExpiringContractCount = expiring;
                e.ExpiredContractCount = expired;
                e.SegmentCount = segCount;

                var parts = new List<string>();
                if (overdue > 0) parts.Add("逾期未收 " + overdue + " 笔");
                if (pending > 0) parts.Add("待交租金 " + pending + " 笔");
                if (expired > 0) parts.Add("合同已过期 " + expired + " 份");
                if (expiring > 0) parts.Add("合同将到期 " + expiring + " 份");
                if (parts.Count == 0)
                {
                    if (ec.Count == 0) parts.Add("暂无合同");
                    else if (segCount == 0) parts.Add("暂无租金段");
                    else parts.Add("状态正常");
                }
                e.StatusSummary = string.Join("；", parts);
                e.StatusLevel = (overdue > 0 || expired > 0) ? 2 : (pending > 0 || expiring > 0 ? 1 : 0);
            }

            return snap;
        }
    }
}
