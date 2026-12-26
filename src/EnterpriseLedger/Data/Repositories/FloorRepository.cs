using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class FloorRepository
    {
        private readonly DbContext _db;
        public FloorRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT f.Id, f.Name, f.RentedArea, f.VacantArea, f.SortOrder, f.Remark, f.CreatedAt, f.UpdatedAt,
                     (SELECT COUNT(*) FROM Room r WHERE r.FloorId = f.Id) AS RoomCount,
                     (SELECT COUNT(*) FROM Room r JOIN ContractRoom cr ON cr.RoomId = r.Id AND cr.IsCurrent = 1 WHERE r.FloorId = f.Id) AS OccupiedCount
              FROM Floor f ";

        public List<Floor> GetAll()
        {
            var list = new List<Floor>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY f.SortOrder, f.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            return list;
        }

        public Floor GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE f.Id = @id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        public bool NameExists(string name, long excludeId)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM Floor WHERE Name = @name AND Id <> @id";
                cmd.Param("@name", name).Param("@id", excludeId);
                return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
            }
        }

        public long Insert(Floor f)
        {
            string now = DateHelper.NowStamp();
            f.CreatedAt = now;
            f.UpdatedAt = now;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Floor(Name, RentedArea, VacantArea, SortOrder, Remark, CreatedAt, UpdatedAt)
                                    VALUES(@name, @rented, @vacant, @sort, @remark, @created, @updated);
                                    SELECT last_insert_rowid();";
                cmd.Param("@name", f.Name)
                   .Param("@rented", MoneyHelper.ToDbArea(f.RentedArea))
                   .Param("@vacant", MoneyHelper.ToDbArea(f.VacantArea))
                   .Param("@sort", f.SortOrder)
                   .Param("@remark", f.Remark)
                   .Param("@created", f.CreatedAt)
                   .Param("@updated", f.UpdatedAt);
                f.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增楼层：" + f.Name + "（已租 " + f.RentedArea + " ㎡，空置 " + f.VacantArea + " ㎡）");
            return f.Id;
        }

        public void Update(Floor f)
        {
            f.UpdatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"UPDATE Floor SET Name=@name, RentedArea=@rented, VacantArea=@vacant,
                                    SortOrder=@sort, Remark=@remark, UpdatedAt=@updated WHERE Id=@id";
                cmd.Param("@name", f.Name)
                   .Param("@rented", MoneyHelper.ToDbArea(f.RentedArea))
                   .Param("@vacant", MoneyHelper.ToDbArea(f.VacantArea))
                   .Param("@sort", f.SortOrder)
                   .Param("@remark", f.Remark)
                   .Param("@updated", f.UpdatedAt)
                   .Param("@id", f.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改楼层：Id=" + f.Id + " " + f.Name);
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM Floor WHERE Id=@id";
                cmd.Param("@id", id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("删除楼层：Id=" + id);
        }

        private static Floor Map(SQLiteDataReader rd)
        {
            return new Floor
            {
                Id = rd.Long("Id"),
                Name = rd.Str("Name"),
                RentedArea = MoneyHelper.FromDb(rd["RentedArea"]),
                VacantArea = MoneyHelper.FromDb(rd["VacantArea"]),
                SortOrder = rd.Int("SortOrder"),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt"),
                RoomCount = rd.Int("RoomCount"),
                OccupiedCount = rd.Int("OccupiedCount")
            };
        }
    }
}
