using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.OpcCoreComponents;

namespace DComEasy.Windows.Tests.OpcCoreComponents;

public sealed class MsiExitCodeMapperTests
{
    [Theory]
    [InlineData(1603)]
    [InlineData(1618)]
    [InlineData(9999)]
    public void Installer_explanation_translates_without_translating_the_log_path(int code)
    {
        const string path = @"E:\日志\组件安装.log";
        var outcome = MsiExitCodeMapper.Map(code, path);
        Assert.NotNull(outcome.ErrorText);
        var text = new DComEasy.Core.Localization.TextLocalizer().Render(outcome.ErrorText,
            System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains(path, text);
        Assert.Contains(code.ToString(), text);
        Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", text.Replace(path, ""));
        Assert.Equal(code, outcome.ExitCode);
        Assert.False(outcome.Success);
    }

    [Fact]
    public void Default_msi_log_directory_is_under_program_data()
    {
        Assert.Equal(
            Path.Combine(
                global::System.Environment.GetFolderPath(
                    global::System.Environment.SpecialFolder.CommonApplicationData),
                "DComEasy", "Logs"),
            MsiProcessRunner.DefaultLogDirectory);
    }

    [Fact]
    public void Install_uses_silent_complete_runtime_only_arguments()
    {
        var startInfo = MsiProcessRunner.CreateStartInfo(
            OpcCoreComponentsAction.Install,
            @"C:\payload\core.msi",
            null,
            @"C:\logs\core.log");

        Assert.Equal(
            [
                "/i",
                @"C:\payload\core.msi",
                "ADDLOCAL=Complete",
                "REMOVE=DevEnvironment,TestServer",
                "/qn",
                "/norestart",
                "/L*v",
                @"C:\logs\core.log"
            ],
            startInfo.ArgumentList);
    }

    [Fact]
    public void Repair_uses_installed_product_code_without_payload_install()
    {
        var startInfo = MsiProcessRunner.CreateStartInfo(
            OpcCoreComponentsAction.Repair,
            null,
            "{PRODUCT-CODE}",
            @"C:\logs\core.log");

        Assert.Equal(
            ["/fa", "{PRODUCT-CODE}", "/qn", "/norestart", "/L*v", @"C:\logs\core.log"],
            startInfo.ArgumentList);
    }

    [Theory]
    [InlineData(0, true, false, null)]
    [InlineData(3010, true, true, null)]
    [InlineData(1603, false, false, "安装失败")]
    [InlineData(1618, false, false, "另一个 Windows Installer")]
    [InlineData(9999, false, false, "9999")]
    public void Maps_msi_exit_codes(
        int code,
        bool success,
        bool reboot,
        string? expectedMessagePart)
    {
        var result = MsiExitCodeMapper.Map(code, "install.log");

        Assert.Equal(success, result.Success);
        Assert.Equal(reboot, result.RestartRequired);
        if (expectedMessagePart is not null)
            Assert.Contains(expectedMessagePart, result.ErrorMessage, StringComparison.Ordinal);
    }
}
