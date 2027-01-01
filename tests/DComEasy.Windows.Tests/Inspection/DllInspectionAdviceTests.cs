using System.Globalization;
using DComEasy.Core.Common;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class DllInspectionAdviceTests
{
    [Theory]
    [InlineData(OpcDllState.Ready, "Backend.Dll.ReadyAdvice")]
    [InlineData(OpcDllState.Missing, "Backend.Dll.InstallAdvice")]
    [InlineData(OpcDllState.NeedsReplacementConfirmation, "Backend.Dll.ReplacementAdvice")]
    [InlineData(OpcDllState.InvalidPayload, "Backend.Dll.PayloadAdvice")]
    [InlineData(OpcDllState.RegistrationFailed, "Backend.Dll.RegisterAdvice")]
    public async Task Advice_identifies_the_next_action_concisely(OpcDllState state, string expectedKey)
    {
        const string path = @"C:\Windows\SysWOW64\gbda_aut.dll";
        var section = new DllInspectionSection(new FixedDlls(new(OpcDllManifest.Files[0], "bundle", path,
            state, state == OpcDllState.Ready, state == OpcDllState.Ready)));
        var item = Assert.Single(await section.InspectAsync(null, default));
        Assert.Equal(expectedKey, item.DetailText?.Key);
        Assert.Equal(state == OpcDllState.Ready ? InspectionStatus.Passed : InspectionStatus.Failed, item.Status);
        var localizer = new TextLocalizer();
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            var text = localizer.Render(item.DetailText!, CultureInfo.GetCultureInfo(language));
            Assert.DoesNotContain(path, text);
            Assert.NotEmpty(text);
            Assert.DoesNotContain("执行配置", text);
            Assert.DoesNotContain(expectedKey, text);
            if (language == "en-US") Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", text);
        }
    }

    [Fact]
    public async Task Unknown_group_failure_does_not_invent_a_vendor_or_a_repair()
    {
        var rows = await new DllInspectionSection(new FixedDlls(null)).InspectAsync(null, default);
        var row = Assert.Single(rows);
        Assert.Equal("Backend.Dll.Check", row.NameText!.Key);
        Assert.Equal(InspectionStatus.Failed, row.Status);
        Assert.False(DComEasy.Core.Configuration.RepairChoice.CanRepair(row));
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            var text = new TextLocalizer().Render(row.DetailText!, CultureInfo.GetCultureInfo(language));
            Assert.Contains("dll.check/80070005", text);
            Assert.DoesNotContain("Graybox", text);
            Assert.DoesNotContain("OPC Foundation", text);
        }
    }

    private sealed class FixedDlls(OpcDllStatus? status) : IOpcDllService
    {
        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> CheckAsync(CancellationToken token) =>
            Task.FromResult(status == null
                ? OperationResult<IReadOnlyList<OpcDllStatus>>.Failure(new OperationError(
                    "dll.check", "80070005", "Access denied", ErrorConfidence.Confirmed))
                : OperationResult<IReadOnlyList<OpcDllStatus>>.Success([status]));
        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> InstallAndRegisterAsync(IReadOnlySet<string> confirmed, CancellationToken token, IReadOnlySet<string>? selectedFiles = null) =>
            throw new InvalidOperationException("Inspection must not modify components.");
        public Task<OperationResult<bool>> RestoreAsync(string backupId, CancellationToken token) =>
            throw new InvalidOperationException("Inspection must not restore components.");
    }
}
