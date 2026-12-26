using System;
using System.Data.SQLite;

namespace EnterpriseLedger.Data
{
    /// <summary>SQLite 参数 / 取值辅助（内部使用；所有 SQL 一律参数化）。</summary>
    internal static class SqlExtensions
    {
        public static SQLiteCommand Param(this SQLiteCommand cmd, string name, object value)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }

        public static string Str(this SQLiteDataReader rd, string column)
        {
            int i = rd.GetOrdinal(column);
            return rd.IsDBNull(i) ? null : rd.GetString(i);
        }

        public static long Long(this SQLiteDataReader rd, string column)
        {
            int i = rd.GetOrdinal(column);
            return rd.IsDBNull(i) ? 0L : Convert.ToInt64(rd.GetValue(i));
        }

        public static long? NullableLong(this SQLiteDataReader rd, string column)
        {
            int i = rd.GetOrdinal(column);
            return rd.IsDBNull(i) ? (long?)null : Convert.ToInt64(rd.GetValue(i));
        }

        public static int Int(this SQLiteDataReader rd, string column)
        {
            int i = rd.GetOrdinal(column);
            return rd.IsDBNull(i) ? 0 : Convert.ToInt32(rd.GetValue(i));
        }

        public static double Double(this SQLiteDataReader rd, string column)
        {
            int i = rd.GetOrdinal(column);
            return rd.IsDBNull(i) ? 0d : Convert.ToDouble(rd.GetValue(i), System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
