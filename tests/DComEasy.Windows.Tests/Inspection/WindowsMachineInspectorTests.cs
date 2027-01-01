using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class WindowsMachineInspectorTests
{
    [Fact]
    public async Task Progress_counts_completed_checks_including_failed_sections_and_finishes_once()
    {
        IMachineInspector inspector = new WindowsMachineInspector(
        [
            new FixedSection(new InspectionItem("DCOM", "test", "ready", InspectionStatus.Passed, null)),
            new ThrowingSection("failed section")
        ]);
        var progress = new ProgressRecorder();

        var result = await inspector.InspectAsync(null, default, progress);

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(progress.Values);
        Assert.Equal(0, progress.Values[0].CompletedSteps);
        Assert.All(progress.Values, value => Assert.Equal(6, value.TotalSteps));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6 }, progress.Values.Select(value => value.CompletedSteps).Distinct());
        Assert.Equal(progress.Values.Select(value => value.CompletedSteps).Order(),
            progress.Values.Select(value => value.CompletedSteps));
        Assert.Single(progress.Values, value => value.CompletedSteps == value.TotalSteps);
        Assert.Contains(result.Value!.Items, item => item.Status == InspectionStatus.Failed);
    }

    [Fact]
    public async Task Cancelled_inspection_must_not_report_completion()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        IMachineInspector inspector = new WindowsMachineInspector([new FixedSection()]);
        var progress = new ProgressRecorder();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inspector.InspectAsync(null, cancellation.Token, progress));

        Assert.DoesNotContain(progress.Values, value => value.CompletedSteps == value.TotalSteps);
    }

    private sealed class ProgressRecorder : IProgress<MachineInspectionProgress>
    {
        internal List<MachineInspectionProgress> Values { get; } = [];
        public void Report(MachineInspectionProgress value) => Values.Add(value);
    }

    [Fact]
    public async Task Configured_protocol_priority_is_preserved_before_available_choices()
    {
        var inspector = new WindowsMachineInspector(new FixedUserLookup(), new FixedDllService(),
            new FixedDcomReader { Protocols = ["ncacn_np", "ncacn_ip_tcp"] },
            new FixedCurrentUserReader(), new FixedOpcEnumReader());

        var result = await inspector.InspectAsync(null, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "ncacn_np", "ncacn_ip_tcp" },
            result.Value!.DcomProtocols.Select(protocol => protocol.Code));
        Assert.All(result.Value.DcomProtocols, protocol => Assert.True(protocol.IsConfigured));
    }

    [Fact]
    public async Task Document_inspection_contains_only_user_dll_and_dcom_requirements()
    {
        var inspector = new WindowsMachineInspector(
            new FixedUserLookup(),
            new FixedDllService(),
            new FixedDcomReader(),
            new FixedCurrentUserReader(),
            new FixedOpcEnumReader());

        var result = await inspector.InspectAsync("opcuser", default);

        Assert.True(result.IsSuccess);
        Assert.Equal(8, result.Value!.Items.Count);
        Assert.Equal(2, result.Value.Items.Count(item => item.Category == "DCOM"));
        var currentUser = Assert.Single(result.Value.Items, item => item.Category == "当前用户");
        Assert.Equal("CLIENT-PC\\operator", currentUser.Value);
        Assert.Equal(2, result.Value.Items.Count(item => item.Category == "OPC DLL"));
        Assert.Equal(3, result.Value.Items.Count(item => item.Category == "OPCEnum"));
        Assert.DoesNotContain(result.Value.Items, item =>
            item.Category is "系统" or "网络" or "服务" or "端口" or "防火墙");
        Assert.All(result.Value.Items, item => Assert.NotEmpty(item.RequiredValue));
        Assert.Equal(7, result.Value.DcomPermissions.Count);
        Assert.Contains(result.Value.DcomPermissions, state => state.PrincipalKey == "{OPC_USER}");
        Assert.Equal(24, result.Value.DcomRolePermissions.Count);
        Assert.Equal(DcomPermissionArea.Access, result.Value.DcomRolePermissions[0].Area);
        Assert.Equal(DcomPermissionArea.LaunchAndActivation, result.Value.DcomRolePermissions[12].Area);
        Assert.Equal(24, result.Value.DcomConfigurationPermissions.Count);
        Assert.DoesNotContain(result.Value.DcomConfigurationPermissions,
            row => row.PrincipalName == "OPC 用户");
        Assert.Collection(
            result.Value.DcomProtocols,
            protocol =>
            {
                Assert.Equal("ncacn_ip_tcp", protocol.Code);
                Assert.True(protocol.IsConfigured);
            },
            protocol =>
            {
                Assert.Equal("ncacn_np", protocol.Code);
                Assert.False(protocol.IsConfigured);
            });
    }

    [Fact]
    public async Task Failed_section_is_reported_without_hiding_other_sections()
    {
        var inspector = new WindowsMachineInspector(
        [
            new FixedSection(new InspectionItem(
                "系统", "计算机名", "TEST-PC", InspectionStatus.Passed, null)),
            new ThrowingSection("防火墙"),
            new FixedSection(new InspectionItem(
                "端口", "TCP 135", "正在监听", InspectionStatus.Passed, null))
        ]);

        var result = await inspector.InspectAsync("opcuser", default);

        Assert.True(result.IsSuccess);
        Assert.Collection(
            result.Value!.Items,
            item => Assert.Equal("TEST-PC", item.Value),
            item =>
            {
                Assert.Equal("防火墙", item.Category);
                Assert.Equal(InspectionStatus.Failed, item.Status);
                Assert.Contains("boom", item.Detail);
            },
            item => Assert.Equal("正在监听", item.Value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Inspection_and_configuration_use_saved_permissions_instead_of_system_defaults(bool throwOnDefaultRead)
    {
        if (!OperatingSystem.IsWindows()) return;

        var inspector = new WindowsMachineInspector(
            new FixedUserLookup(),
            new FixedDllService(),
            new DifferentAclDcomReader { ThrowOnDefaultRead = throwOnDefaultRead },
            new FixedCurrentUserReader(),
            new FixedOpcEnumReader());

        var result = await inspector.InspectAsync("opcuser", default);

        Assert.True(result.Value!.DcomRolePermissions.Count > 0,
            string.Join(" | ", result.Value.Items.Select(item => item.Detail)));
        var effective = result.Value!.DcomRolePermissions[0];
        var configured = result.Value.DcomConfigurationPermissions[0];
        Assert.Equal(DcomPermissionApplicationState.Configured,
            effective.ApplicationState);
        Assert.True(effective.Rights.HasFlag(DcomRights.ExecuteRemote));
        Assert.True(configured.Rights.HasFlag(DcomRights.ExecuteRemote));
        Assert.True(result.Value.DcomPermissions.Single(permission => permission.PrincipalKey == "S-1-5-32-544")
            .AccessRights.HasFlag(DcomRights.ExecuteRemote));
    }

    private sealed class FixedSection(params InspectionItem[] items) : IInspectionSection
    {
        public string Name => "fixed";
        public Task<IReadOnlyList<InspectionItem>> InspectAsync(
            string? opcUserName,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InspectionItem>>(items);
    }

    private sealed class ThrowingSection(string name) : IInspectionSection
    {
        public string Name => name;
        public Task<IReadOnlyList<InspectionItem>> InspectAsync(
            string? opcUserName,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }

    private sealed class FixedUserLookup : ILocalUserLookup
    {
        public Task<OperationResult<LocalUserCheck>> LookupAsync(
            string userName,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<LocalUserCheck>.Success(
                new LocalUserCheck(
                    userName,
                    SidValue.Parse("S-1-5-21-1-2-3-1001"),
                    LocalUserState.Enabled,
                    PasswordValid: false)));
    }

    private sealed class FixedDllService : IOpcDllService
    {
        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> CheckAsync(
            CancellationToken cancellationToken)
        {
            IReadOnlyList<OpcDllStatus> statuses = OpcDllManifest.Files
                .Select(definition => new OpcDllStatus(
                    definition,
                    definition.FileName,
                    $"C:/Windows/SysWOW64/{definition.FileName}",
                    OpcDllState.Ready,
                    RegistryValid: true,
                    ActivationValid: true))
                .ToArray();
            return Task.FromResult(OperationResult<IReadOnlyList<OpcDllStatus>>.Success(statuses));
        }

        public Task<OperationResult<IReadOnlyList<OpcDllStatus>>> InstallAndRegisterAsync(
            IReadOnlySet<string> confirmedReplacementFileNames,
            CancellationToken cancellationToken, IReadOnlySet<string>? selectedFiles = null) => throw new NotSupportedException();

        public Task<OperationResult<bool>> RestoreAsync(
            string backupId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedDcomReader : IDcomDocumentConfigurationReader
    {
        public IReadOnlyCollection<string> Protocols { get; init; } = ["ncacn_ip_tcp"];
        public int? ReadAuthenticationLevel() => 1;
        public IReadOnlyCollection<string> ReadProtocols() => Protocols;
        public IReadOnlyCollection<string> ReadAvailableProtocols() => ["ncacn_ip_tcp", "ncacn_np"];
        public byte[]? ReadSystemDefaultAcl(string registryValueName) => null;
        public byte[]? ReadConfiguredAcl(string registryValueName) => null;
        public bool IsAclExplicit(string registryValueName) => false;
    }

    private sealed class DifferentAclDcomReader : IDcomDocumentConfigurationReader
    {
        public bool ThrowOnDefaultRead { get; init; }
        private readonly byte[] _effective = Convert.FromBase64String(
            "AQAEgBQAAAAkAAAAAAAAADQAAAABAgAAAAAABSAAAAAgAgAAAQIAAAAAAAUgAAAAIAIAAAIAIAABAAAAAAAYAAMAAAABAgAAAAAABSAAAAAgAgAA");
        private readonly byte[] _configured = Convert.FromBase64String(
            "AQAEgBQAAAAkAAAAAAAAADQAAAABAgAAAAAABSAAAAAgAgAAAQIAAAAAAAUgAAAAIAIAAAIAIAABAAAAAAAYAAcAAAABAgAAAAAABSAAAAAgAgAA");

        public int? ReadAuthenticationLevel() => 1;
        public IReadOnlyCollection<string> ReadProtocols() => ["ncacn_ip_tcp"];
        public byte[]? ReadSystemDefaultAcl(string registryValueName) => ThrowOnDefaultRead
            ? throw new InvalidOperationException("System defaults must not be read when a configured ACL exists.")
            : _effective;
        public byte[]? ReadConfiguredAcl(string registryValueName) => _configured;
        public bool IsAclExplicit(string registryValueName) => true;
    }

    private sealed class FixedCurrentUserReader : ICurrentUserReader
    {
        public CurrentUserIdentity Read() => new("CLIENT-PC\\operator", "S-1-5-21-1001");
    }

    private sealed class FixedOpcEnumReader : IOpcEnumConfigurationReader
    {
        public OpcEnumConfiguration Read() => new(
            ClassRegistered: true,
            InterfaceRegistered: true,
            LocalServerPath: @"C:\Windows\SysWOW64\OpcEnum.exe",
            ServiceExists: true,
            ServiceRunning: true,
            ServiceDisabled: false);
    }

}
