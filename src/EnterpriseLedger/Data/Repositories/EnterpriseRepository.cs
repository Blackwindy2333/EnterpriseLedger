using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class EnterpriseRepository
    {
        private readonly DbContext _db;
        public EnterpriseRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT Id, Name, ContactName, ContactPhone, LegalPerson, LegalPhone, SpecialNeeds, Remark, CreatedAt, UpdatedAt FROM Enterprise ";

        public List<Enterprise> GetAll()
        {
            var list = new List<Enterprise>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public Enterprise GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE Id=@id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        public long Insert(Enterprise e)
        {
            string now = DateHelper.NowStamp();
            e.CreatedAt = now;
            e.UpdatedAt = now;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Enterprise(Name, ContactName, ContactPhone, LegalPerson, LegalPhone, SpecialNeeds, Remark, CreatedAt, UpdatedAt)
                                    VALUES(@name, @cn, @cp, @lp, @lph, @needs, @remark, @created, @updated);
                                    SELECT last_insert_rowid();";
                BindFields(cmd, e);
                cmd.Param("@created", e.CreatedAt).Param("@updated", e.UpdatedAt);
                e.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增企业：" + e.Name + "（Id=" + e.Id + "）");
            return e.Id;
        }

        public void Update(Enterprise e)
        {
            e.UpdatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"UPDATE Enterprise SET Name=@name, ContactName=@cn, ContactPhone=@cp, LegalPerson=@lp,
                                    LegalPhone=@lph, SpecialNeeds=@needs, Remark=@remark, UpdatedAt=@updated WHERE Id=@id";
                BindFields(cmd, e);
                cmd.Param("@updated", e.UpdatedAt).Param("@id", e.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改企业：Id=" + e.Id + " " + e.Name);
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM VisitRecord WHERE EnterpriseId=@id";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM Enterprise WHERE Id=@id";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            Logger.Info("删除企业：Id=" + id);
        }

        private static void BindFields(SQLiteCommand cmd, Enterprise e)
        {
            cmd.Param("@name", e.Name)
               .Param("@cn", e.ContactName)
               .Param("@cp", e.ContactPhone)
               .Param("@lp", e.LegalPerson)
               .Param("@lph", e.LegalPhone)
               .Param("@needs", e.SpecialNeeds)
               .Param("@remark", e.Remark);
        }

        private static Enterprise Map(SQLiteDataReader rd)
        {
            return new Enterprise
            {
                Id = rd.Long("Id"),
                Name = rd.Str("Name"),
                ContactName = rd.Str("ContactName"),
                ContactPhone = rd.Str("ContactPhone"),
                LegalPerson = rd.Str("LegalPerson"),
                LegalPhone = rd.Str("LegalPhone"),
                SpecialNeeds = rd.Str("SpecialNeeds"),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt")
            };
        }
    }
}
