using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EnterpriseLedger.Core;

namespace EnterpriseLedger.Services
{
    public class LogCleanupResult
    {
        public int DeletedFiles { get; set; }
        public long DeletedBytes { get; set; }
        public long RemainingBytes { get; set; }
    }

    /// <summary>
    /// 日志清理：日志目录中所有日志文件总大小超过上限时，按「最旧优先」删除普通日志文件；
    /// 当前正在写入的日志文件即使超过上限也不删除（否则会造成日志丢失 / 句柄占用）。
    /// 清理动作本身会记录到应用日志。
    /// </summary>
    public class LogCleanupService
    {
        public static LogCleanupResult Cleanup(long maxTotalBytes, string logsDir = null)
        {
            var result = new LogCleanupResult();
            string dir = logsDir ?? AppPaths.LogsDir;
            if (!Directory.Exists(dir)) return result;

            FileInfo[] files;
            try
            {
                files = new DirectoryInfo(dir).GetFiles("*.log", SearchOption.TopDirectoryOnly)
                    .Where(f => (f.Attributes & FileAttributes.Directory) == 0)
                    .OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal)
                    .ToArray();
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "枚举日志文件失败");
                return result;
            }

            long total = 0;
            foreach (var f in files) { try { total += f.Length; } catch { } }
            result.RemainingBytes = total;
            if (total <= maxTotalBytes) return result;

            // 只遍历除最新一个之外的日志文件：最新文件是当前正在写入的，
            // 即使前面的文件删除失败（被占用）也绝不能继续删到最新文件。
            for (int i = 0; i < files.Length - 1; i++)
            {
                if (total <= maxTotalBytes) break;
                var f = files[i];
                try
                {
                    long len = f.Length;
                    string name = f.Name;
                    f.Delete();
                    total -= len;
                    result.DeletedFiles++;
                    result.DeletedBytes += len;
                    Logger.Info("日志清理：日志总大小超过上限，已删除最旧日志文件 " + name + "（" + len + " 字节）");
                }
                catch (Exception ex)
                {
                    // 文件被占用等情况跳过，继续尝试较新的文件
                    Logger.Warn(ex, "日志清理：删除日志文件失败 " + f.Name);
                }
            }
            result.RemainingBytes = total;
            if (result.DeletedFiles > 0)
                Logger.Info("日志清理完成：删除 " + result.DeletedFiles + " 个文件，释放 " + result.DeletedBytes + " 字节，剩余 " + total + " 字节（上限 " + maxTotalBytes + " 字节）");
            return result;
        }
    }
}
