using System;
using System.Globalization;

namespace EnterpriseLedger.Utils
{
    /// <summary>日期存取约定：数据库 TEXT（yyyy-MM-dd），C# 侧 DateTime。</summary>
    public static class DateHelper
    {
        public const string DateFmt = "yyyy-MM-dd";
        public const string TimeFmt = "yyyy-MM-dd HH:mm:ss";

        public static string ToDb(DateTime d)
        {
            return d.ToString(DateFmt, CultureInfo.InvariantCulture);
        }

        public static string ToDb(DateTime? d)
        {
            return d.HasValue ? ToDb(d.Value) : null;
        }

        public static DateTime Parse(string s)
        {
            return DateTime.ParseExact(s, DateFmt, CultureInfo.InvariantCulture);
        }

        public static DateTime? ParseNullable(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? (DateTime?)null : Parse(s);
        }

        public static string NowStamp()
        {
            return DateTime.Now.ToString(TimeFmt, CultureInfo.InvariantCulture);
        }

        public static string Display(DateTime d)
        {
            return d.ToString(DateFmt, CultureInfo.InvariantCulture);
        }

        public static string Display(DateTime? d)
        {
            return d.HasValue ? Display(d.Value) : "";
        }
    }
}
