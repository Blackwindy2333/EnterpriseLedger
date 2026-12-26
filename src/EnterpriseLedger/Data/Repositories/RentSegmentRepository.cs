using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class RentSegmentRepository
    {
        private readonly DbContext _db;
        public RentSegmentRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT s.Id, s.ContractId, s.PeriodStart, s.PeriodEnd, s.DueDate, s.AmountDue, s.Remark, s.CreatedAt, s.UpdatedAt,
                     c.EnterpriseId, e.Name AS EnterpriseName, c.ContractNo
              FROM RentSegment s
              JOIN Contract c ON c.Id = s.ContractId
              JOIN Enterprise e ON e.Id = c.EnterpriseId ";

        /// <summary>某合同下全部租金段，并一次性批量加载所有收款流水（避免 N+1 查询）。</summary>
        public List<RentSegment> GetByContract(long contractId)
        {
            var list = new List<RentSegment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE s.ContractId=@cid ORDER BY s.PeriodStart, s.Id";
                cmd.Param("@cid", contractId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            var payments = new PaymentRepository(_db).GetByContract(contractId);
            AttachPayments(list, payments);
            return list;
        }

        /// <summary>全部租金段（导出 / 主列表统计用），批量加载全部收款流水。</summary>
        public List<RentSegment> GetAll()
        {
            var list = new List<RentSegment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY s.ContractId, s.PeriodStart, s.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            var payments = new PaymentRepository(_db).GetAll();
            AttachPayments(list, payments);
            return list;
        }

        public RentSegment GetById(long id)
        {
            RentSegment seg;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE s.Id=@id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    seg = rd.Read() ? Map(rd) : null;
                }
            }
            if (seg != null)
                seg.Payments = new PaymentRepository(_db).GetBySegment(seg.Id);
            return seg;
        }

        public static void AttachPayments(List<RentSegment> segments, List<Payment> payments)
        {
            if (segments == null || payments == null) return;
            var map = new Dictionary<long, RentSegment>();
            foreach (var s in segments)
            {
                s.Payments = new List<Payment>();
                map[s.Id] = s;
            }
            foreach (var p in payments)
            {
                RentSegment s;
                if (map.TryGetValue(p.SegmentId, out s)) s.Payments.Add(p);
            }
        }

        public long Insert(RentSegment s)
        {
            string now = DateHelper.NowStamp();
            s.CreatedAt = now;
            s.UpdatedAt = now;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO RentSegment(ContractId, PeriodStart, PeriodEnd, DueDate, AmountDue, Remark, CreatedAt, UpdatedAt)
                                    VALUES(@cid, @ps, @pe, @due, @amount, @remark, @created, @updated);
                                    SELECT last_insert_rowid();";
                BindFields(cmd, s);
                cmd.Param("@created", s.CreatedAt).Param("@updated", s.UpdatedAt);
                s.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增租金段：Id=" + s.Id + " 合同Id=" + s.ContractId + " 应收=" + MoneyHelper.DisplayPlain(s.AmountDue) + " 交租日=" + DateHelper.Display(s.DueDate));
            return s.Id;
        }

        public void Update(RentSegment s)
        {
            s.UpdatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"UPDATE RentSegment SET PeriodStart=@ps, PeriodEnd=@pe, DueDate=@due, AmountDue=@amount,
                                    Remark=@remark, UpdatedAt=@updated WHERE Id=@id";
                BindFields(cmd, s);
                cmd.Param("@updated", s.UpdatedAt).Param("@id", s.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改租金段：Id=" + s.Id);
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM Payment WHERE SegmentId=@id";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM RentSegment WHERE Id=@id";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            Logger.Info("删除租金段及其收款流水：Id=" + id);
        }

        private static void BindFields(SQLiteCommand cmd, RentSegment s)
        {
            cmd.Param("@cid", s.ContractId)
               .Param("@ps", DateHelper.ToDb(s.PeriodStart))
               .Param("@pe", DateHelper.ToDb(s.PeriodEnd))
               .Param("@due", DateHelper.ToDb(s.DueDate))
               .Param("@amount", MoneyHelper.ToDbMoney(s.AmountDue))
               .Param("@remark", s.Remark);
        }

        private static RentSegment Map(SQLiteDataReader rd)
        {
            return new RentSegment
            {
                Id = rd.Long("Id"),
                ContractId = rd.Long("ContractId"),
                PeriodStart = DateHelper.Parse(rd.Str("PeriodStart")),
                PeriodEnd = DateHelper.Parse(rd.Str("PeriodEnd")),
                DueDate = DateHelper.Parse(rd.Str("DueDate")),
                AmountDue = MoneyHelper.FromDb(rd["AmountDue"]),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt"),
                EnterpriseId = rd.Long("EnterpriseId"),
                EnterpriseName = rd.Str("EnterpriseName"),
                ContractNo = rd.Str("ContractNo")
            };
        }
    }
}
