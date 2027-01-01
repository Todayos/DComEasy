using System.Globalization;
using System.Resources;

namespace DComEasy.Core.Localization;

public sealed class TextLocalizer
{
    private static readonly ResourceManager[] Resources = typeof(TextLocalizer).Assembly
        .GetManifestResourceNames()
        .Where(name => name.StartsWith("DComEasy.Core.Localization.", StringComparison.Ordinal)
                       && name.EndsWith(".resources", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(name => new ResourceManager(name[..^".resources".Length], typeof(TextLocalizer).Assembly))
        .ToArray();

    public string Render(LocalizedText text, CultureInfo uiCulture)
    {
        if (text.Key is null) return text.Literal ?? string.Empty;
        var format = Resources.Select(resource => resource.GetString(text.Key, uiCulture)).FirstOrDefault(value => value is not null);
        if (format is null) return $"[{text.Key}]";
        if (text.Arguments.Length == 0) return format;
        return string.Format(CultureInfo.CurrentCulture, format,
            text.Arguments.Select(argument => (object)Render(argument, uiCulture)).ToArray());
    }
}
