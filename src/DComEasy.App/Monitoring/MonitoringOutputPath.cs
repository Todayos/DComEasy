using System.Globalization;
using System.Text;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed record MonitoringOutputPaths(
    string EventDirectory,
    string PdfPath,
    string CsvPath);

public static class MonitoringOutputPath
{
    private const int MaximumSegmentLength = 80;
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static MonitoringOutputPaths CreateUnique(MonitoringEventSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshot.OutputDirectory);
        var root = Path.GetFullPath(snapshot.OutputDirectory);
        Directory.CreateDirectory(root);
        var taskDirectory = Path.Combine(root, SanitizeSegment(snapshot.TaskName));
        Directory.CreateDirectory(taskDirectory);

        var localTrigger = snapshot.Trigger.TriggeredAtUtc.ToLocalTime();
        var baseName = localTrigger.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        var millisecondName = localTrigger.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
        var eventDirectory = Reserve(taskDirectory, baseName, millisecondName);
        EnsureBelow(root, eventDirectory);
        return new MonitoringOutputPaths(eventDirectory,
            Path.Combine(eventDirectory, "监测报告.pdf"),
            Path.Combine(eventDirectory, "采样数据.csv"));
    }

    public static void ValidateConfiguration(MonitoringTaskDraft task, MonitoringTaskDraft? previous,
        IReadOnlyList<MonitoringTaskDraft> existing)
    {
        if (string.IsNullOrWhiteSpace(task.OutputDirectory)) return;
        string Archive(MonitoringTaskDraft item) => Path.GetFullPath(Path.Combine(item.OutputDirectory, SanitizeSegment(item.Name)));
        var path = Archive(task);
        if (existing.Any(item => item.TaskId != task.TaskId && !string.IsNullOrWhiteSpace(item.OutputDirectory)
            && string.Equals(Archive(item), path, StringComparison.OrdinalIgnoreCase)))
            throw new IOException($"报告目录已由其他任务使用：{path}");
        var same = previous is not null && !string.IsNullOrWhiteSpace(previous.OutputDirectory)
            && string.Equals(Archive(previous), path, StringComparison.OrdinalIgnoreCase);
        if (File.Exists(path) || (!same && Directory.Exists(path)))
            throw new IOException($"报告目录名称已存在，请选择其他目录或修改任务名称：{path}");
    }

    public static string SanitizeSegment(string? value)
    {
        var source = (value ?? "").Normalize(NormalizationForm.FormC);
        var result = new StringBuilder(Math.Min(source.Length, MaximumSegmentLength));
        foreach (var character in source)
        {
            if (character < 32 || character is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*')
                result.Append('_');
            else
                result.Append(character);
            if (result.Length >= MaximumSegmentLength) break;
        }
        var sanitized = result.ToString().Trim().TrimEnd('.', ' ');
        if (sanitized.Length == 0) sanitized = "未命名任务";
        var stem = sanitized.Split('.')[0];
        if (ReservedNames.Contains(stem)) sanitized = "_" + sanitized;
        return sanitized;
    }

    private static string Reserve(string parent, string baseName, string millisecondName)
    {
        var identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(parent).ToUpperInvariant())));
        using var mutex = new Mutex(false, "DComEasy.ReportArchive." + identity);
        var locked = false;
        try
        {
            try { locked = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { locked = true; }
            if (!locked) throw new IOException("报告目录正在使用，请稍后重试。");
            string? TryReserve(string name)
            {
                var path = Path.Combine(parent, name);
                if (Directory.Exists(path) || File.Exists(path)) return null;
                Directory.CreateDirectory(path);
                return path;
            }

            var reserved = TryReserve(baseName) ?? TryReserve(millisecondName);
            if (reserved is not null) return reserved;
            for (var suffix = 2; suffix < int.MaxValue; suffix++)
                if (TryReserve($"{millisecondName}-{suffix}") is { } unique) return unique;
            throw new IOException($"无法为事件报告分配唯一目录：{parent}");
        }
        finally { if (locked) mutex.ReleaseMutex(); }
    }

    private static void EnsureBelow(string root, string candidate)
    {
        var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                         + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(candidate).StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Monitoring output path escaped the configured root directory.");
    }
}
