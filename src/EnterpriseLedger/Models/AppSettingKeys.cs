namespace EnterpriseLedger.Models
{
    /// <summary>AppSetting 表的键名与默认值。</summary>
    public static class AppSettingKeys
    {
        public const string MaxAutoBackupCount = "MaxAutoBackupCount";
        public const string LogMaxTotalBytes = "LogMaxTotalBytes";
        public const string RemindAdvanceDays = "RemindAdvanceDays";
        public const string DbSchemaVersion = "DbSchemaVersion";

        public const int DefaultMaxAutoBackupCount = 10;
        public const long DefaultLogMaxTotalBytes = 33554432L; // 32 MB
        public const int DefaultRemindAdvanceDays = 30;
    }

    /// <summary>系统设置（强类型视图）。</summary>
    public class AppSettings
    {
        public int MaxAutoBackupCount { get; set; }
        public long LogMaxTotalBytes { get; set; }
        public int RemindAdvanceDays { get; set; }

        public static AppSettings CreateDefaults()
        {
            return new AppSettings
            {
                MaxAutoBackupCount = AppSettingKeys.DefaultMaxAutoBackupCount,
                LogMaxTotalBytes = AppSettingKeys.DefaultLogMaxTotalBytes,
                RemindAdvanceDays = AppSettingKeys.DefaultRemindAdvanceDays
            };
        }

        public decimal LogMaxTotalMB
        {
            get { return LogMaxTotalBytes / (1024m * 1024m); }
        }
    }
}
