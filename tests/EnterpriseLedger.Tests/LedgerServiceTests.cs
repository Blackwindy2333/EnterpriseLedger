using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>业务服务集成测试：真实的 SQLite 文件（临时目录）贯穿 Service → Repository → 数据库全链路。</summary>
    public class LedgerServiceTests
    {
        [Fact]
        public void First_launch_creates_directories_database_and_default_settings()
        {
            using (var t = new TempLedger())
            {
                Assert.True(Directory.Exists(AppPaths.DataDir));
                Assert.True(Directory.Exists(AppPaths.BackupDir));
                Assert.True(Directory.Exists(AppPaths.LogsDir));
                Assert.True(Directory.Exists(AppPaths.ExportDir));
                Assert.True(File.Exists(AppPaths.DbFile));
                Assert.True(new FileInfo(AppPaths.DbFile).Length > 0);

                // 再次初始化是幂等的：不重建、不覆盖已有数据
                Assert.False(DatabaseInitializer.Initialize());

                var s = AppServices.Settings.GetSettings();
                Assert.Equal(10, s.MaxAutoBackupCount);
                Assert.Equal(33554432L, s.LogMaxTotalBytes);
                Assert.Equal(30, s.RemindAdvanceDays);

                Assert.Empty(AppServices.Floors.GetAll());
                Assert.Empty(AppServices.Enterprises.GetAll());
            }
        }

        [Fact]
        public void Enterprise_crud_persists_special_needs_and_blocks_delete_while_contracts_exist()
        {
            using (var t = new TempLedger())
            {
                long eid = Data.NewEnterprise("星海科技有限公司", "需要独立电表、夜间可加班。");
                Assert.True(eid > 0);

                var loaded = AppServices.Enterprises.GetById(eid);
                Assert.Equal("星海科技有限公司", loaded.Name);
                Assert.Equal("张三", loaded.ContactName);
                Assert.Equal("需要独立电表、夜间可加班。", loaded.SpecialNeeds);
                Assert.Equal("测试备注", loaded.Remark);

                loaded.Name = "星海科技（更名）";
                loaded.SpecialNeeds = "更新后的特别需求";
                AppServices.Enterprises.Save(loaded);
                Assert.Equal("星海科技（更名）", AppServices.Enterprises.GetById(eid).Name);
                Assert.Equal("更新后的特别需求", AppServices.Enterprises.GetById(eid).SpecialNeeds);

                var c = new Contract { EnterpriseId = eid, ContractNo = "HT-1", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31) };
                AppServices.Contracts.Save(c, new List<long>());

                var ex = Assert.Throws<BusinessException>(() => AppServices.Enterprises.Delete(eid));
                Assert.Contains("份合同", ex.Message);
                Assert.NotNull(AppServices.Enterprises.GetById(eid));

                AppServices.Contracts.Delete(c.Id);
                AppServices.Enterprises.Delete(eid);
                Assert.Null(AppServices.Enterprises.GetById(eid));
            }
        }

        [Fact]
        public void Enterprise_name_is_required_and_trimmed_with_length_limit()
        {
            using (var t = new TempLedger())
            {
                var empty = Assert.Throws<BusinessException>(() => AppServices.Enterprises.Save(new Enterprise { Name = "   " }));
                Assert.Contains("请填写企业名称", empty.Message);

                var tooLong = Assert.Throws<BusinessException>(() => AppServices.Enterprises.Save(new Enterprise { Name = new string('企', 101) }));
                Assert.Contains("100", tooLong.Message);

                long id = AppServices.Enterprises.Save(new Enterprise { Name = "  正常企业  " });
                Assert.Equal("正常企业", AppServices.Enterprises.GetById(id).Name);
            }
        }

        [Fact]
        public void Floor_and_room_uniqueness_and_delete_guards()
        {
            using (var t = new TempLedger())
            {
                long f1 = Data.NewFloor("一楼", 100m, 50m, 1);
                long f2 = Data.NewFloor("二楼", 0m, 80m, 2);

                var dupFloor = Assert.Throws<BusinessException>(() => Data.NewFloor("一楼"));
                Assert.Contains("已存在", dupFloor.Message);

                var negArea = Assert.Throws<BusinessException>(() => AppServices.Floors.Save(new Floor { Name = "负面积", RentedArea = -1m }));
                Assert.Contains("不能为负数", negArea.Message);

                long r1 = Data.NewRoom(f1, "101");
                long r2 = Data.NewRoom(f1, "102");
                long r3 = Data.NewRoom(f2, "101"); // 不同楼层允许同名

                var dupRoom = Assert.Throws<BusinessException>(() => Data.NewRoom(f1, "101"));
                Assert.Contains("同一楼层下已存在房号", dupRoom.Message);

                var fdel = Assert.Throws<BusinessException>(() => AppServices.Floors.Delete(f1));
                Assert.Contains("个房号", fdel.Message);

                AppServices.Rooms.Delete(r3);
                AppServices.Rooms.Delete(r2);
                var fdel2 = Assert.Throws<BusinessException>(() => AppServices.Floors.Delete(f1));
                Assert.Contains("个房号", fdel2.Message);
                AppServices.Rooms.Delete(r1);
                AppServices.Floors.Delete(f1);

                Assert.Null(AppServices.Floors.GetById(f1));
                Assert.NotNull(AppServices.Floors.GetById(f2));
            }
        }

        [Fact]
        public void Contract_with_multiple_segments_room_conflict_release_and_occupied_room_delete_guard()
        {
            using (var t = new TempLedger())
            {
                long f = Data.NewFloor("三楼", 500m, 100m, 1);
                long r301 = Data.NewRoom(f, "301");
                long r302 = Data.NewRoom(f, "302");
                long a = Data.NewEnterprise("甲企业");
                long b = Data.NewEnterprise("乙企业");
                var start = new DateTime(2026, 1, 1);
                var end = new DateTime(2028, 12, 31);

                long ca1 = Data.NewContract(a, start, end, r301, r302);
                long ca2 = Data.NewContract(a, start, end);            // 同一企业可有多份合同
                long cb1 = Data.NewContract(b, start, end);

                // 房号冲突：被甲企业占用，不能再分配给乙企业
                var conflict = Assert.Throws<BusinessException>(() => Data.NewContract(b, start, end, r301));
                Assert.Contains("301", conflict.Message);
                Assert.Contains("甲企业", conflict.Message);
                Assert.Contains("占用", conflict.Message);

                // 修改合同时同样进行冲突校验（排除自身）
                var loadedB = AppServices.Contracts.GetById(cb1);
                var conflict2 = Assert.Throws<BusinessException>(() => AppServices.Contracts.Save(loadedB, new List<long> { r302 }));
                Assert.Contains("占用", conflict2.Message);

                // 未占用房号可以正常删除；已占用房号不能删除
                var occ = Assert.Throws<BusinessException>(() => AppServices.Rooms.Delete(r301));
                Assert.Contains("占用", occ.Message);

                // 合同详情带出房号与楼层
                var loadedA = AppServices.Contracts.GetById(ca1);
                Assert.Equal(2, loadedA.Rooms.Count);
                Assert.Contains("三楼-301", loadedA.RoomNames);
                Assert.Contains("三楼-302", loadedA.RoomNames);
                Assert.Equal(2, AppServices.Contracts.GetByEnterprise(a).Count);
                Assert.Single(AppServices.Contracts.GetByEnterprise(b));

                // 从甲的合同中移除 301 后，乙企业即可占用
                AppServices.Contracts.Save(loadedA, new List<long> { r302 });
                var reloadedA = AppServices.Contracts.GetById(ca1);
                Assert.Equal("三楼-302", reloadedA.RoomNames);

                AppServices.Contracts.Save(AppServices.Contracts.GetById(cb1), new List<long> { r301 });
                Assert.Equal(cb1, AppServices.Rooms.GetById(r301).CurrentContractId.Value);
                Assert.True(AppServices.Rooms.GetById(r301).IsOccupied);

                // 删除合同会释放房号并可删除房号
                AppServices.Contracts.Delete(cb1);
                Assert.False(AppServices.Rooms.GetById(r301).IsOccupied);
                AppServices.Rooms.Delete(r301);
                Assert.Null(AppServices.Rooms.GetById(r301));
                Assert.NotNull(AppServices.Contracts.GetById(ca2));
            }
        }

        [Fact]
        public void Contract_validation_and_existing_segments_must_stay_inside_contract_period()
        {
            using (var t = new TempLedger())
            {
                long e = Data.NewEnterprise();
                var start = new DateTime(2025, 1, 1);
                var end = new DateTime(2026, 12, 31);

                var badRange = Assert.Throws<BusinessException>(() => AppServices.Contracts.Save(
                    new Contract { EnterpriseId = e, StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2025, 1, 1) }, null));
                Assert.Contains("结束日期不能早于起始日期", badRange.Message);

                var negDeposit = Assert.Throws<BusinessException>(() => AppServices.Contracts.Save(
                    new Contract { EnterpriseId = e, StartDate = start, EndDate = end, Deposit = -1m }, null));
                Assert.Contains("押金不能为负数", negDeposit.Message);

                var negPrice = Assert.Throws<BusinessException>(() => AppServices.Contracts.Save(
                    new Contract { EnterpriseId = e, StartDate = start, EndDate = end, UnitPrice = -0.01m }, null));
                Assert.Contains("单价不能为负数", negPrice.Message);

                long cid = Data.NewContract(e, start, end);
                long sid = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 12, 31), new DateTime(2025, 1, 10), 60000m);

                var c = AppServices.Contracts.GetById(cid);
                c.EndDate = new DateTime(2025, 6, 30);
                var shrink = Assert.Throws<BusinessException>(() => AppServices.Contracts.Save(c, null));
                Assert.Contains("租金段", shrink.Message);
                Assert.Equal(new DateTime(2026, 12, 31), AppServices.Contracts.GetById(cid).EndDate);

                // 延长合同期限不影响已有租金段
                c.EndDate = new DateTime(2027, 12, 31);
                AppServices.Contracts.Save(c, null);
                Assert.Equal(new DateTime(2027, 12, 31), AppServices.Contracts.GetById(cid).EndDate);
                Assert.NotNull(AppServices.Segments.GetById(sid));
            }
        }

        [Fact]
        public void Rent_segment_validation_overlap_and_cannot_lower_due_below_paid()
        {
            using (var t = new TempLedger())
            {
                long e = Data.NewEnterprise();
                long cid = Data.NewContract(e, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31));

                var outside = Assert.Throws<BusinessException>(() => Data.NewSegment(cid, new DateTime(2024, 12, 1), new DateTime(2025, 1, 31), new DateTime(2025, 1, 1), 1000m));
                Assert.Contains("不能早于合同起始日期", outside.Message);

                var outsideEnd = Assert.Throws<BusinessException>(() => Data.NewSegment(cid, new DateTime(2026, 12, 1), new DateTime(2027, 1, 31), new DateTime(2026, 12, 1), 1000m));
                Assert.Contains("不能晚于合同结束日期", outsideEnd.Message);

                var zero = Assert.Throws<BusinessException>(() => Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 6, 30), new DateTime(2025, 1, 1), 0m));
                Assert.Contains("应收金额必须大于 0", zero.Message);

                var negative = Assert.Throws<BusinessException>(() => Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 6, 30), new DateTime(2025, 1, 1), -5m));
                Assert.Contains("应收金额不能为负数", negative.Message);

                long s1 = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 6, 30), new DateTime(2025, 1, 5), 6000m);
                long s2 = Data.NewSegment(cid, new DateTime(2025, 7, 1), new DateTime(2025, 12, 31), new DateTime(2025, 7, 5), 6000m);

                // 交叉重叠（哪怕只重叠一天）也不允许；相邻但不重叠允许
                var overlap = Assert.Throws<BusinessException>(() => Data.NewSegment(cid, new DateTime(2025, 6, 30), new DateTime(2025, 8, 31), new DateTime(2025, 7, 1), 1000m));
                Assert.Contains("重叠", overlap.Message);

                // 同合同不同租金段合法；不同合同各自独立
                Assert.Equal(2, AppServices.Segments.GetByContract(cid).Count);

                AppServices.Payments.Add(s1, new DateTime(2025, 2, 1), 4000m, "第一次", false);

                var seg = AppServices.Segments.GetById(s1);
                seg.AmountDue = 3999m;
                var lower = Assert.Throws<BusinessException>(() => AppServices.Segments.Save(seg));
                Assert.Contains("不能小于已收金额", lower.Message);
                Assert.Contains("4000.00", lower.Message);

                seg.AmountDue = 7000m;
                AppServices.Segments.Save(seg);
                Assert.Equal(7000m, AppServices.Segments.GetById(s1).AmountDue);
                Assert.Equal(4000m, AppServices.Segments.GetById(s1).PaidAmount);
                Assert.Equal(3000m, AppServices.Segments.GetById(s1).UnpaidAmount);

                AppServices.Segments.Delete(s2);
                Assert.Null(AppServices.Segments.GetById(s2));
                Assert.Single(AppServices.Segments.GetByContract(cid));
            }
        }

        [Fact]
        public void Payments_accumulate_overpay_requires_confirmation_and_updates_are_validated()
        {
            using (var t = new TempLedger())
            {
                long e = Data.NewEnterprise();
                long cid = Data.NewContract(e, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31));
                long sid = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31), new DateTime(2025, 1, 5), 12000m);

                var zero = Assert.Throws<BusinessException>(() => AppServices.Payments.Add(sid, new DateTime(2025, 2, 1), 0m, null, false));
                Assert.Contains("收款金额必须大于 0", zero.Message);
                var neg = Assert.Throws<BusinessException>(() => AppServices.Payments.Add(sid, new DateTime(2025, 2, 1), -10m, null, false));
                Assert.Contains("收款金额必须大于 0", neg.Message);

                long p1 = AppServices.Payments.Add(sid, new DateTime(2025, 2, 1), 6000m, "首期", false);
                Assert.Equal(0m, AppServices.Payments.GetOverpayAmount(sid, 6000m, 0));
                Assert.Equal(1m, AppServices.Payments.GetOverpayAmount(sid, 6001m, 0));

                // 超过应收但没有二次确认 → 拒绝且不落账
                var over = Assert.Throws<BusinessException>(() => AppServices.Payments.Add(sid, new DateTime(2025, 3, 1), 8000m, "多付", false));
                Assert.Contains("超出", over.Message);
                Assert.Contains("2000.00", over.Message);
                Assert.Single(AppServices.Payments.GetBySegment(sid));
                Assert.Equal(6000m, AppServices.Segments.GetById(sid).PaidAmount);

                // 用户二次确认后允许保存
                long p2 = AppServices.Payments.Add(sid, new DateTime(2025, 3, 1), 8000m, "多付，已确认", true);
                Assert.True(p2 > 0);
                var seg = AppServices.Segments.GetById(sid);
                Assert.Equal(14000m, seg.PaidAmount);
                Assert.Equal(-2000m, seg.UnpaidAmount);
                Assert.Equal(2, seg.PaymentCount);

                var snap = AppServices.Query.Load();
                var qseg = snap.Segments.First(x => x.Id == sid);
                var st = RentStatusService.Evaluate(qseg, new DateTime(2025, 3, 2), 30);
                Assert.True(st.IsSettled);
                Assert.Contains("已收讫", st.StatusText);
                Assert.Contains("超收", st.StatusText);

                // 修改收款金额：不确认时超收被拒绝；确认后通过
                var payment = AppServices.Payments.GetBySegment(sid).First(x => x.Id == p2);
                payment.Amount = 9000m;
                var updOver = Assert.Throws<BusinessException>(() => AppServices.Payments.Update(payment, false));
                Assert.Contains("修改后实收合计将超过应收金额", updOver.Message);
                Assert.Equal(8000m, AppServices.Payments.GetBySegment(sid).First(x => x.Id == p2).Amount);

                payment.Amount = 9000m;
                AppServices.Payments.Update(payment, true);
                Assert.Equal(15000m, AppServices.Segments.GetById(sid).PaidAmount);

                // 删除多收的流水后，普通追加不再超收
                AppServices.Payments.Delete(p2);
                Assert.Equal(6000m, AppServices.Segments.GetById(sid).PaidAmount);
                AppServices.Payments.Add(sid, new DateTime(2025, 4, 1), 6000m, "第二期", false);
                seg = AppServices.Segments.GetById(sid);
                Assert.Equal(12000m, seg.PaidAmount);
                Assert.Equal(0m, seg.UnpaidAmount);
                Assert.Equal(2, seg.PaymentCount);
                var snap2 = AppServices.Query.Load();
                var st2 = RentStatusService.Evaluate(snap2.Segments.First(x => x.Id == sid), new DateTime(2025, 4, 2), 30);
                Assert.True(st2.IsSettled);
                Assert.Equal("已收讫", st2.ShortStatus);
                Assert.Equal("已收讫（2 笔）", st2.StatusText);
            }
        }

        [Fact]
        public void Deleting_rent_segment_cascades_its_payments_and_deleting_contract_cascades_all()
        {
            using (var t = new TempLedger())
            {
                long f = Data.NewFloor("四楼", 100m, 0m, 1);
                long r = Data.NewRoom(f, "401");
                long e = Data.NewEnterprise();
                long cid = Data.NewContract(e, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31), r);
                long s1 = Data.NewSegment(cid, new DateTime(2025, 1, 1), new DateTime(2025, 12, 31), new DateTime(2025, 1, 5), 6000m);
                long s2 = Data.NewSegment(cid, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), new DateTime(2026, 1, 5), 6000m);
                long p1 = AppServices.Payments.Add(s1, new DateTime(2025, 3, 1), 1000m, "定金", false);
                AppServices.Payments.Add(s1, new DateTime(2025, 4, 1), 2000m, "二期", false);
                long p3 = AppServices.Payments.Add(s2, new DateTime(2026, 3, 1), 3000m, null, false);
                long visit = Data.NewVisit(e, new DateTime(2026, 2, 2), "走访内容");

                AppServices.Segments.Delete(s1);
                Assert.Null(AppServices.Segments.GetById(s1));
                // 级联：租金段下的收款流水随之一并删除
                Assert.Empty(AppServices.Payments.GetBySegment(s1));
                Assert.Equal(1, new EnterpriseLedger.Data.Repositories.PaymentRepository(AppServices.Db).GetAll().Count); // 只剩 s2 的 1 笔

                AppServices.Contracts.Delete(cid);
                Assert.Null(AppServices.Contracts.GetById(cid));
                Assert.Null(AppServices.Segments.GetById(s2));
                Assert.Empty(new EnterpriseLedger.Data.Repositories.PaymentRepository(AppServices.Db).GetAll());

                // 合同级联删除释放房号；走访记录挂在企业上，不随合同删除
                Assert.False(AppServices.Rooms.GetById(r).IsOccupied);
                var v = AppServices.Visits.GetById(visit);
                Assert.NotNull(v);
                Assert.Equal("走访内容", v.Content);
                Assert.Equal(new DateTime(2026, 2, 2), v.VisitDate);

                // 走访记录与企业特别需求均可修改、删除
                v.Content = "二次回访：企业扩租意向明确。";
                AppServices.Visits.Save(v);
                Assert.Equal("二次回访：企业扩租意向明确。", AppServices.Visits.GetByEnterprise(e).Single().Content);
                var emptyContent = Assert.Throws<BusinessException>(() => AppServices.Visits.Save(new VisitRecord { EnterpriseId = e, Content = "  " }));
                Assert.Contains("请填写走访内容", emptyContent.Message);
                AppServices.Visits.Delete(visit);
                Assert.Empty(AppServices.Visits.GetByEnterprise(e));
            }
        }

        [Fact]
        public void Settings_validation_and_persistence()
        {
            using (var t = new TempLedger())
            {
                var bad1 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(new AppSettings { MaxAutoBackupCount = 0, LogMaxTotalBytes = 1024 * 1024, RemindAdvanceDays = 30 }));
                Assert.Contains("1 ~ 999", bad1.Message);
                var bad2 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(new AppSettings { MaxAutoBackupCount = 10, LogMaxTotalBytes = 1024, RemindAdvanceDays = 30 }));
                Assert.Contains("日志上限不能小于 1 MB", bad2.Message);
                var bad3 = Assert.Throws<BusinessException>(() => AppServices.Settings.Save(new AppSettings { MaxAutoBackupCount = 10, LogMaxTotalBytes = 1024 * 1024, RemindAdvanceDays = 366 }));
                Assert.Contains("0 ~ 365", bad3.Message);

                AppServices.Settings.Save(new AppSettings { MaxAutoBackupCount = 3, LogMaxTotalBytes = 5 * 1024 * 1024, RemindAdvanceDays = 15 });
                var s = new SettingService(AppServices.Db).GetSettings();
                Assert.Equal(3, s.MaxAutoBackupCount);
                Assert.Equal(5 * 1024 * 1024L, s.LogMaxTotalBytes);
                Assert.Equal(15, s.RemindAdvanceDays);
            }
        }
    }
}
