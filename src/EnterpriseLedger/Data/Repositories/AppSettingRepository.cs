using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;

namespace EnterpriseLedger.Data.Repositories
{
    public class AppSettingRepository
    {
        private readonly DbContext _db;
        public AppSettingRepository(DbContext db) { _db = db; }

        public string Get(string key)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Value FROM AppSetting WHERE Key=@key";
                cmd.Param("@key", key);
                object v = cmd.ExecuteScalar();
                return v == null || v == DBNull.Value ? null : Convert.ToString(v);
            }
        }

        public void Set(string key, string value)
        {
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "INSERT INTO AppSetting(Key, Value) VALUES(@key, @value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value";
                cmd.Param("@key", key).Param("@value", value);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>在单个事务里写入多项设置：要么全部成功，要么全部保持原值。</summary>
        public void SetMany(IEnumerable<KeyValuePair<string, string>> values)
        {
            using (var conn = _db.Open())
            using (var tx = conn.BeginTransaction())
            {
                foreach (var kv in values)
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "INSERT INTO AppSetting(Key, Value) VALUES(@key, @value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value";
                        cmd.Param("@key", kv.Key).Param("@value", kv.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
                tx.Commit();
            }
        }

        public Dictionary<string, string> GetAll()
        {
            var dict = new Dictionary<string, string>();
            using (var conn = _db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Key, Value FROM AppSetting";
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read())
                        dict[rd.GetString(0)] = rd.IsDBNull(1) ? null : rd.GetString(1);
                }
            }
            return dict;
        }
    }
}
