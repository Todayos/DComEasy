using DComEasy.App;

namespace DComEasy.Core.Tests.Localization;

public sealed class LanguagePreferenceTests
{
    [Fact]
    public void Saved_language_is_read_by_new_instance_and_invalid_value_falls_back()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DComEasy-Language-" + Guid.NewGuid());
        var path = Path.Combine(directory, "language.txt");
        try
        {
            Assert.Null(new LanguagePreference(path).Read());
            new LanguagePreference(path).Save("en-US");
            Assert.Equal("en-US", new LanguagePreference(path).Read());
            File.WriteAllText(path, "not-a-language");
            Assert.Null(new LanguagePreference(path).Read());
            Assert.Throws<ArgumentOutOfRangeException>(() => new LanguagePreference(path).Save("invalid"));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
