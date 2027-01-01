using System.Globalization;

namespace DComEasy.Core.Localization;

public sealed record SupportedLanguage(string Code, string NativeName);

public static class LanguageCatalog
{
    public const string DefaultLanguage = "en-US";

    public static IReadOnlyList<SupportedLanguage> All { get; } = Array.AsReadOnly(
        new[] { new SupportedLanguage("zh-CN", "中文"), new SupportedLanguage("en-US", "English") });

    public static string Resolve(string? savedCode, CultureInfo? fallback = null)
    {
        var saved = All.FirstOrDefault(language => language.Code.Equals(savedCode, StringComparison.OrdinalIgnoreCase));
        if (saved is not null) return saved.Code;
        if (fallback is null) return DefaultLanguage;
        var exact = All.FirstOrDefault(language => language.Code.Equals(fallback.Name, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact.Code;
        var family = All.FirstOrDefault(language =>
            CultureInfo.GetCultureInfo(language.Code).TwoLetterISOLanguageName == fallback.TwoLetterISOLanguageName);
        return family?.Code ?? DefaultLanguage;
    }
}
