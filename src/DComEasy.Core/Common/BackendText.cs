using System.Globalization;
using DComEasy.Core.Localization;

namespace DComEasy.Core.Common;

/// <summary>Builds resource metadata at the message source. Raw strings are never matched or translated.</summary>
public static class BackendText
{
    private const string ExceptionTextKey = "DComEasy.LocalizedText";
    private static readonly TextLocalizer Localizer = new();
    private static readonly CultureInfo LegacyCulture = CultureInfo.GetCultureInfo("zh-CN");

    public static LocalizedText B(string key, params object?[] arguments) =>
        LocalizedText.Resource("Backend." + key, arguments.Select(AsText).ToArray());

    public static LocalizedText AsText(object? value) => value switch
    {
        LocalizedText text => text,
        OperationError error => error.MessageText ?? LocalizedText.Raw(error.Message),
        Exception exception => FromException(exception),
        _ => LocalizedText.Raw(Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty)
    };

    // Kept only for callers of the pre-localization string API. UI consumers render metadata explicitly.
    public static string Legacy(object? value) => Localizer.Render(AsText(value), LegacyCulture);

    public static LocalizedText FromException(Exception exception) =>
        exception.Data[ExceptionTextKey] as LocalizedText ?? LocalizedText.Raw(exception.Message);

    public static T TextException<T>(LocalizedText text, params object?[] additionalArguments) where T : Exception
    {
        var arguments = new object?[] { Legacy(text) }.Concat(additionalArguments).ToArray();
        var exception = (T)Activator.CreateInstance(typeof(T), arguments)!;
        exception.Data[ExceptionTextKey] = text;
        return exception;
    }

    public static LocalizedText JoinText(string separator, IEnumerable<object?> values)
    {
        using var iterator = values.GetEnumerator();
        if (!iterator.MoveNext()) return LocalizedText.Raw(string.Empty);
        var result = AsText(iterator.Current);
        while (iterator.MoveNext()) result = B("Join", result, separator, iterator.Current);
        return result;
    }
}
