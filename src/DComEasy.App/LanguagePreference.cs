using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class LanguagePreference
{
    private readonly string _path;
    internal LanguagePreference(string? path = null) => _path = path ?? Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "DComEasy", "language.txt");

    internal string? Read()
    {
        try
        {
            var code = File.ReadAllText(_path).Trim();
            return LanguageCatalog.All.FirstOrDefault(item => item.Code.Equals(code, StringComparison.OrdinalIgnoreCase))?.Code;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal void Save(string languageCode)
    {
        if (!LanguageCatalog.All.Any(item => item.Code == languageCode))
            throw new ArgumentOutOfRangeException(nameof(languageCode));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        File.WriteAllText(_path, languageCode);
    }
}
