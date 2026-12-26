using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class ContractRoomRepository
    {
        private readonly DbContext _db;
        public ContractRoomRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT cr.Id, cr.ContractId, cr.RoomId, cr.IsCurrent, cr.CreatedAt, r.Name AS RoomName, f.Name AS FloorName,
                     c.EnterpriseId, e.Name AS EnterpriseName, c.StartDate, c.EndDate, c.ContractNo
              FROM ContractRoom cr
              JOIN Room r ON r.Id = cr.RoomId
              JOIN Floor f ON f.Id = r.FloorId
              JOIN Contract c ON c.Id = cr.ContractId
              JOIN Enterprise e ON e.Id = c.EnterpriseId ";

        /// <summary>全部现行占用（一次查询，主列表 / 冲突校验 / 导出共用）。</summary>
        public List<ContractRoom> GetAllCurrent()
        {
            var list = new List<ContractRoom>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE cr.IsCurrent = 1 ORDER BY cr.ContractId, cr.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public List<ContractRoom> GetByContract(long contractId)
        {
            var list = new List<ContractRoom>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE cr.ContractId=@cid AND cr.IsCurrent = 1 ORDER BY cr.Id";
                cmd.Param("@cid", contractId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        /// <summary>
        /// 为合同重新分配房号（先清空本合同现行占用，再逐间占用）。
        /// 若目标房号已被其他合同占用 → 抛出 BusinessException（事务回滚，原分配保持不变）。
        /// </summary>
        public void ReplaceForContract(long contractId, IList<long> roomIds)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                ReplaceForContract(contractId, roomIds, conn, tx);
                tx.Commit();
            }
            Logger.Info("合同 Id=" + contractId + " 房号分配更新为 " + roomIds.Count + " 间");
        }

        /// <summary>在调用方事务内重新分配房号（不提交；失败时抛出异常由调用方回滚）。</summary>
        public void ReplaceForContract(long contractId, IList<long> roomIds, SQLiteConnection conn, SQLiteTransaction tx)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE ContractRoom SET IsCurrent=0 WHERE ContractId=@cid AND IsCurrent=1";
                cmd.Param("@cid", contractId);
                cmd.ExecuteNonQuery();
            }

            var seen = new HashSet<long>();
            foreach (long roomId in roomIds)
            {
                if (!seen.Add(roomId)) continue;

                ContractRoom occupant = FindOccupant(conn, tx, roomId, contractId);
                if (occupant != null)
                {
                    throw new BusinessException(string.Format(
                        "房号「{0}-{1}」已被企业「{2}」的合同（{3} ~ {4}）占用，不能重复分配给本合同。\r\n请先在对方合同中调整房号，或取消勾选该房号。",
                        occupant.FloorName, occupant.RoomName, occupant.EnterpriseName,
                        occupant.StartDate.ToString("yyyy-MM-dd"), occupant.EndDate.ToString("yyyy-MM-dd")));
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT INTO ContractRoom(ContractId, RoomId, IsCurrent, CreatedAt)
                                        VALUES(@cid, @rid, 1, @created)";
                    cmd.Param("@cid", contractId).Param("@rid", roomId).Param("@created", DateHelper.NowStamp());
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static ContractRoom FindOccupant(SQLiteConnection conn, SQLiteTransaction tx, long roomId, long excludeContractId)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = SelectSql + " WHERE cr.RoomId=@rid AND cr.IsCurrent=1 AND cr.ContractId<>@cid LIMIT 1";
                cmd.Param("@rid", roomId).Param("@cid", excludeContractId);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        private static ContractRoom Map(SQLiteDataReader rd)
        {
            return new ContractRoom
            {
                Id = rd.Long("Id"),
                ContractId = rd.Long("ContractId"),
                RoomId = rd.Long("RoomId"),
                IsCurrent = rd.Int("IsCurrent"),
                CreatedAt = rd.Str("CreatedAt"),
                RoomName = rd.Str("RoomName"),
                FloorName = rd.Str("FloorName"),
                EnterpriseId = rd.Long("EnterpriseId"),
                EnterpriseName = rd.Str("EnterpriseName"),
                StartDate = DateHelper.Parse(rd.Str("StartDate")),
                EndDate = DateHelper.Parse(rd.Str("EndDate")),
                ContractNo = rd.Str("ContractNo")
            };
        }
    }
}
