using System.Globalization;
using System.Text;
using DComEasy.Core.Localization;

namespace DComEasy.App.Monitoring;

public static class MonitoringCsvReport
{
    public static byte[] Render(MonitoringEventSnapshot snapshot) => Render(snapshot, UiText.Culture);

    public static byte[] Render(MonitoringEventSnapshot snapshot, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var chinese = culture.TwoLetterISOLanguageName == "zh";
        var text = new StringBuilder();
        Row(text, chinese
            ? ["采样轮次ID", "客户端采样时间", "点位名称", "ItemID", "原始数据类型", "数值", "质量", "OPC原始时间戳", "读取错误"]
            : ["Round ID", "Client sample time", "Tag name", "ItemID", "Raw data type", "Value", "Quality", "OPC timestamp", "Read error"]);
        var missing = chinese ? "本轮未采集到该点位的数据。" : "Missing sample in batch.";
        foreach (var batch in snapshot.Batches.OrderBy(item => item.SampledAtUtc).ThenBy(item => item.RoundId))
        foreach (var point in snapshot.Points)
        {
            var sample = batch.Samples.FirstOrDefault(item =>
                string.Equals(item.ItemId, point.ItemId, StringComparison.Ordinal));
            Row(text,
            [
                batch.RoundId.ToString(CultureInfo.InvariantCulture),
                Time(batch.SampledAtUtc),
                point.Name,
                point.ItemId,
                sample?.RawType ?? "",
                sample is { Error: null } ? sample.DisplayValue : "",
                sample is null ? "" : $"0x{sample.Quality:X4}",
                sample?.OpcTimestamp is { } timestamp ? timestamp.ToString("O", CultureInfo.InvariantCulture) : "",
                sample?.Error ?? (sample is null ? missing : "")
            ]);
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var content = Encoding.UTF8.GetBytes(text.ToString());
        var result = new byte[preamble.Length + content.Length];
        preamble.CopyTo(result, 0);
        content.CopyTo(result, preamble.Length);
        return result;
    }

    private static string Time(DateTimeOffset value) =>
        value.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture);

    private static void Row(StringBuilder output, IEnumerable<string> fields)
    {
        output.AppendJoin(',', fields.Select(Escape));
        output.Append("\r\n");
    }

    internal static string Escape(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return '"' + value.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }
}
