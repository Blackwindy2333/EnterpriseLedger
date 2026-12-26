using System;
using System.IO;
using EnterpriseLedger.Services;
using Xunit;

namespace EnterpriseLedger.Tests
{
    /// <summary>日志清理：超上限时按最旧优先删除、仅处理 .log、至少保留最新一份。</summary>
    public class LogCleanupTests : IDisposable
    {
        private readonly string _dir;

        public LogCleanupTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "EnterpriseLedgerLogTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        /// <summary>在独立目录里写一个指定大小、指定修改时间的文件，返回完整路径。</summary>
        private string MakeFile(string name, int bytes, DateTime lastWriteUtc)
        {
            string path = Path.Combine(_dir, name);
            string sub = Path.GetDirectoryName(path);
            if (!Directory.Exists(sub)) Directory.CreateDirectory(sub);
            File.WriteAllBytes(path, new byte[bytes]);
            File.SetLastWriteTimeUtc(path, lastWriteUtc);
            return path;
        }

        [Fact]
        public void Deletes_oldest_log_files_until_total_is_within_limit_and_ignores_other_files()
        {
            DateTime now = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
            string oldest = MakeFile("a.log", 400, now.AddDays(-3));
            string middle = MakeFile("b.log", 400, now.AddDays(-2));
            string newest = MakeFile("c.log", 400, now.AddDays(-1));
            string readme = MakeFile("readme.txt", 5000, now.AddDays(-4));
            string subLog = MakeFile(Path.Combine("sub", "deep.log"), 400, now.AddDays(-10));

            LogCleanupResult r = LogCleanupService.Cleanup(1000, _dir);

            Assert.Equal(1, r.DeletedFiles);
            Assert.Equal(400L, r.DeletedBytes);
            Assert.Equal(800L, r.RemainingBytes);
            Assert.False(File.Exists(oldest));
            Assert.True(File.Exists(middle));
            Assert.True(File.Exists(newest));
            // 非 .log 文件与子目录中的日志不参与清理
            Assert.True(File.Exists(readme));
            Assert.True(File.Exists(subLog));

            // 剩余总大小没有超过上限 → 再清理一次不应有任何删除
            LogCleanupResult r2 = LogCleanupService.Cleanup(1000, _dir);
            Assert.Equal(0, r2.DeletedFiles);
            Assert.Equal(0L, r2.DeletedBytes);
            Assert.Equal(800L, r2.RemainingBytes);
            Assert.True(File.Exists(middle));
            Assert.True(File.Exists(newest));
        }

        [Fact]
        public void Stops_after_deleting_enough_files_when_one_file_fits_exactly()
        {
            DateTime now = new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);
            string a = MakeFile("1.log", 300, now.AddHours(-3));
            string b = MakeFile("2.log", 300, now.AddHours(-2));
            string c = MakeFile("3.log", 300, now.AddHours(-1));

            LogCleanupResult r = LogCleanupService.Cleanup(600, _dir);

            Assert.Equal(1, r.DeletedFiles);
            Assert.Equal(300L, r.DeletedBytes);
            Assert.Equal(600L, r.RemainingBytes);
            Assert.False(File.Exists(a));
            Assert.True(File.Exists(b));
            Assert.True(File.Exists(c));
        }

        [Fact]
        public void Always_keeps_the_newest_log_file_even_if_it_alone_exceeds_the_limit_and_never_throws()
        {
            DateTime now = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);
            string x = MakeFile("x.log", 500, now.AddMinutes(-30));
            string y = MakeFile("y.log", 500, now.AddMinutes(-20));
            string z = MakeFile("z.log", 500, now.AddMinutes(-10));

            LogCleanupResult r = LogCleanupService.Cleanup(100, _dir);

            Assert.Equal(2, r.DeletedFiles);
            Assert.Equal(1000L, r.DeletedBytes);
            Assert.Equal(500L, r.RemainingBytes);
            Assert.False(File.Exists(x));
            Assert.False(File.Exists(y));
            Assert.True(File.Exists(z));

            // 只剩一个文件时调用清理：绝不删除它
            LogCleanupResult r2 = LogCleanupService.Cleanup(1, _dir);
            Assert.Equal(0, r2.DeletedFiles);
            Assert.Equal(500L, r2.RemainingBytes);
            Assert.True(File.Exists(z));
        }

        [Fact]
        public void Empty_or_missing_directory_returns_zero_result()
        {
            LogCleanupResult empty = LogCleanupService.Cleanup(1024, _dir);
            Assert.Equal(0, empty.DeletedFiles);
            Assert.Equal(0L, empty.DeletedBytes);
            Assert.Equal(0L, empty.RemainingBytes);

            LogCleanupResult missing = LogCleanupService.Cleanup(1024, Path.Combine(_dir, "not-exists"));
            Assert.Equal(0, missing.DeletedFiles);
            Assert.Equal(0L, missing.DeletedBytes);
            Assert.Equal(0L, missing.RemainingBytes);
        }
    }
}
