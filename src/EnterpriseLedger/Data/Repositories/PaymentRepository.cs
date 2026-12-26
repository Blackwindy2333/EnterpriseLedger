using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class PaymentRepository
    {
        private readonly DbContext _db;
        public PaymentRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT p.Id, p.SegmentId, p.PayDate, p.Amount, p.Remark, p.CreatedAt,
                     s.ContractId, c.EnterpriseId, e.Name AS EnterpriseName, c.ContractNo,
                     s.PeriodStart, s.PeriodEnd, s.DueDate, s.AmountDue
              FROM Payment p
              JOIN RentSegment s ON s.Id = p.SegmentId
              JOIN Contract c ON c.Id = s.ContractId
              JOIN Enterprise e ON e.Id = c.EnterpriseId ";

        public List<Payment> GetBySegment(long segmentId)
        {
            var list = new List<Payment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE p.SegmentId=@sid ORDER BY p.PayDate, p.Id";
                cmd.Param("@sid", segmentId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public List<Payment> GetByContract(long contractId)
        {
            var list = new List<Payment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE s.ContractId=@cid ORDER BY p.PayDate, p.Id";
                cmd.Param("@cid", contractId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public List<Payment> GetAll()
        {
            var list = new List<Payment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY p.PayDate, p.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public Payment GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE p.Id=@id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        /// <summary>某自然年内的全部收款流水（按收款日期归属年份）。</summary>
        public List<Payment> GetByYear(int year)
        {
            // 用半开区间 [year-01-01, nextYear-01-01) 精确限定自然年；
            // 不用 LIKE '2025-%'，避免通配符与前缀匹配带来的歧义，也能走 PayDate 上的索引。
            string start = year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-01-01";
            string end = (year + 1).ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + "-01-01";
            var list = new List<Payment>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE p.PayDate >= @start AND p.PayDate < @end ORDER BY p.PayDate, p.Id";
                cmd.Param("@start", start).Param("@end", end);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public long Insert(Payment p)
        {
            p.CreatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Payment(SegmentId, PayDate, Amount, Remark, CreatedAt)
                                    VALUES(@sid, @paydate, @amount, @remark, @created);
                                    SELECT last_insert_rowid();";
                cmd.Param("@sid", p.SegmentId)
                   .Param("@paydate", DateHelper.ToDb(p.PayDate))
                   .Param("@amount", MoneyHelper.ToDbMoney(p.Amount))
                   .Param("@remark", p.Remark)
                   .Param("@created", p.CreatedAt);
                p.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增收款：Id=" + p.Id + " 租金段Id=" + p.SegmentId + " 日期=" + DateHelper.Display(p.PayDate) + " 金额=" + MoneyHelper.DisplayPlain(p.Amount));
            return p.Id;
        }

        public void Update(Payment p)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Payment SET PayDate=@paydate, Amount=@amount, Remark=@remark WHERE Id=@id";
                cmd.Param("@paydate", DateHelper.ToDb(p.PayDate))
                   .Param("@amount", MoneyHelper.ToDbMoney(p.Amount))
                   .Param("@remark", p.Remark)
                   .Param("@id", p.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改收款：Id=" + p.Id + " 租金段Id=" + p.SegmentId + " 金额=" + MoneyHelper.DisplayPlain(p.Amount));
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM Payment WHERE Id=@id";
                cmd.Param("@id", id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("删除收款：Id=" + id);
        }

        private static Payment Map(SQLiteDataReader rd)
        {
            return new Payment
            {
                Id = rd.Long("Id"),
                SegmentId = rd.Long("SegmentId"),
                PayDate = DateHelper.Parse(rd.Str("PayDate")),
                Amount = MoneyHelper.FromDb(rd["Amount"]),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                ContractId = rd.Long("ContractId"),
                EnterpriseId = rd.Long("EnterpriseId"),
                EnterpriseName = rd.Str("EnterpriseName"),
                ContractNo = rd.Str("ContractNo"),
                PeriodStart = DateHelper.Parse(rd.Str("PeriodStart")),
                PeriodEnd = DateHelper.Parse(rd.Str("PeriodEnd")),
                DueDate = DateHelper.Parse(rd.Str("DueDate")),
                AmountDue = MoneyHelper.FromDb(rd["AmountDue"])
            };
        }
    }
}
