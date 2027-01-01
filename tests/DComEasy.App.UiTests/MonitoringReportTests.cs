using System.Globalization;
using System.Text;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;
using Microsoft.VisualBasic.FileIO;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;

internal static partial class Program
{
    private static void CheckMonitoringReport()
    {
        var snapshot = MonitoringReportSnapshot();
        CheckMonitoringCsv(snapshot);
        CheckExactMonitoringCsv(snapshot);
        CheckMonitoringServerIdentity(snapshot);
        CheckMonitoringPdf(snapshot);
        CheckMonitoringExtremeNumericRanges(snapshot);
        var equalSnapshot = snapshot with { Trigger = snapshot.Trigger with { Rule = snapshot.Trigger.Rule with { Comparison = NumericComparison.Equal } } };
        foreach (var language in new[] { "zh-CN", "en-US" })
            Check(MonitoringReportLayout.Create(equalSnapshot, CultureInfo.GetCultureInfo(language), DateTimeOffset.UtcNow)
                .Metadata.Any(line => line.Contains("A = 1")), "reports must preserve the selected equality comparison");
        var sparse = snapshot with { Batches = [snapshot.Batches[0], snapshot.Batches[^1] with
            { SampledAtUtc = snapshot.Batches[0].SampledAtUtc.AddSeconds(10) }] };
        var sparseLayout = MonitoringReportLayout.Create(sparse, CultureInfo.GetCultureInfo("zh-CN"), DateTimeOffset.UtcNow);
        Check(sparseLayout.PointPlots.First().Segments.Count == 2 && sparseLayout.IntegrityNotes.Any(note => note.Contains("采样空档")),
            "report must disclose sampling gaps and avoid joining them as continuous data");
        var raw = snapshot.Batches[0].Samples[0] with { NumericValue = null, DisplayValue = "text-value", OpcTimestamp = snapshot.ActualStartUtc.AddTicks(1234) };
        var rawCsv = Encoding.UTF8.GetString(MonitoringCsvReport.Render(snapshot with
            { Batches = [snapshot.Batches[0] with { Samples = [raw] }] }));
        Check(rawCsv.Contains("text-value") && rawCsv.Contains(raw.OpcTimestamp!.Value.ToString("O")),
            "CSV must retain nonnumeric values and full OPC timestamp precision");
    }

    private static void CheckExactMonitoringCsv(MonitoringEventSnapshot snapshot)
    {
        var first = snapshot.Batches[0];
        foreach (var (type, text, value) in new[]
        {
            ("Int64", "9007199254740993", 9007199254740992d),
            ("UInt64", "18446744073709551615", 18446744073709551616d),
            ("Decimal", "1.00000000000000000001", 1d)
        })
        {
            var sample = first.Samples[0] with { RawType = type, DisplayValue = text, NumericValue = value };
            var csv = Encoding.UTF8.GetString(MonitoringCsvReport.Render(snapshot with
                { Batches = [first with { Samples = [sample] }] }));
            Check(csv.Contains($",{type},{text},0x00C0,"), "CSV must preserve exact " + type + " values");
        }
    }

