using System.Globalization;
using System.Text.Json;
using DComEasy.Core.Localization;

namespace DComEasy.Core.Tests.Localization;

public sealed class LocalizationTests
{
    [Theory]
    [InlineData(null, "en-US")]
    [InlineData("invalid", "en-US")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("EN-us", "en-US")]
    public void Startup_defaults_to_English_unless_a_valid_preference_exists(string? saved, string expected) =>
        Assert.Equal(expected, LanguageCatalog.Resolve(saved));

    [Theory]
    [InlineData(null, "zh-TW", "zh-CN")]
    [InlineData(null, "de-DE", "en-US")]
    [InlineData("en-US", "zh-CN", "en-US")]
    [InlineData("invalid", "zh-CN", "zh-CN")]
    public void Saved_language_overrides_explicit_fallback(string? saved, string system, string expected) =>
        Assert.Equal(expected, LanguageCatalog.Resolve(saved, CultureInfo.GetCultureInfo(system)));

    [Theory]
    [InlineData("zh-CN", "配置检查")]
    [InlineData("en-US", "Diagnostics")]
    [InlineData("de-DE", "Diagnostics")]
    public void Resource_renders_in_requested_language(string language, string expected) =>
        Assert.Equal(expected, new TextLocalizer().Render(
            LocalizedText.Resource("Navigation.Inspection"), CultureInfo.GetCultureInfo(language)));

    [Fact]
    public void Unknown_key_is_visible_and_raw_user_text_is_never_translated()
    {
        var localizer = new TextLocalizer();
        var culture = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("[Missing.Key]", localizer.Render(LocalizedText.Resource("Missing.Key"), culture));
        Assert.Equal("配置检查 {0} OPC.Automation", localizer.Render(LocalizedText.Raw("配置检查 {0} OPC.Automation"), culture));
    }

    [Fact]
    public void Structured_message_survives_serialization_and_preserves_arguments()
    {
        var text = LocalizedText.Resource("Common.ErrorDetail", LocalizedText.Raw("0x80070005"), LocalizedText.Raw("中文用户"));
        var restored = JsonSerializer.Deserialize<LocalizedText>(JsonSerializer.Serialize(text))!;
        Assert.Equal("Error 0x80070005: 中文用户", new TextLocalizer().Render(restored, CultureInfo.GetCultureInfo("en-US")));
    }
}
