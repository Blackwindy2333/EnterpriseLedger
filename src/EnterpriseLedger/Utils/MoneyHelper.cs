using System;
using System.Globalization;

namespace EnterpriseLedger.Utils
{
    /// <summary>
    /// 金额 / 面积工具：所有运算在 C# 侧用 decimal，落库前按约定四舍五入（金额 2 位、面积 2 位、单价 4 位）。
    /// 禁止用 double / float 做金额运算。
    /// </summary>
    public static class MoneyHelper
    {
        public static decimal FromDb(object v)
        {
            return v == null || v == DBNull.Value ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        }

        public static decimal? FromDbNullable(object v)
        {
            return v == null || v == DBNull.Value ? (decimal?)null : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        }

        public static decimal Round2(decimal v)
        {
            return Math.Round(v, 2, MidpointRounding.AwayFromZero);
        }

        public static decimal Round4(decimal v)
        {
            return Math.Round(v, 4, MidpointRounding.AwayFromZero);
        }

        /// <summary>界面显示：两位小数、千分位（如 12,000.00）。</summary>
        public static string Display(decimal v)
        {
            return v.ToString("#,##0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>纯两位小数（无千分位，如 12000.00），用于状态提示文案。</summary>
        public static string DisplayPlain(decimal v)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture);
        }

        public static string DisplayRate(decimal rate)
        {
            return (rate * 100m).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>解析用户输入的数字文本（金额 / 面积 / 单价），容忍千分位与货币符号。</summary>
        public static bool TryParse(string text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim()
                .Replace("，", ",")
                .Replace("￥", "")
                .Replace("¥", "")
                .Replace(" ", "");
            const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowCurrencySymbol;
            if (decimal.TryParse(s, styles, CultureInfo.InvariantCulture, out value)) return true;
            return decimal.TryParse(s, styles, CultureInfo.CurrentCulture, out value);
        }

        /// <summary>REAL 列写入值：统一按约定精度转 double。</summary>
        public static double ToDbMoney(decimal v)
        {
            return (double)Round2(v);
        }

        public static double ToDbArea(decimal v)
        {
            return (double)Round2(v);
        }

        public static double ToDbPrice(decimal v)
        {
            return (double)Round4(v);
        }
    }
}
