using System.Globalization;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;
using DComEasy.Core.Common;
using System.Collections;
using System.Resources;
using System.Text.RegularExpressions;

namespace DComEasy.Core.Tests.Localization;

public sealed class BackendLocalizationTests
{
    [Theory]
    [InlineData("Backend.Strings", "Backend.")]
    [InlineData("App.Strings", "App.")]
    [InlineData("Strings", "")]
    public void Languages_have_identical_nonempty_keys_and_compatible_format_arguments(string group, string prefix)
    {
        var manager = new ResourceManager("DComEasy.Core.Localization." + group, typeof(LocalizedText).Assembly);
        var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var chinese = manager.GetResourceSet(CultureInfo.GetCultureInfo("zh-CN"), true, false)!;
        var englishValues = neutral.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        var chineseValues = chinese.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        Assert.NotEmpty(englishValues);
        Assert.Equal(englishValues.Keys.Order(), chineseValues.Keys.Order());
        foreach (var (key, english) in englishValues)
        {
            Assert.StartsWith(prefix, key);
            Assert.False(string.IsNullOrWhiteSpace(english), key);
            Assert.False(string.IsNullOrWhiteSpace(chineseValues[key]), key);
            var englishArguments = FormatArguments(english);
            Assert.Equal(englishArguments, FormatArguments(chineseValues[key]));
            // Literal resources (for example CLSID examples) may contain braces.
            // TextLocalizer only invokes string.Format when actual arguments exist.
            if (englishArguments.Length == 0) continue;
            var values = Enumerable.Repeat<object>("value", englishArguments.DefaultIfEmpty(-1).Max() + 1).ToArray();
            _ = string.Format(CultureInfo.InvariantCulture, english, values);
            _ = string.Format(CultureInfo.InvariantCulture, chineseValues[key], values);
        }
    }

    [Theory]
    [InlineData("Backend.Strings")]
    [InlineData("App.Strings")]
    public void Product_copy_does_not_expose_internal_document_or_baseline_wording(string group)
    {
        var manager = new ResourceManager("DComEasy.Core.Localization." + group, typeof(LocalizedText).Assembly);
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("zh-CN") })
        {
            var resources = manager.GetResourceSet(culture, true, false)!;
            foreach (DictionaryEntry entry in resources)
            {
                var value = (string)entry.Value!;
                Assert.DoesNotMatch(new Regex("内部文档|设计文档|文档基线|设计基线|documented baseline|document baseline",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), value);
            }
        }
    }

    [Fact]
    public void Program_exception_metadata_is_preserved_inside_a_later_error()
    {
        var cause = BackendText.TextException<ArgumentException>(BackendText.B("Dcom.ProtocolRequired"), "protocols");
        var result = new OperationError("dcom.basic", "apply-failed",
            BackendText.B("Error.WithDetail", BackendText.B("Dcom.BasicWrite"), BackendText.FromException(cause)),
            ErrorConfidence.Confirmed);
        var english = new TextLocalizer().Render(result.MessageText!, CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("At least one default DCOM protocol", english);
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", english);
        Assert.Equal("protocols", cause.ParamName);
        Assert.Equal("apply-failed", result.Code);
    }

    private static int[] FormatArguments(string template) => Regex.Matches(template, @"(?<!\{)\{(\d+)(?:[^{}]*)\}(?!\})")
        .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().Order().ToArray();

    [Theory]
    [InlineData(unchecked((int)0x80070005))]
    [InlineData(unchecked((int)0x800706BA))]
    [InlineData(unchecked((int)0x80040154))]
    [InlineData(unchecked((int)0x80004002))]
    [InlineData(unchecked((int)0x80080005))]
    [InlineData(unchecked((int)0x81234567))]
    public void Stored_diagnosis_can_be_rendered_in_both_languages_without_reclassifying(int error)
    {
        var result = ProbeErrorClassifier.Classify(ProbeStage.DcomActivation, error, TimeSpan.Zero);
        var message = Assert.IsType<LocalizedText>(result.GetType().GetProperty("MessageText")?.GetValue(result));
        var suggestion = Assert.IsType<LocalizedText>(result.GetType().GetProperty("SuggestionText")?.GetValue(result));
        var localizer = new TextLocalizer();
        var english = localizer.Render(message, CultureInfo.GetCultureInfo("en-US"));
        var chinese = localizer.Render(message, CultureInfo.GetCultureInfo("zh-CN"));
        Assert.NotEqual(english, chinese);
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", english);
        Assert.DoesNotContain("[", localizer.Render(suggestion, CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal($"0x{unchecked((uint)error):X8}", result.Code);
        Assert.Equal(ProbeStage.DcomActivation, result.Stage);
    }

    [Fact]
    public void Successful_probe_has_reusable_localized_result()
    {
        var result = ProbeErrorClassifier.Succeeded(TimeSpan.Zero);
        var message = Assert.IsType<LocalizedText>(result.GetType().GetProperty("MessageText")?.GetValue(result));
        var localizer = new TextLocalizer();
        Assert.Contains("OPC", localizer.Render(message, CultureInfo.GetCultureInfo("en-US")));
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", localizer.Render(message, CultureInfo.GetCultureInfo("en-US")));
    }
}
