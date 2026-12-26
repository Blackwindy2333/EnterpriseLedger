using System;
using System.Collections.Generic;
using System.IO;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data;
using EnterpriseLedger.Models;

namespace EnterpriseLedger.Tests
{
    /// <summary>
    /// 隔离测试环境：每个测试使用独立的临时目录作为程序基准目录，
    /// 通过 AppPaths.OverrideBaseDir 重定向全部运行时文件（Data / Backup / Logs / Export），
    /// 不会碰到真实安装目录下的台账数据库。Dispose 时删除临时目录。
    /// </summary>
    internal sealed class TempLedger : IDisposable
    {
        public string Root { get; private set; }

        public TempLedger(bool initialize = true)
        {
            Root = Path.Combine(Path.GetTempPath(), "EnterpriseLedgerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            AppPaths.OverrideBaseDir(Root);
            AppServices.ResetForTests();
            if (initialize)
            {
                AppPaths.EnsureDirectories();
                DatabaseInitializer.Initialize();
            }
        }

        public void Dispose()
        {
            AppServices.ResetForTests();
            AppPaths.OverrideBaseDir(null);
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
            }
            catch
            {
                // 临时目录清理失败不影响测试结论（文件句柄可能延迟释放）。
            }
        }
    }

    /// <summary>测试数据工厂：全部走业务服务写入，保证经过与应用相同的校验与持久化路径。</summary>
    internal static class Data
    {
        public static long NewEnterprise(string name = "测试企业", string specialNeeds = null)
        {
            return AppServices.Enterprises.Save(new Enterprise
            {
                Name = name,
                ContactName = "张三",
                ContactPhone = "13800000001",
                LegalPerson = "李四",
                LegalPhone = "13900000002",
                SpecialNeeds = specialNeeds,
                Remark = "测试备注"
            });
        }

        public static long NewFloor(string name, decimal rentedArea = 0m, decimal vacantArea = 0m, int sortOrder = 0)
        {
            return AppServices.Floors.Save(new Floor
            {
                Name = name,
                RentedArea = rentedArea,
                VacantArea = vacantArea,
                SortOrder = sortOrder
            });
        }

        public static long NewRoom(long floorId, string name)
        {
            return AppServices.Rooms.Save(new Room { FloorId = floorId, Name = name });
        }

        public static long NewContract(long enterpriseId, DateTime start, DateTime end, params long[] roomIds)
        {
            return AppServices.Contracts.Save(new Contract
            {
                EnterpriseId = enterpriseId,
                ContractNo = "HT-TEST-001",
                StartDate = start,
                EndDate = end,
                Deposit = 10000m,
                UnitPrice = 2.5m,
                Remark = "合同备注"
            }, new List<long>(roomIds));
        }

        public static long NewSegment(long contractId, DateTime periodStart, DateTime periodEnd, DateTime dueDate, decimal amountDue, string remark = null)
        {
            return AppServices.Segments.Save(new RentSegment
            {
                ContractId = contractId,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                DueDate = dueDate,
                AmountDue = amountDue,
                Remark = remark
            });
        }

        public static long NewVisit(long enterpriseId, DateTime? visitDate, string content = "上门走访，了解经营情况。")
        {
            return AppServices.Visits.Save(new VisitRecord
            {
                EnterpriseId = enterpriseId,
                VisitDate = visitDate,
                Content = content
            });
        }
    }
}
