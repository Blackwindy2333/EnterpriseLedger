using System;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Services
{
    /// <summary>系统设置读写与范围校验。</summary>
    public class SettingService
    {
        private readonly DbContext _db;
        private readonly AppSettingRepository _repo;

        public SettingService(DbContext db)
        {
            _db = db;
            _repo = new AppSettingRepository(db);
        }

        public int GetMaxAutoBackupCount()
        {
            string s = _repo.Get(AppSettingKeys.MaxAutoBackupCount);
            int v;
            if (!int.TryParse(s, out v) || v < 1) return AppSettingKeys.DefaultMaxAutoBackupCount;
            return v;
        }

        public long GetLogMaxTotalBytes()
        {
            string s = _repo.Get(AppSettingKeys.LogMaxTotalBytes);
            long v;
            if (!long.TryParse(s, out v) || v < 1024) return AppSettingKeys.DefaultLogMaxTotalBytes;
            return v;
        }

        public int GetRemindAdvanceDays()
        {
            string s = _repo.Get(AppSettingKeys.RemindAdvanceDays);
            int v;
            if (!int.TryParse(s, out v) || v < 0) return AppSettingKeys.DefaultRemindAdvanceDays;
            if (v > 365) return 365;
            return v;
        }

        public AppSettings GetSettings()
        {
            return new AppSettings
            {
                MaxAutoBackupCount = GetMaxAutoBackupCount(),
                LogMaxTotalBytes = GetLogMaxTotalBytes(),
                RemindAdvanceDays = GetRemindAdvanceDays()
            };
        }

        public static void Validate(AppSettings s)
        {
            if (s.MaxAutoBackupCount < 1 || s.MaxAutoBackupCount > 999)
                throw new BusinessException("最大自动备份数量必须在 1 ~ 999 之间。");
            if (s.LogMaxTotalBytes < 1L * 1024 * 1024)
                throw new BusinessException("日志上限不能小于 1 MB。");
            if (s.LogMaxTotalBytes > 1024L * 1024 * 1024)
                throw new BusinessException("日志上限不能大于 1024 MB。");
            if (s.RemindAdvanceDays < 0 || s.RemindAdvanceDays > 365)
                throw new BusinessException("提前提醒天数必须在 0 ~ 365 之间。");
        }

        public void Save(AppSettings s)
        {
            // 先把换算结果写回再做范围校验：超出上限的输入（如 99999 MB）不会先溢出成非法值。
            decimal bytes = Math.Round(s.LogMaxTotalMB, 0) * 1024m * 1024m;
            if (bytes > long.MaxValue) throw new BusinessException("日志上限不能大于 1024 MB。");
            s.LogMaxTotalBytes = (long)bytes;
            Validate(s);
            _repo.SetMany(new[]
            {
                new System.Collections.Generic.KeyValuePair<string, string>(AppSettingKeys.MaxAutoBackupCount, s.MaxAutoBackupCount.ToString()),
                new System.Collections.Generic.KeyValuePair<string, string>(AppSettingKeys.LogMaxTotalBytes, s.LogMaxTotalBytes.ToString()),
                new System.Collections.Generic.KeyValuePair<string, string>(AppSettingKeys.RemindAdvanceDays, s.RemindAdvanceDays.ToString())
            });
            Logger.Info("修改系统设置：最大自动备份数量=" + s.MaxAutoBackupCount +
                        "，日志上限=" + s.LogMaxTotalMB.ToString("0.##") + " MB" +
                        "，提前提醒天数=" + s.RemindAdvanceDays);
        }
    }
}
