using System.Globalization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed record MonitoringTrendPoint(DateTimeOffset TimeUtc, double Value);

public sealed record MonitoringPointPlot(
    string Name,
    string ItemId,
    DateTimeOffset RangeStartUtc,
    DateTimeOffset RangeEndUtc,
    DateTimeOffset TriggerAtUtc,
    double? Threshold,
    IReadOnlyList<IReadOnlyList<MonitoringTrendPoint>> Segments,
    IReadOnlyList<DateTimeOffset> GapTimesUtc);

public sealed record MonitoringReportLayout(
    string Title,
    IReadOnlyList<string> Metadata,
    IReadOnlyList<string> IntegrityNotes,
    IReadOnlyList<MonitoringPointPlot> PointPlots,
    DateTimeOffset GeneratedAtUtc)
{
    internal static (string Label, string Value) ServerIdentifier(MonitoringServer server)
    {
        if (server.Clsid is not { } clsid) return ("ProgID", server.ProgId);
        return string.IsNullOrWhiteSpace(server.ProgId)
            ? ("CLSID", clsid.ToString("B"))
            : ("ProgID / CLSID", $"{server.ProgId} / {clsid:B}");
    }

    public static MonitoringReportLayout Create(
        MonitoringEventSnapshot snapshot,
        CultureInfo culture,
        DateTimeOffset generatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(culture);
        var chinese = culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        string Time(DateTimeOffset value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", culture);
        var condition = $"{snapshot.Trigger.Rule.ItemId} {Operator(snapshot.Trigger.Rule.Comparison)} "
                        + snapshot.Trigger.Rule.Threshold.ToString("R", CultureInfo.InvariantCulture);
        var identifier = ServerIdentifier(snapshot.Server);
        var metadata = chinese
            ? new[]
            {
                $"任务：{snapshot.TaskName}",
                $"服务器：{snapshot.Server.Host}:{snapshot.Server.Port} / {identifier.Value}",
                $"点位：{string.Join("；", snapshot.Points.Select(point => point.Name + " / " + point.ItemId))}",
                $"采样间隔：{snapshot.SamplingIntervalSeconds} 秒",
                $"开始检测时间：{Time(snapshot.DetectionStartedAtUtc)}",
                $"触发时间：{Time(snapshot.Trigger.TriggeredAtUtc)}",
                $"配置窗口：触发前 {(snapshot.Trigger.TriggeredAtUtc - snapshot.Trigger.RequestedWindowStartUtc).TotalSeconds:0} 秒，触发后 {(snapshot.Trigger.WindowEndUtc - snapshot.Trigger.TriggeredAtUtc).TotalSeconds:0} 秒",
                $"实际记录范围：{Time(snapshot.ActualStartUtc)} ～ {Time(snapshot.ActualEndUtc)}",
                $"触发规则：{condition}；触发值：{snapshot.Trigger.TriggerSample.DisplayValue}；质量：0x{snapshot.Trigger.TriggerSample.Quality:X4}；OPC 时间戳：{(snapshot.Trigger.TriggerSample.OpcTimestamp is { } opc ? Time(opc) : "—")}",
                $"报告生成时间：{Time(generatedAtUtc)}"
            }
            : new[]
            {
                $"Task: {snapshot.TaskName}",
                $"Server: {snapshot.Server.Host}:{snapshot.Server.Port} / {identifier.Value}",
                $"Points: {string.Join("; ", snapshot.Points.Select(point => point.Name + " / " + point.ItemId))}",
                $"Sampling interval: {snapshot.SamplingIntervalSeconds} s",
                $"Detection started: {Time(snapshot.DetectionStartedAtUtc)}",
                $"Triggered: {Time(snapshot.Trigger.TriggeredAtUtc)}",
                $"Configured window: {(snapshot.Trigger.TriggeredAtUtc - snapshot.Trigger.RequestedWindowStartUtc).TotalSeconds:0} s before, {(snapshot.Trigger.WindowEndUtc - snapshot.Trigger.TriggeredAtUtc).TotalSeconds:0} s after",
                $"Actual range: {Time(snapshot.ActualStartUtc)} to {Time(snapshot.ActualEndUtc)}",
                $"Trigger: {condition}; value: {snapshot.Trigger.TriggerSample.DisplayValue}; quality: 0x{snapshot.Trigger.TriggerSample.Quality:X4}; OPC timestamp: {snapshot.Trigger.TriggerSample.OpcTimestamp?.ToString("O") ?? "—"}",
                $"Generated: {Time(generatedAtUtc)}"
            };

        var notes = new List<string>();
        if (snapshot.PreTriggerIncomplete)
            notes.Add(chinese ? $"触发前数据不足：实际已有 {Math.Max(0, (snapshot.Trigger.TriggeredAtUtc - snapshot.ActualStartUtc).TotalSeconds):0.###} 秒，仅包含本次检测开始后取得的数据。"
                : "Pre-trigger data is shorter than configured; only actual samples from this run are included.");
        if (snapshot.PostTriggerIncomplete)
            notes.Add(chinese ? "触发后数据不足：检测提前停止，或窗口结束前未取得完整采样。"
                : "Post-trigger data is incomplete. Detection stopped early or the final sampling round was incomplete.");
        var failed = snapshot.Batches.SelectMany(batch => batch.Samples).Count(sample => sample.Error is not null);
        if (failed > 0) notes.Add(chinese ? $"读取失败：{failed} 条样本，趋势图在失败位置断开。"
            : $"Read failures: {failed} samples; trend lines break at failed samples.");
        var invalid = snapshot.Batches.SelectMany(batch => batch.Samples)
            .Count(sample => sample.Error is null && (sample.Quality & 0xC0) != 0xC0);
        if (invalid > 0) notes.Add(chinese ? $"质量异常：{invalid} 条样本，趋势图在异常位置断开。"
            : $"Invalid quality: {invalid} samples; trend lines break at invalid samples.");
        var ordered = snapshot.Batches.OrderBy(batch => batch.SampledAtUtc).ToArray();
        var missed = ordered.Zip(ordered.Skip(1), (before, after) => after.SampledAtUtc - before.SampledAtUtc)
            .Count(delta => delta > TimeSpan.FromSeconds(snapshot.SamplingIntervalSeconds * 1.5));
        if (missed > 0) notes.Add(chinese ? $"采样空档：{missed} 处，空档两侧不连接为正常曲线。"
            : $"Sampling gaps: {missed}; lines do not connect across gaps.");
        if (notes.Count == 0) notes.Add(chinese ? "数据完整性：未发现读取失败、质量异常或窗口不足。"
            : "Data integrity: no read failures, invalid quality, or shortened window detected.");

        var plots = snapshot.Points.Select(point => CreatePlot(snapshot, point)).ToArray();
        return new MonitoringReportLayout(chinese ? $"监测报告 - {snapshot.TaskName}" : $"Monitoring report - {snapshot.TaskName}",
            metadata, notes, plots, generatedAtUtc);
    }

    private static MonitoringPointPlot CreatePlot(MonitoringEventSnapshot snapshot, MonitoringPoint point)
    {
        var segments = new List<IReadOnlyList<MonitoringTrendPoint>>();
        var current = new List<MonitoringTrendPoint>();
        var gaps = new List<DateTimeOffset>();
        DateTimeOffset? previous = null;
        foreach (var batch in snapshot.Batches.OrderBy(item => item.SampledAtUtc).ThenBy(item => item.RoundId))
        {
            if (previous is { } time && batch.SampledAtUtc - time > TimeSpan.FromSeconds(snapshot.SamplingIntervalSeconds * 1.5))
            {
                if (current.Count > 0) { segments.Add(Downsample(current)); current = []; }
                gaps.Add(time.AddSeconds(snapshot.SamplingIntervalSeconds));
            }
            previous = batch.SampledAtUtc;
            var sample = batch.Samples.FirstOrDefault(item => string.Equals(item.ItemId, point.ItemId, StringComparison.Ordinal));
            if (sample is { IsUsable: true, NumericValue: { } value }) current.Add(new(batch.SampledAtUtc, value));
            else
            {
                if (current.Count > 0) { segments.Add(Downsample(current)); current = []; }
                gaps.Add(batch.SampledAtUtc);
            }
        }
        if (current.Count > 0) segments.Add(Downsample(current));
        return new MonitoringPointPlot(point.Name, point.ItemId, snapshot.ActualStartUtc, snapshot.ActualEndUtc,
            snapshot.Trigger.TriggeredAtUtc,
            string.Equals(point.ItemId, snapshot.Trigger.Rule.ItemId, StringComparison.Ordinal)
                ? snapshot.Trigger.Rule.Threshold : null,
            segments, gaps);
    }

    private static IReadOnlyList<MonitoringTrendPoint> Downsample(IReadOnlyList<MonitoringTrendPoint> source)
    {
        const int maximum = 800;
        if (source.Count <= maximum) return source.ToArray();
        var selected = new List<MonitoringTrendPoint>(maximum) { source[0] };
        var step = (source.Count - 1D) / (maximum - 1);
        for (var index = 1; index < maximum - 1; index++) selected.Add(source[(int)Math.Round(index * step)]);
        selected.Add(source[^1]);
        return selected;
    }

    private static string Operator(NumericComparison comparison) => comparison switch
    {
        NumericComparison.LessThan => "<",
        NumericComparison.LessThanOrEqual => "<=",
        NumericComparison.GreaterThan => ">",
        NumericComparison.GreaterThanOrEqual => ">=",
        NumericComparison.Equal => "=",
        _ => "?"
    };
}
