namespace DComEasy.Core.Localization;

public sealed record LocalizedText(string? Key, string? Literal, LocalizedText[] Arguments)
{
    public static LocalizedText Resource(string key, params LocalizedText[] arguments) => new(key, null, arguments);
    public static LocalizedText Raw(string value) => new(null, value, []);
}
