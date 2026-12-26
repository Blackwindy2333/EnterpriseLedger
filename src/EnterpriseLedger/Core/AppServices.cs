using System;
using EnterpriseLedger.Services;

namespace EnterpriseLedger.Core
{
    /// <summary>
    /// 组合根：全局唯一的 DbContext 及服务工厂（所有窗体通过这里取得服务，便于测试替换路径）。
    /// </summary>
    public static class AppServices
    {
        private static DbContext _db;

        public static DbContext Db
        {
            get
            {
                if (_db == null) _db = new DbContext();
                return _db;
            }
        }

        public static void ResetForTests()
        {
            if (_db != null) _db.Suspended = false;
            _db = null;
        }

        public static SettingService Settings { get { return new SettingService(Db); } }
        public static FloorService Floors { get { return new FloorService(Db); } }
        public static RoomService Rooms { get { return new RoomService(Db); } }
        public static EnterpriseService Enterprises { get { return new EnterpriseService(Db); } }
        public static ContractService Contracts { get { return new ContractService(Db); } }
        public static RentSegmentService Segments { get { return new RentSegmentService(Db); } }
        public static PaymentService Payments { get { return new PaymentService(Db); } }
        public static VisitService Visits { get { return new VisitService(Db); } }
        public static LedgerQueryService Query { get { return new LedgerQueryService(Db); } }
        public static ReminderService Reminders { get { return new ReminderService(Db); } }
        public static SummaryService Summary { get { return new SummaryService(Db); } }
        public static BackupService Backups { get { return new BackupService(Db); } }
        public static ExcelExportService Export { get { return new ExcelExportService(Db); } }
    }
}
