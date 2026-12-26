using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using EnterpriseLedger.Core;
using EnterpriseLedger.Data;
using EnterpriseLedger.Data.Repositories;
using EnterpriseLedger.Models;
using EnterpriseLedger.Services;
using EnterpriseLedger.UI;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>
    /// 全量代码审查问题修复后的回归守卫：
    /// 合同保存原子性、数据库版本守卫与迁移前备份、收款金额舍入、设置单事务保存、
    /// 日志清理不删最新文件、年度收款边界、DPI 附属指标缩放、提醒中心跳转。
    /// </summary>
    public class ReviewRegressionTests
    {
        // ---------- 1. 合同主表与房号关联必须同一事务 ----------

        [Fact]
        public void Contract_save_rolls_back_contract_and_room_links_when_room_assignment_fails()
        {
            using (var ledger = new TempLedger())
            {
                long ent = Data.NewEnterprise();
                long floor = Data.NewFloor("1F");
                long room1 = Data.NewRoom(floor, "101");
                long room2 = Data.NewRoom(floor, "102");
                const string triggerSql =
                    "CREATE TRIGGER trg_fail_contractroom BEFORE INSERT ON ContractRoom " +
                    "BEGIN SELECT RAISE(ABORT, 'simulated room link failure'); END;";

                // 新增：合同主表已插入、房号关联失败 → 必须整体回滚，不留半成品合同，调用方重试仍按新增处理
                AppServices.Db.ExecuteNonQuery(triggerSql);
                var created = new Contract
                {
                    EnterpriseId = ent,
                    ContractNo = "HT-ROLLBACK",
                    StartDate = new DateTime(2026, 1, 1),
                    EndDate = new DateTime(2026, 12, 31),
                    Deposit = 1000m,
                    UnitPrice = 2.5m
                };
                Assert.ThrowsAny<Exception>(() => AppServices.Contracts.Save(created, new List<long> { room1 }));
                Assert.Equal(0L, created.Id);
                Assert.Equal(0L, Convert.ToInt64(AppServices.Db.ExecuteScalar("SELECT COUNT(*) FROM Contract")));
                Assert.Equal(0L, Convert.ToInt64(AppServices.Db.ExecuteScalar("SELECT COUNT(*) FROM ContractRoom")));

                // 准备一份已存在的合同（房号 room1）
                AppServices.Db.ExecuteNonQuery("DROP TRIGGER trg_fail_contractroom;");
                long contractId = Data.NewContract(ent, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), room1);

                // 修改：合同主表已 UPDATE、房号重新分配失败 → 合同字段与旧房号关联都保持原值
                AppServices.Db.ExecuteNonQuery(triggerSql);
                var existing = AppServices.Contracts.GetById(contractId);
                existing.ContractNo = "HT-CHANGED";
                existing.Deposit = 99999m;
                Assert.ThrowsAny<Exception>(() => AppServices.Contracts.Save(existing, new List<long> { room2 }));

                var after = AppServices.Contracts.GetById(contractId);
                Assert.Equal("HT-TEST-001", after.ContractNo);
                Assert.Equal(10000m, after.Deposit);
                Assert.Single(after.Rooms);
                Assert.Equal(room1, after.Rooms[0].Id);
                Assert.Equal(1L, Convert.ToInt64(AppServices.Db.ExecuteScalar("SELECT COUNT(*) FROM ContractRoom WHERE ContractId=" + contractId + " AND IsCurrent=1")));

                // 移除故障注入后可正常保存（无需重新加载）
                AppServices.Db.ExecuteNonQuery("DROP TRIGGER trg_fail_contractroom;");
                after.ContractNo = "HT-CHANGED";
                AppServices.Contracts.Save(after, new List<long> { room2 });
                var final = AppServices.Contracts.GetById(contractId);
                Assert.Equal("HT-CHANGED", final.ContractNo);
                Assert.Single(final.Rooms);
                Assert.Equal(room2, final.Rooms[0].Id);
            }
        }

        // ---------- 2. 数据库结构版本守卫与迁移前备份回调 ----------

        [Fact]
        public void Initialize_refuses_newer_schema_version_and_unversioned_old_database()
        {
            using (var ledger = new TempLedger())
            {
                // 程序比数据库旧：拒绝打开，而不是带着未知结构继续读写
                AppServices.Db.ExecuteNonQuery("PRAGMA user_version = 99");
                var newer = Assert.Throws<BusinessException>(() => DatabaseInitializer.Initialize());
                Assert.Contains("高于", newer.Message);

                // 老库但缺版本号：不能当成新库重新建表
                AppServices.Db.ExecuteNonQuery("PRAGMA user_version = 0");
                var unknown = Assert.Throws<BusinessException>(() => DatabaseInitializer.Initialize());
                Assert.Contains("无法判断结构版本", unknown.Message);
            }
        }

        [Fact]
        public void Initialize_invokes_beforeMigration_only_when_existing_database_needs_upgrade()
        {
            // 1) 已是最新版本：不触发迁移前备份
            using (var ledger = new TempLedger())
            {
                bool called = false;
                Assert.False(DatabaseInitializer.Initialize(delegate { called = true; }));
                Assert.False(called);
            }

            // 2) 已存在、无表、user_version=0 的旧库文件：迁移前先调用回调，随后执行 V1
            using (var ledger = new TempLedger(false))
            {
                AppPaths.EnsureDirectories();
                AppServices.Db.ExecuteNonQuery("PRAGMA user_version = 0");
                bool called = false;
                bool isNew = DatabaseInitializer.Initialize(delegate { called = true; });
                Assert.False(isNew);
                Assert.True(called);
                Assert.Equal(1L, Convert.ToInt64(AppServices.Db.ExecuteScalar("PRAGMA user_version")));
                Assert.Equal(1L, Convert.ToInt64(AppServices.Db.ExecuteScalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Enterprise'")));
            }

            // 3) 备份回调失败（如磁盘满）：迁移必须中止，库保持原样
            using (var ledger = new TempLedger(false))
            {
                AppPaths.EnsureDirectories();
                AppServices.Db.ExecuteNonQuery("PRAGMA user_version = 0");
                Assert.Throws<InvalidOperationException>(() => DatabaseInitializer.Initialize(delegate { throw new InvalidOperationException("backup failed"); }));
                Assert.Equal(0L, Convert.ToInt64(AppServices.Db.ExecuteScalar("PRAGMA user_version")));
                Assert.Equal(0L, Convert.ToInt64(AppServices.Db.ExecuteScalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Enterprise'")));
            }
        }

        // ---------- 3. 收款金额：先四舍五入到分、再校验大于 0 ----------

        [Fact]
        public void Payment_add_and_update_reject_amounts_that_round_to_zero()
        {
            using (var ledger = new TempLedger())
            {
                long ent = Data.NewEnterprise();
                long contract = Data.NewContract(ent, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
                long seg = Data.NewSegment(contract, new DateTime(2026, 1, 1), new DateTime(2026, 1, 31), new DateTime(2026, 1, 5), 1000m);

                // 0.004 元四舍五入后为 0.00：应明确拒绝且不写入任何记录
                var ex = Assert.Throws<BusinessException>(() => AppServices.Payments.Add(seg, new DateTime(2026, 1, 5), 0.004m, "不足一分", false));
                Assert.Contains("0.01", ex.Message);
                Assert.Empty(AppServices.Payments.GetBySegment(seg));

                // 0.01 元正常写入
                long pid = AppServices.Payments.Add(seg, new DateTime(2026, 1, 5), 0.01m, "一分", false);
                var saved = AppServices.Payments.GetBySegment(seg);
                Assert.Single(saved);
                Assert.Equal(pid, saved[0].Id);
                Assert.Equal(0.01m, saved[0].Amount);

                // 修改为 0.004：同样拒绝，原 0.01 元保持不变
                saved[0].Amount = 0.004m;
                Assert.Throws<BusinessException>(() => AppServices.Payments.Update(saved[0], false));
                var after = AppServices.Payments.GetBySegment(seg);
                Assert.Single(after);
                Assert.Equal(0.01m, after[0].Amount);
            }
        }

        // ---------- 4. 系统设置：先校验、再在单事务里写入 ----------

        [Fact]
        public void Settings_save_validates_before_writing_and_keeps_old_values_on_failure()
        {
            using (var ledger = new TempLedger())
            {
                var svc = AppServices.Settings;
                var initial = svc.GetSettings();

                // 非法上限：一个字段都不应被写入（不能出现备份数量已改、日志上限未改的半更新）
                var bad = new AppSettings { MaxAutoBackupCount = 5, LogMaxTotalBytes = 99999L * 1024 * 1024, RemindAdvanceDays = 10 };
                Assert.Throws<BusinessException>(() => svc.Save(bad));
                var afterBad = svc.GetSettings();
                Assert.Equal(initial.MaxAutoBackupCount, afterBad.MaxAutoBackupCount);
                Assert.Equal(initial.LogMaxTotalBytes, afterBad.LogMaxTotalBytes);
                Assert.Equal(initial.RemindAdvanceDays, afterBad.RemindAdvanceDays);

                // 合法保存三项一起生效
                svc.Save(new AppSettings { MaxAutoBackupCount = 5, LogMaxTotalBytes = 2L * 1024 * 1024, RemindAdvanceDays = 10 });
                var saved = svc.GetSettings();
                Assert.Equal(5, saved.MaxAutoBackupCount);
                Assert.Equal(2L * 1024 * 1024, saved.LogMaxTotalBytes);
                Assert.Equal(10, saved.RemindAdvanceDays);

                // 第三项非法：前两项的新值也不能落库
                var bad2 = new AppSettings { MaxAutoBackupCount = 7, LogMaxTotalBytes = 2L * 1024 * 1024, RemindAdvanceDays = 999 };
                Assert.Throws<BusinessException>(() => svc.Save(bad2));
                var afterBad2 = svc.GetSettings();
                Assert.Equal(5, afterBad2.MaxAutoBackupCount);
                Assert.Equal(2L * 1024 * 1024, afterBad2.LogMaxTotalBytes);
                Assert.Equal(10, afterBad2.RemindAdvanceDays);

                // 设置日志上限为 1 MB 以下（0.5 MB）应被拒绝，原值保留
                var bad3 = new AppSettings { MaxAutoBackupCount = 5, LogMaxTotalBytes = 1024L * 1024 / 2, RemindAdvanceDays = 10 };
                Assert.Throws<BusinessException>(() => svc.Save(bad3));
                Assert.Equal(2L * 1024 * 1024, svc.GetSettings().LogMaxTotalBytes);
            }
        }

        // ---------- 5. 日志清理：前面的文件删不掉时也绝不删最新日志 ----------

        [Fact]
        public void Log_cleanup_never_deletes_newest_file_even_when_older_file_cannot_be_deleted()
        {
            using (var ledger = new TempLedger())
            {
                string dir = Path.Combine(ledger.Root, "logtest");
                Directory.CreateDirectory(dir);
                string oldFile = Path.Combine(dir, "ledger-2026-01-01.log");
                string midFile = Path.Combine(dir, "ledger-2026-01-02.log");
                string newestFile = Path.Combine(dir, "ledger-2026-01-03.log");
                File.WriteAllBytes(oldFile, new byte[400]);
                File.WriteAllBytes(midFile, new byte[400]);
                File.WriteAllBytes(newestFile, new byte[400]);
                DateTime now = DateTime.UtcNow;
                File.SetLastWriteTimeUtc(oldFile, now.AddHours(-3));
                File.SetLastWriteTimeUtc(midFile, now.AddHours(-2));
                File.SetLastWriteTimeUtc(newestFile, now.AddHours(-1));

                LogCleanupResult result;
                using (var hold = new FileStream(oldFile, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    // 总大小 1200 > 上限 800：最旧文件被占用删不掉，删掉中间的即可降到 800
                    result = LogCleanupService.Cleanup(800, dir);
                }

                Assert.Equal(1, result.DeletedFiles);
                Assert.Equal(400L, result.DeletedBytes);
                Assert.Equal(800L, result.RemainingBytes);
                Assert.False(File.Exists(midFile));
                Assert.True(File.Exists(oldFile), "被占用而删除失败的最旧日志应保留");
                Assert.True(File.Exists(newestFile), "最新（正在写入）的日志在任何情况下都不应被清理");
            }
        }

        // ---------- 6. 按年收款流水：自然年半开区间边界 ----------

        [Fact]
        public void Payment_repository_GetByYear_uses_exact_calendar_year_range()
        {
            using (var ledger = new TempLedger())
            {
                long ent = Data.NewEnterprise();
                long contract = Data.NewContract(ent, new DateTime(2025, 1, 1), new DateTime(2026, 12, 31));
                long seg = Data.NewSegment(contract, new DateTime(2025, 12, 1), new DateTime(2026, 1, 31), new DateTime(2026, 1, 5), 1000m);

                long id2025 = AppServices.Payments.Add(seg, new DateTime(2025, 12, 31), 100m, "跨年前", false);
                long id2026 = AppServices.Payments.Add(seg, new DateTime(2026, 1, 1), 200m, "跨年后", false);

                var repo = new PaymentRepository(AppServices.Db);
                var p2025 = repo.GetByYear(2025);
                Assert.Single(p2025);
                Assert.Equal(id2025, p2025[0].Id);

                var p2026 = repo.GetByYear(2026);
                Assert.Single(p2026);
                Assert.Equal(id2026, p2026[0].Id);
            }
        }

        // ---------- 7. 高 DPI：SplitContainer 与 DataGridView 的“非自动缩放”指标 ----------

        [Fact]
        public void Theme_dpi_metrics_scale_splitcontainer_and_grid_dimensions()
        {
            Exception error = null;
            var thread = new Thread(delegate()
            {
                try
                {
                    using (var form = new Form())
                    {
                        var sc = new SplitContainer();
                        sc.Size = new Size(2400, 600);
                        sc.SplitterWidth = 12;
                        sc.Panel1MinSize = 300;
                        sc.Panel2MinSize = 500;
                        sc.SplitterDistance = 390;
                        var g = new DataGridView();
                        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                        g.ColumnHeadersHeight = 34;
                        g.RowTemplate.Height = 30;
                        form.Controls.Add(sc);
                        form.Controls.Add(g);

                        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
                        var metricType = typeof(Theme).GetNestedType("DpiMetrics", flags);
                        Assert.NotNull(metricType);
                        var list = Activator.CreateInstance(typeof(List<>).MakeGenericType(metricType));
                        var collect = typeof(Theme).GetMethod("CollectDpiMetrics", flags);
                        var apply = typeof(Theme).GetMethod("ApplyDpiMetrics", flags);
                        Assert.NotNull(collect);
                        Assert.NotNull(apply);
                        collect.Invoke(null, new object[] { form, list });
                        apply.Invoke(null, new object[] { list, 2.0 });

                        // 200%：390→780、300→600、500→1000、34→68、30→60
                        Assert.Equal(780, sc.SplitterDistance);
                        Assert.Equal(600, sc.Panel1MinSize);
                        Assert.Equal(1000, sc.Panel2MinSize);
                        Assert.Equal(68, g.ColumnHeadersHeight);
                        Assert.Equal(60, g.RowTemplate.Height);
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(15000), "DPI 指标缩放测试超时");
            if (error != null) throw new Exception("DPI 指标缩放测试失败：" + error, error);
        }

        // ---------- 8. 提醒中心：以用户最后操作的那张表为准，不再总取红色预警第一行 ----------

        [Fact]
        public void ReminderForm_jump_uses_the_grid_the_user_last_focused()
        {
            using (var ledger = new TempLedger())
            {
                Exception error = null;
                var thread = new Thread(delegate()
                {
                    try
                    {
                        var bundle = new ReminderBundle();
                        bundle.RentReminders.Add(new ReminderItem
                        {
                            Type = ReminderType.Rent, EnterpriseId = 11, EnterpriseName = "预警企业", Title = "租金逾期",
                            Detail = "已逾期 3 天", TargetDate = new DateTime(2026, 1, 1), Days = -3, IsAlert = true
                        });
                        bundle.RentReminders.Add(new ReminderItem
                        {
                            Type = ReminderType.Rent, EnterpriseId = 22, EnterpriseName = "普通企业", Title = "租金待交",
                            Detail = "还有 5 天到期", TargetDate = new DateTime(2026, 1, 9), Days = 5, IsAlert = false
                        });

                        long jumped = 0;
                        using (var rf = new ReminderForm(bundle, delegate(long eid) { jumped = eid; }))
                        {
                            rf.Show();
                            Application.DoEvents();
                            try
                            {
                                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                                var alert = (DataGridView)typeof(ReminderForm).GetField("_gridAlert", flags).GetValue(rf);
                                var normal = (DataGridView)typeof(ReminderForm).GetField("_gridNormal", flags).GetValue(rf);
                                var btn = (Button)typeof(ReminderForm).GetField("_btnJump", flags).GetValue(rf);
                                Assert.NotNull(alert);
                                Assert.NotNull(normal);
                                Assert.NotNull(btn);
                                Assert.Equal(1, alert.Rows.Count);
                                Assert.Equal(1, normal.Rows.Count);

                                // 用户焦点进入普通提醒表并选中其第一行
                                typeof(Control).GetMethod("OnEnter", BindingFlags.Instance | BindingFlags.NonPublic)
                                    .Invoke(normal, new object[] { EventArgs.Empty });
                                normal.CurrentCell = normal.Rows[0].Cells[0];
                                btn.PerformClick();

                                // 必须跳到普通提醒对应的企业 22，而不是红色预警第一条的企业 11
                                Assert.Equal(22L, jumped);
                            }
                            finally
                            {
                                if (!rf.IsDisposed) rf.Close();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.IsBackground = true;
                thread.Start();
                Assert.True(thread.Join(15000), "提醒中心跳转测试超时");
                if (error != null) throw new Exception("提醒中心跳转测试失败：" + error, error);
            }
        }
    }
}