    private static void CheckMonitoringServerIdentity(MonitoringEventSnapshot snapshot)
    {
        var clsid = Guid.NewGuid();
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var progId in new[] { "", "Vendor.Server" })
        {
            var server = new MonitoringServer("host", 135, progId, clsid);
            var layout = MonitoringReportLayout.Create(snapshot with { Server = server },
                CultureInfo.GetCultureInfo(language), DateTimeOffset.UtcNow);
            Check(layout.Metadata.Any(line => line.Contains(clsid.ToString("D"), StringComparison.OrdinalIgnoreCase)),
                "report must identify the server by its effective CLSID");
            if (progId.Length > 0)
                Check(layout.Metadata.Any(line => line.Contains(progId)), "report must retain the provided ProgID");
        }
    }

    private static void CheckMonitoringCsv(MonitoringEventSnapshot snapshot)
    {
        var chinese = CultureInfo.GetCultureInfo("zh-CN");
        var english = CultureInfo.GetCultureInfo("en-US");
        var bytes = MonitoringCsvReport.Render(snapshot, chinese);
        Check(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "monitoring CSV must start with a UTF-8 BOM");
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        var translated = Encoding.UTF8.GetString(MonitoringCsvReport.Render(snapshot, english)).TrimStart('\uFEFF');
        Check(translated.StartsWith("Round ID,Client sample time,Tag name,ItemID,Raw data type,Value,Quality,OPC timestamp,Read error\r\n")
              && translated[translated.IndexOf('\n')..] == text[text.IndexOf('\n')..],
            "the event CSV must translate all headers and preserve each original sample, timestamp and error");
        var incomplete = snapshot with { Batches = [snapshot.Batches[0] with { Samples = [] }] };
        Check(Encoding.UTF8.GetString(MonitoringCsvReport.Render(incomplete, chinese)).Contains("本轮未采集")
              && Encoding.UTF8.GetString(MonitoringCsvReport.Render(incomplete, english)).Contains("Missing sample in batch."),
            "localize the missing sample message without dropping the row");
        Check(text.Contains("2026-10-10T02:00:00.000+00:00", StringComparison.Ordinal),
            "monitoring CSV must use ISO 8601 timestamps with milliseconds and offset");
        Check(text.Contains("\"Point, \"\"A\"\"\"", StringComparison.Ordinal),
            "monitoring CSV must escape commas and quotes");
        Check(text.Contains("\"read, failed\nfull detail\"", StringComparison.Ordinal),
            "monitoring CSV must preserve and escape complete multiline errors");

        using var reader = new StringReader(text);
        using var parser = new TextFieldParser(reader) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var rows = new List<string[]>();
        while (!parser.EndOfData) rows.Add(parser.ReadFields()!);
        Check(rows.Count == 7, "three rounds with two points must produce six data rows plus one header");
        Check(rows[0].SequenceEqual(new[]
        {
            "采样轮次ID", "客户端采样时间", "点位名称", "ItemID", "原始数据类型",
            "数值", "质量", "OPC原始时间戳", "读取错误"
        }), "monitoring CSV must expose the fixed documented columns");
        Check(rows.Skip(1).All(row => row.Length == 9), "every monitoring CSV row must contain nine fields");
        Check(rows.Skip(1).Any(row => row[2] == "Point, \"A\"" && row[5] == "1.25"),
            "numeric CSV values must use invariant decimal formatting");
        var failed = rows.Skip(1).Single(row => row[3] == "B" && row[8].Length > 0);
        Check(failed[5] == "" && failed[8] == "read, failed\nfull detail",
            "failed sample row must leave value empty and retain complete error text");
    }

    private static void CheckMonitoringPdf(MonitoringEventSnapshot snapshot)
    {
        var generatedAt = new DateTimeOffset(2026, 10, 10, 2, 2, 0, TimeSpan.Zero);
        var layout = MonitoringReportLayout.Create(snapshot, CultureInfo.GetCultureInfo("zh-CN"), generatedAt);
        Check(layout.Title.Contains(snapshot.TaskName) && layout.Metadata.Any(line => line.Contains("server")),
            "monitoring report metadata must include task and server");
        var localGeneratedTime = generatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Check(layout.Metadata.Any(line => line.Contains("2026-10-10"))
              && layout.Metadata.Any(line => line.Contains(localGeneratedTime, StringComparison.Ordinal)),
            "monitoring report metadata must include detection, trigger, actual range and generation time");
        Check(layout.PointPlots.Select(plot => plot.ItemId).SequenceEqual(new[] { "A", "B" }),
            "monitoring report must include every task point in task order");
        Check(layout.PointPlots.All(plot => plot.RangeStartUtc == snapshot.ActualStartUtc
                                            && plot.RangeEndUtc == snapshot.ActualEndUtc
                                            && plot.TriggerAtUtc == snapshot.Trigger.TriggeredAtUtc),
            "all point plots must share one time range and trigger marker");
        Check(layout.PointPlots.Single(plot => plot.ItemId == "A").Threshold == 1
              && layout.PointPlots.Single(plot => plot.ItemId == "B").Threshold is null,
            "only the trigger point plot must carry the threshold line");
        Check(layout.PointPlots.Single(plot => plot.ItemId == "B").Segments.Count == 2,
            "failed samples must split a trend into separate line segments");
        Check(layout.IntegrityNotes.Any(note => note.Contains("触发前"))
              && layout.IntegrityNotes.Any(note => note.Contains("读取失败")),
            "monitoring report must describe short pre-trigger data and read failures");

        var pdf = MonitoringPdfReport.Render(snapshot, CultureInfo.GetCultureInfo("zh-CN"));
        Check(Encoding.ASCII.GetString(pdf, 0, 5) == "%PDF-", "monitoring report must render real PDF bytes");
        Check(pdf.Length > 2_000, "monitoring PDF must contain rendered metadata and plots");
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Check(document.PageCount == 2, "report must place all task series in one chart page after its metadata page");
        var firstPageBoxes = ContentReader.ReadContent(document.Pages[0]).OfType<COperator>()
            .Count(operation => operation.Name == "re");
        Check(firstPageBoxes >= 8,
            "report overview must use visible grouped panels and tables rather than a plain list of text");
        var manyPoints = snapshot with
        {
            Points = Enumerable.Range(1, 45)
                .Select(index => new MonitoringPoint($"Monitoring point {index:00} with a long descriptive name", $"Device.Line.{index:00}.Sensor.Value"))
                .ToArray()
        };
        var manyPdf = MonitoringPdfReport.Render(manyPoints, CultureInfo.GetCultureInfo("en-US"));
        using var manyDocument = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(manyPdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Check(manyDocument.PageCount > 2,
            "long monitoring point lists must continue on additional overview pages before the trend chart");

        var dense = DenseMonitoringReportSnapshot(snapshot);
        var selectSummary = typeof(MonitoringPdfReport).GetMethod("SelectSummaryBatches",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var aroundTrigger = (MonitoringBatch[])selectSummary.Invoke(null, [dense])!;
        Check(aroundTrigger.Select(batch => batch.RoundId).SequenceEqual(new long[] { 13, 14, 15, 16, 17, 18, 19 }),
            "sample summary must show the three actual rounds before and after the trigger round");
        var nearStart = dense with { Trigger = dense.Trigger with
            { TriggeredAtUtc = dense.Batches[1].SampledAtUtc, TriggerSample = dense.Batches[1].Samples[0] } };
        var availableNearStart = (MonitoringBatch[])selectSummary.Invoke(null, [nearStart])!;
        Check(availableNearStart.Select(batch => batch.RoundId).SequenceEqual(new long[] { 1, 2, 3, 4, 5 }),
            "sample summary must not fill a short pre-trigger side with unrelated later rounds");
        var nearEnd = dense with { Trigger = dense.Trigger with
            { TriggeredAtUtc = dense.Batches[28].SampledAtUtc, TriggerSample = dense.Batches[28].Samples[0] } };
        var availableNearEnd = (MonitoringBatch[])selectSummary.Invoke(null, [nearEnd])!;
        Check(availableNearEnd.Select(batch => batch.RoundId).SequenceEqual(new long[] { 26, 27, 28, 29, 30 }),
            "sample summary must not fill a short post-trigger side with unrelated earlier rounds");
        var densePdf = MonitoringPdfReport.Render(dense, CultureInfo.GetCultureInfo("zh-CN"));
        using var denseDocument = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(densePdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var chartOperations = ContentReader.ReadContent(denseDocument.Pages[^1]).OfType<COperator>().ToArray();
        var tableRows = chartOperations.Count(operation => operation.Name == "re"
            && operation.Operands[2].ToString() == "778" && operation.Operands[3].ToString() == "18");
        var chartTextRuns = chartOperations.Count(operation => operation.Name is "Tj" or "TJ");
        Check(tableRows == aroundTrigger.Length,
            $"the PDF table must have one row per sampling round, got {tableRows} rows for {aroundTrigger.Length} rounds");
        Check(chartTextRuns <= 75,
            $"dense report must not repeat a time-and-value label beside each series point; text runs: {chartTextRuns}");

        if (Environment.GetEnvironmentVariable("DCOMEASY_REPORT_PREVIEW") is { Length: > 0 } previewPath)
            File.WriteAllBytes(previewPath, pdf);
        if (Environment.GetEnvironmentVariable("DCOMEASY_REPORT_DENSE_PREVIEW") is { Length: > 0 } densePreviewPath)
            File.WriteAllBytes(densePreviewPath, densePdf);
        if (Environment.GetEnvironmentVariable("DCOMEASY_REPORT_PREVIEW_EN") is { Length: > 0 } englishPath)
            File.WriteAllBytes(englishPath, manyPdf);
    }

    private static MonitoringEventSnapshot DenseMonitoringReportSnapshot(MonitoringEventSnapshot source)
    {
        var first = source.Trigger.TriggeredAtUtc.AddSeconds(-15);
        var points = new[]
        {
            new MonitoringPoint("Enabled groups", "A"), new MonitoringPoint("Not triggered", "B"),
            new MonitoringPoint("Triggered", "C"), new MonitoringPoint("Year", "D"),
            new MonitoringPoint("Month", "E"), new MonitoringPoint("Day", "F")
        };
        var values = new[] { 5D, 0D, 26D, 2026D, 10D, 12D };
        var batches = Enumerable.Range(0, 30).Select(round =>
        {
            var at = first.AddSeconds(round);
            var samples = points.Select((point, index) =>
            {
                var failed = round == 15 && index == 1;
                return new MonitoringSample(round + 1, at, at, point.ItemId,
                    failed ? "" : values[index].ToString(CultureInfo.InvariantCulture), "Double",
                    failed ? null : values[index], failed ? 0 : 0xC0, failed ? null : at,
                    failed ? "read failed" : null);
            }).ToArray();
            return new MonitoringBatch(source.TaskId, source.RunId, round + 1, at, at, samples);
        }).ToArray();
        return source with
        {
            Points = points, Batches = batches, ActualStartUtc = first, ActualEndUtc = first.AddSeconds(29),
            DetectionStartedAtUtc = first,
            Trigger = source.Trigger with { TriggeredAtUtc = first.AddSeconds(15), TriggerSample = batches[15].Samples[0] },
            PreTriggerIncomplete = false, PostTriggerIncomplete = false
        };
    }

    private static MonitoringEventSnapshot MonitoringReportSnapshot()
    {
        var taskId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var triggerAt = new DateTimeOffset(2026, 10, 10, 2, 0, 1, TimeSpan.Zero);
        var points = new[] { new MonitoringPoint("Point, \"A\"", "A"), new MonitoringPoint("Point B", "B") };
        var rule = new NumericTriggerRule("A", NumericComparison.LessThan, 1);
        var batches = new List<MonitoringBatch>();
        for (var round = 0; round < 3; round++)
        {
            var at = triggerAt.AddSeconds(round - 1);
            var a = new MonitoringSample(round + 1, at, at, "A", round == 1 ? "0.8" : "1.25",
                "Double", round == 1 ? 0.8 : 1.25, 0xC0, at.AddMilliseconds(-5), null);
            var b = round == 1
                ? new MonitoringSample(round + 1, at, at, "B", "", "Error", null, 0, null,
                    "read, failed\nfull detail")
                : new MonitoringSample(round + 1, at, at, "B", (10 + round).ToString(), "Int32",
                    10 + round, 0xC0, at, null);
            batches.Add(new MonitoringBatch(taskId, runId, round + 1, at, at, [a, b]));
        }
        var triggerSample = batches[1].Samples[0];
        var seed = new MonitoringEventSeed(Guid.NewGuid(), runId, triggerAt,
            triggerAt.AddSeconds(-60), triggerAt.AddSeconds(-1), triggerAt.AddSeconds(60), rule, triggerSample);
        return new MonitoringEventSnapshot(seed.EventId, taskId, runId, "压力异常监测",
            new MonitoringServer("server", 135, "Vendor.Server", Guid.NewGuid()), points, 1,
            triggerAt.AddSeconds(-20), seed, batches[0].SampledAtUtc, batches[^1].SampledAtUtc,
            true, true, batches, "D:\\Reports");
    }
}
