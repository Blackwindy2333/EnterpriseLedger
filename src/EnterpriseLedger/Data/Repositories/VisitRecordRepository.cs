using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class VisitRecordRepository
    {
        private readonly DbContext _db;
        public VisitRecordRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT v.Id, v.EnterpriseId, v.VisitDate, v.Content, v.CreatedAt, v.UpdatedAt, e.Name AS EnterpriseName
              FROM VisitRecord v JOIN Enterprise e ON e.Id = v.EnterpriseId ";

        public List<VisitRecord> GetByEnterprise(long enterpriseId)
        {
            var list = new List<VisitRecord>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE v.EnterpriseId=@eid ORDER BY v.VisitDate IS NULL, v.VisitDate DESC, v.Id DESC";
                cmd.Param("@eid", enterpriseId);
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public List<VisitRecord> GetAll()
        {
            var list = new List<VisitRecord>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY e.Id, v.VisitDate IS NULL, v.VisitDate DESC, v.Id DESC";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public VisitRecord GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE v.Id=@id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        public long Insert(VisitRecord v)
        {
            string now = DateHelper.NowStamp();
            v.CreatedAt = now;
            v.UpdatedAt = now;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO VisitRecord(EnterpriseId, VisitDate, Content, CreatedAt, UpdatedAt)
                                    VALUES(@eid, @date, @content, @created, @updated);
                                    SELECT last_insert_rowid();";
                cmd.Param("@eid", v.EnterpriseId)
                   .Param("@date", DateHelper.ToDb(v.VisitDate))
                   .Param("@content", v.Content)
                   .Param("@created", v.CreatedAt)
                   .Param("@updated", v.UpdatedAt);
                v.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增走访记录：Id=" + v.Id + " 企业Id=" + v.EnterpriseId + " 日期=" + (v.VisitDate.HasValue ? DateHelper.Display(v.VisitDate) : "（无）"));
            return v.Id;
        }

        public void Update(VisitRecord v)
        {
            v.UpdatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE VisitRecord SET VisitDate=@date, Content=@content, UpdatedAt=@updated WHERE Id=@id";
                cmd.Param("@date", DateHelper.ToDb(v.VisitDate))
                   .Param("@content", v.Content)
                   .Param("@updated", v.UpdatedAt)
                   .Param("@id", v.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改走访记录：Id=" + v.Id);
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM VisitRecord WHERE Id=@id";
                cmd.Param("@id", id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("删除走访记录：Id=" + id);
        }

        private static VisitRecord Map(SQLiteDataReader rd)
        {
            return new VisitRecord
            {
                Id = rd.Long("Id"),
                EnterpriseId = rd.Long("EnterpriseId"),
                VisitDate = DateHelper.ParseNullable(rd.Str("VisitDate")),
                Content = rd.Str("Content"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt"),
                EnterpriseName = rd.Str("EnterpriseName")
            };
        }
    }
}
