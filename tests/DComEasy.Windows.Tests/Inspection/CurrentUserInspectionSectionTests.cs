using DComEasy.Core.Environment;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class CurrentUserInspectionSectionTests
{
    [Fact]
    public async Task Localized_metadata_preserves_user_supplied_chinese_name()
    {
        var section = new CurrentUserInspectionSection(new FixedCurrentUserReader("CLIENT-PC\\中文操作员", "S-1-5-21-1001"));
        var item = Assert.Single(await section.InspectAsync(null, default));
        var name = Assert.IsType<DComEasy.Core.Localization.LocalizedText>(item.GetType().GetProperty("NameText")?.GetValue(item));
        var value = Assert.IsType<DComEasy.Core.Localization.LocalizedText>(item.GetType().GetProperty("ValueText")?.GetValue(item));
        var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var localizer = new DComEasy.Core.Localization.TextLocalizer();
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", localizer.Render(name, english));
        Assert.Equal("CLIENT-PC\\中文操作员", localizer.Render(value, english));
    }

    [Fact]
    public async Task Current_user_is_read_from_windows_identity_not_the_opc_input()
    {
        var section = new CurrentUserInspectionSection(
            new FixedCurrentUserReader("CLIENT-PC\\operator", "S-1-5-21-1001"));

        var item = Assert.Single(await section.InspectAsync("manually-entered-user", default));

        Assert.Equal("CLIENT-PC\\operator", item.Value);
        Assert.Equal(InspectionStatus.Information, item.Status);
        Assert.Contains("S-1-5-21-1001", item.Detail);
    }

    private sealed class FixedCurrentUserReader(string name, string sid) : ICurrentUserReader
    {
        public CurrentUserIdentity Read() => new(name, sid);
    }
}
