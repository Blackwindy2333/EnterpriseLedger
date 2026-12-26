using System;
using System.Collections.Generic;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Utils;

namespace EnterpriseLedger.Services
{
    /// <summary>
    /// 年度汇总：各楼层面积/入驻率来自 Floor 的已租/空置手动值（decimal 相加，不取 SQL SUM）；
    /// 年度收租总额 = 收款日期落在该自然年内的全部收款流水之和（C# decimal 累加）。
    /// </summary>
    public class SummaryService
    {
        private readonly DbContext _db;
        public SummaryService(DbContext db) { _db = db; }

        public SummaryResult Build(int year)
        {
            var floors = new FloorRepository(_db).GetAll();
            var payments = new PaymentRepository(_db).GetByYear(year);
            return Build(year, floors, payments);
        }

        public static SummaryResult Build(int year, List<Floor> floors, List<Payment> paymentsOfYear)
        {
            var result = new SummaryResult { Year = year };
            decimal totalRented = 0m, totalVacant = 0m;
            if (floors != null)
            {
                foreach (var f in floors)
                {
                    var row = new FloorSummary
                    {
                        FloorName = f.Name,
                        RentedArea = f.RentedArea,
                        VacantArea = f.VacantArea
                    };
                    result.Floors.Add(row);
                    totalRented += f.RentedArea;
                    totalVacant += f.VacantArea;
                }
            }
            result.BuildingTotal = new FloorSummary
            {
                FloorName = "全楼合计",
                RentedArea = totalRented,
                VacantArea = totalVacant
            };

            decimal sum = 0m;
            int count = 0;
            if (paymentsOfYear != null)
            {
                foreach (var p in paymentsOfYear)
                {
                    sum += p.Amount;
                    count++;
                }
            }
            result.YearRentTotal = MoneyHelper.Round2(sum);
            result.YearPaymentCount = count;
            return result;
        }
    }
}
