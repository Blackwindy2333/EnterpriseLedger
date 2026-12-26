using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class ContractRepository
    {
        private readonly DbContext _db;
        public ContractRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT c.Id, c.EnterpriseId, e.Name AS EnterpriseName, c.ContractNo, c.StartDate, c.EndDate, c.Deposit,
                     c.UnitPrice, c.Remark, c.CreatedAt, c.UpdatedAt,
                     (SELECT COUNT(*) FROM Contract c2 WHERE c2.EnterpriseId = c.EnterpriseId) AS EnterpriseContractCount
              FROM Contract c JOIN Enterprise e ON e.Id = c.EnterpriseId ";

        public List<Contract> GetAll()
        {
            var list = new List<Contract>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY c.EnterpriseId, c.StartDate, c.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public List<Contract> GetByEnterprise(long enterpriseId)
        {
            var list = new List<Contract>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE c.EnterpriseId=@eid ORDER BY c.StartDate, c.Id";
                cmd.Param("@eid", enterpriseId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public Contract GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE c.Id=@id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        public long Insert(Contract c)
        {
            long id;
            using (var conn = _db.Open())
            {
                id = Insert(c, conn, null);
            }
            Logger.Info("新增合同：Id=" + c.Id + " 企业Id=" + c.EnterpriseId + " 编号=" + c.ContractNo + " " + c.StartDate.ToString("yyyy-MM-dd") + "~" + c.EndDate.ToString("yyyy-MM-dd"));
            return id;
        }

        /// <summary>在调用方事务内新增合同（不提交、不记日志；由调用方在提交后记录）。</summary>
        public long Insert(Contract c, SQLiteConnection conn, SQLiteTransaction tx)
        {
            string now = DateHelper.NowStamp();
            c.CreatedAt = now;
            c.UpdatedAt = now;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO Contract(EnterpriseId, ContractNo, StartDate, EndDate, Deposit, UnitPrice, Remark, CreatedAt, UpdatedAt)
                                    VALUES(@eid, @no, @start, @end, @deposit, @price, @remark, @created, @updated);
                                    SELECT last_insert_rowid();";
                BindFields(cmd, c);
                cmd.Param("@created", c.CreatedAt).Param("@updated", c.UpdatedAt);
                c.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            return c.Id;
        }

        public void Update(Contract c)
        {
            using (var conn = _db.Open())
            {
                Update(c, conn, null);
            }
            Logger.Info("修改合同：Id=" + c.Id);
        }

        /// <summary>在调用方事务内修改合同（不提交、不记日志）。</summary>
        public void Update(Contract c, SQLiteConnection conn, SQLiteTransaction tx)
        {
            c.UpdatedAt = DateHelper.NowStamp();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"UPDATE Contract SET ContractNo=@no, StartDate=@start, EndDate=@end, Deposit=@deposit,
                                    UnitPrice=@price, Remark=@remark, UpdatedAt=@updated WHERE Id=@id";
                BindFields(cmd, c);
                cmd.Param("@updated", c.UpdatedAt).Param("@id", c.Id);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>删除合同：级联删除 房号关联 → 收款流水 → 租金段 → 合同（单事务）。</summary>
        public void Delete(long contractId)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                Exec(conn, tx, "DELETE FROM Payment WHERE SegmentId IN (SELECT Id FROM RentSegment WHERE ContractId=@id)", contractId);
                Exec(conn, tx, "DELETE FROM RentSegment WHERE ContractId=@id", contractId);
                Exec(conn, tx, "DELETE FROM ContractRoom WHERE ContractId=@id", contractId);
                Exec(conn, tx, "DELETE FROM Contract WHERE Id=@id", contractId);
                tx.Commit();
            }
            Logger.Info("删除合同及其租金段/收款流水/房号关联：Id=" + contractId);
        }

        private static void Exec(SQLiteConnection conn, SQLiteTransaction tx, string sql, long id)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                cmd.Param("@id", id);
                cmd.ExecuteNonQuery();
            }
        }

        private static void BindFields(SQLiteCommand cmd, Contract c)
        {
            cmd.Param("@eid", c.EnterpriseId)
               .Param("@no", c.ContractNo)
               .Param("@start", DateHelper.ToDb(c.StartDate))
               .Param("@end", DateHelper.ToDb(c.EndDate))
               .Param("@deposit", MoneyHelper.ToDbMoney(c.Deposit))
               .Param("@price", c.UnitPrice.HasValue ? (object)MoneyHelper.ToDbPrice(c.UnitPrice.Value) : null)
               .Param("@remark", c.Remark);
        }

        private static Contract Map(SQLiteDataReader rd)
        {
            return new Contract
            {
                Id = rd.Long("Id"),
                EnterpriseId = rd.Long("EnterpriseId"),
                EnterpriseName = rd.Str("EnterpriseName"),
                ContractNo = rd.Str("ContractNo"),
                StartDate = DateHelper.Parse(rd.Str("StartDate")),
                EndDate = DateHelper.Parse(rd.Str("EndDate")),
                Deposit = MoneyHelper.FromDb(rd["Deposit"]),
                UnitPrice = MoneyHelper.FromDbNullable(rd["UnitPrice"]),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt"),
                EnterpriseContractCount = rd.Int("EnterpriseContractCount")
            };
        }
    }
}
