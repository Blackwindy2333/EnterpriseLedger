using System;
using System.Collections.Generic;
using System.Data.SQLite;
using EnterpriseLedger.Core;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Data.Repositories
{
    public class RoomRepository
    {
        private readonly DbContext _db;
        public RoomRepository(DbContext db) { _db = db; }

        private const string SelectSql =
            @"SELECT r.Id, r.FloorId, r.Name, r.Remark, r.CreatedAt, r.UpdatedAt, f.Name AS FloorName,
                     cr.ContractId AS CurrentContractId, c.EnterpriseId AS CurrentEnterpriseId, e.Name AS CurrentEnterpriseName
              FROM Room r
              JOIN Floor f ON f.Id = r.FloorId
              LEFT JOIN ContractRoom cr ON cr.RoomId = r.Id AND cr.IsCurrent = 1
              LEFT JOIN Contract c ON c.Id = cr.ContractId
              LEFT JOIN Enterprise e ON e.Id = c.EnterpriseId ";

        public List<Room> GetAll()
        {
            var list = new List<Room>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " ORDER BY f.SortOrder, f.Id, r.Id";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read()) list.Add(Map(rd));
                }
            }
            list.Sort(delegate(Room a, Room b)
            {
                int c = NaturalComparer.Instance.Compare(a.FloorName, b.FloorName);
                if (c != 0) return c;
                c = NaturalComparer.Instance.Compare(a.Name, b.Name);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            return list;
        }

        public Room GetById(long id)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = SelectSql + " WHERE r.Id = @id";
                cmd.Param("@id", id);
                using (var rd = cmd.ExecuteReader())
                {
                    return rd.Read() ? Map(rd) : null;
                }
            }
        }

        public bool NameExists(long floorId, string name, long excludeId)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM Room WHERE FloorId=@floor AND Name=@name AND Id<>@id";
                cmd.Param("@floor", floorId).Param("@name", name).Param("@id", excludeId);
                return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
            }
        }

        public long Insert(Room r)
        {
            string now = DateHelper.NowStamp();
            r.CreatedAt = now;
            r.UpdatedAt = now;
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"INSERT INTO Room(FloorId, Name, Remark, CreatedAt, UpdatedAt)
                                    VALUES(@floor, @name, @remark, @created, @updated);
                                    SELECT last_insert_rowid();";
                cmd.Param("@floor", r.FloorId).Param("@name", r.Name).Param("@remark", r.Remark)
                   .Param("@created", r.CreatedAt).Param("@updated", r.UpdatedAt);
                r.Id = Convert.ToInt64(cmd.ExecuteScalar());
            }
            Logger.Info("新增房号：FloorId=" + r.FloorId + " " + r.Name);
            return r.Id;
        }

        public void Update(Room r)
        {
            r.UpdatedAt = DateHelper.NowStamp();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE Room SET FloorId=@floor, Name=@name, Remark=@remark, UpdatedAt=@updated WHERE Id=@id";
                cmd.Param("@floor", r.FloorId).Param("@name", r.Name).Param("@remark", r.Remark)
                   .Param("@updated", r.UpdatedAt).Param("@id", r.Id);
                cmd.ExecuteNonQuery();
            }
            Logger.Info("修改房号：Id=" + r.Id + " " + r.Name);
        }

        public void Delete(long id)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                // 只清理「已释放」的历史占用记录（IsCurrent=0）；现行占用（IsCurrent=1）由业务层拦截，
                // 若绕过业务层直接删除，外键约束仍会阻止删除，不会丢失现行合同关系。
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM ContractRoom WHERE RoomId=@id AND IsCurrent=0";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM Room WHERE Id=@id";
                    cmd.Param("@id", id);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            Logger.Info("删除房号：Id=" + id);
        }

        private static Room Map(SQLiteDataReader rd)
        {
            var room = new Room
            {
                Id = rd.Long("Id"),
                FloorId = rd.Long("FloorId"),
                Name = rd.Str("Name"),
                Remark = rd.Str("Remark"),
                CreatedAt = rd.Str("CreatedAt"),
                UpdatedAt = rd.Str("UpdatedAt"),
                FloorName = rd.Str("FloorName"),
                CurrentContractId = rd.NullableLong("CurrentContractId"),
                CurrentEnterpriseId = rd.NullableLong("CurrentEnterpriseId"),
                CurrentEnterpriseName = rd.Str("CurrentEnterpriseName")
            };
            room.IsOccupied = room.CurrentContractId.HasValue;
            return room;
        }
    }
}
