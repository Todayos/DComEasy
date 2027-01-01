using System.Globalization;

namespace DComEasy.Core.Localization;

/// <summary>Application display language; does not alter operating-system settings or numeric formatting.</summary>
public static class UiText
{
    private static readonly TextLocalizer Localizer = new();
    private static CultureInfo _culture = CultureInfo.GetCultureInfo(LanguageCatalog.DefaultLanguage);
    public static CultureInfo Culture => _culture;
    public static event Action? Changed;

    public static void Select(string language)
    {
        var selected = LanguageCatalog.All.FirstOrDefault(item => item.Code == language)
            ?? throw new ArgumentOutOfRangeException(nameof(language));
        var culture = CultureInfo.GetCultureInfo(selected.Code);
        if (_culture.Name == culture.Name) return;
        _culture = culture;
        Changed?.Invoke();
    }

    public static string Get(string key, params object?[] arguments) => Localizer.Render(
        LocalizedText.Resource(key, arguments.Select(argument => argument is LocalizedText text
            ? text : LocalizedText.Raw(Convert.ToString(argument, CultureInfo.CurrentCulture) ?? string.Empty)).ToArray()), _culture);

    public static string Render(LocalizedText? text, string? fallback = null) =>
        text is null ? fallback ?? string.Empty : Localizer.Render(text, _culture);
}
