using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class OpcEnumInspectionSectionTests
{
    [Fact]
    public async Task Missing_components_explain_repairs_in_parent_language()
    {
        var section = new OpcEnumInspectionSection(new FixedService(new OpcCoreComponentsStatus(
            null, null, false, false, null, false, false, false, OpcCoreComponentsAction.Install)));
        var items = await section.InspectAsync(null, default);
        var localizer = new DComEasy.Core.Localization.TextLocalizer();
        var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        foreach (var item in items)
        {
            foreach (var property in new[] { "NameText", "ValueText", "DetailText", "RequiredValueText" })
            {
                var text = Assert.IsType<DComEasy.Core.Localization.LocalizedText>(item.GetType().GetProperty(property)?.GetValue(item));
                Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", localizer.Render(text, english));
            }
        }
    }

    [Fact]
    public void Uses_opc_server_list_clsid_instead_of_opcenum_appid()
    {
        Assert.Equal(
            @"CLSID\{13486D51-4821-11D2-A494-3CB306C10000}\LocalServer32",
            WindowsOpcEnumConfigurationReader.ServerListLocalServerSubKey);
    }

    [Fact]
    public async Task Registered_component_and_available_service_are_reported_separately()
    {
        var section = new OpcEnumInspectionSection(new FixedService(new OpcCoreComponentsStatus(
            new Version(3, 1, 4, 132),
            "{PRODUCT}",
            OpcEnumClassRegistered: true,
            ServerListProxyRegistered: true,
            OpcEnumPath: @"C:\Windows\SysWOW64\OpcEnum.exe",
            ServiceExists: true,
            ServiceRunning: false,
            ServiceDisabled: false,
            OpcCoreComponentsAction.None)));

        var items = await section.InspectAsync(null, default);

        Assert.Collection(
            items,
            version =>
            {
                Assert.Equal("OPC Core Components 已安装版本", version.Name);
                Assert.Equal(InspectionStatus.Passed, version.Status);
                Assert.Equal("3.1.4.132", version.Value);
            },
            registration =>
            {
                Assert.Equal("OPCEnum COM 注册（32 位）", registration.Name);
                Assert.Equal(InspectionStatus.Passed, registration.Status);
                Assert.Contains("OpcEnum.exe", registration.Value, StringComparison.OrdinalIgnoreCase);
            },
            service =>
            {
                Assert.Equal("OPCEnum Windows 服务", service.Name);
                Assert.Equal(InspectionStatus.Warning, service.Status);
                Assert.Equal("Backend.State.InstalledStopped", service.ValueText?.Key);
                Assert.Contains("启动 OPCEnum 服务", service.Detail);
                Assert.DoesNotContain("按需启动", service.Value);
            });
        Assert.All(items, item => Assert.NotEmpty(item.RequiredValue));
    }

    [Fact]
    public async Task Missing_registration_and_service_explain_how_to_repair()
    {
        var section = new OpcEnumInspectionSection(new FixedService(new OpcCoreComponentsStatus(
            null,
            null,
            OpcEnumClassRegistered: false,
            ServerListProxyRegistered: false,
            OpcEnumPath: null,
            ServiceExists: false,
            ServiceRunning: false,
            ServiceDisabled: false,
            OpcCoreComponentsAction.Install)));

        var items = await section.InspectAsync(null, default);

        Assert.All(items, item => Assert.Equal(InspectionStatus.Failed, item.Status));
        Assert.Equal(new[] { "安装运行组件", "修复组件注册", "未找到服务器发现服务。请检查本机 OPC DA 运行环境并预览安装或修复操作。" }, items.Select(item => item.Detail));
    }

    [Theory]
    [InlineData(true, true, false, InspectionStatus.Passed)]
    [InlineData(true, false, false, InspectionStatus.Warning)]
    [InlineData(true, false, true, InspectionStatus.Failed)]
    [InlineData(false, false, false, InspectionStatus.Failed)]
    public async Task Service_status_distinguishes_running_stopped_disabled_and_missing(bool exists, bool running, bool disabled, InspectionStatus expected)
    {
        var section = new OpcEnumInspectionSection(new FixedService(new(
            new Version(3, 1, 4, 132), "{PRODUCT}", true, true, "OpcEnum.exe", exists, running, disabled, OpcCoreComponentsAction.None)));
        var items = await section.InspectAsync(null, default);
        var service = Assert.Single(items, item => item.NameText?.Key == "Backend.Opc.Service");
        Assert.Equal(expected, service.Status);
        if (expected == InspectionStatus.Warning)
        {
            var english = new DComEasy.Core.Localization.TextLocalizer().Render(service.DetailText!, System.Globalization.CultureInfo.GetCultureInfo("en-US"));
            Assert.Equal("Backend.Opc.StartRecommended", service.DetailText!.Key);
            Assert.NotEmpty(english);
            Assert.DoesNotMatch("[\\p{IsCJKUnifiedIdeographs}]", english);
        }
    }

    private sealed class FixedService(OpcCoreComponentsStatus status) : IOpcCoreComponentsService
    {
        public Task<OperationResult<OpcCoreComponentsStatus>> CheckAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<OpcCoreComponentsStatus>.Success(status));

        public Task<OperationResult<OpcCoreComponentsInstallResult>> InstallOrRepairAsync(
            CancellationToken cancellationToken, bool serviceOnly = false) => throw new NotSupportedException();
    }
}
