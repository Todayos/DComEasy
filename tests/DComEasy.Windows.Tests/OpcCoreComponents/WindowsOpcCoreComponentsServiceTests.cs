using System.Runtime.InteropServices;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.OpcCoreComponents;

namespace DComEasy.Windows.Tests.OpcCoreComponents;

public sealed class WindowsOpcCoreComponentsServiceTests
{
    [Fact]
    public async Task Starting_service_cannot_run_installer_if_components_disappear()
    {
        var reader = new SequenceReader(new OpcCoreComponentsRawState(null, null, false, false, null, false, false, false));
        var runner = new StubRunner();
        var result = await Create(reader, new StubVerifier(), runner).InstallOrRepairAsync(default, serviceOnly: true);

        Assert.False(result.IsSuccess);
        Assert.Equal("stale", result.Error!.Code);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task Fresh_install_also_starts_and_rechecks_opcenum()
    {
        var reader = new SequenceReader(new(null, null, false, false, null, false, false, false),
            ReadyState() with { ServiceRunning = false }, ReadyState());
        var starter = new StubStarter();
        var result = await Create(reader, new StubVerifier(), new StubRunner(), starter: starter).InstallOrRepairAsync(default);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Status.ServiceRunning);
        Assert.True(result.Value.ServiceStarted);
        Assert.Equal(1, starter.Calls);
    }

    [Fact]
    public async Task Restart_required_install_reports_deferred_start_without_attempting_it()
    {
        var reader = new SequenceReader(new(null, null, false, false, null, false, false, false), ReadyState() with { ServiceRunning = false });
        var starter = new StubStarter();
        var result = await Create(reader, new StubVerifier(), new StubRunner { Outcome = MsiExitCodeMapper.Map(3010, "install.log") }, starter: starter).InstallOrRepairAsync(default);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.RestartRequired);
        Assert.False(result.Value.Status.ServiceRunning);
        Assert.NotNull(result.Value.WarningText);
        Assert.Equal(0, starter.Calls);
    }
    [Fact]
    public async Task Stopped_service_is_started_without_reinstalling_components()
    {
        var reader = new SequenceReader(ReadyState() with { ServiceRunning = false }, ReadyState());
        var runner = new StubRunner();
        var starter = new StubStarter();
        var result = await Create(reader, new StubVerifier(), runner, starter: starter).InstallOrRepairAsync(default);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Status.ServiceRunning);
        Assert.True(result.Value.Changed);
        Assert.Equal(1, starter.Calls);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task Starting_failure_preserves_specific_error_instead_of_claiming_success()
    {
        var starter = new StubStarter { Result = OperationResult<bool>.Failure(new("opcenum.start", "5", "access denied", ErrorConfidence.Confirmed)) };
        var result = await Create(new SequenceReader(ReadyState() with { ServiceRunning = false }), new StubVerifier(), new StubRunner(), starter: starter)
            .InstallOrRepairAsync(default);
        Assert.False(result.IsSuccess);
        Assert.Equal("opcenum.start", result.Error!.Stage);
        Assert.Equal("5", result.Error.Code);
    }

    [Fact]
    public async Task Service_still_stopped_after_start_is_not_reported_as_success()
    {
        var result = await Create(new SequenceReader(ReadyState() with { ServiceRunning = false }), new StubVerifier(), new StubRunner(), starter: new StubStarter())
            .InstallOrRepairAsync(default);
        Assert.False(result.IsSuccess);
        Assert.Equal("opcenum.start", result.Error!.Stage);
    }

    [Fact]
    public async Task Read_only_check_does_not_start_a_stopped_service()
    {
        var starter = new StubStarter();
        var result = await Create(new SequenceReader(ReadyState() with { ServiceRunning = false }), new StubVerifier(), new StubRunner(), starter: starter).CheckAsync(default);
        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.ServiceRunning);
        Assert.Equal(0, starter.Calls);
    }

    [Fact]
    public async Task Ready_components_skip_payload_and_installer()
    {
        var reader = new SequenceReader(ReadyState());
        var verifier = new StubVerifier();
        var runner = new StubRunner();
        var sut = Create(reader, verifier, runner);

        var result = await sut.InstallOrRepairAsync(default);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Changed);
        Assert.Equal(0, verifier.Calls);
        Assert.Equal(0, runner.Calls);
    }

    [Theory]
    [InlineData(Architecture.X64, "DComEasy.OpcRuntime.x64.msi", false)]
    [InlineData(Architecture.X86, "DComEasy.OpcRuntime.x86.msi", false)]
    [InlineData(Architecture.X64, "DComEasy.OpcRuntime.x64.msi", true)]
    [InlineData(Architecture.X86, "DComEasy.OpcRuntime.x86.msi", true)]
    public async Task Install_and_upgrade_use_the_verified_msi_from_the_application_directory(
        Architecture architecture, string fileName, bool upgrade)
    {
        var reader = new SequenceReader(
            new OpcCoreComponentsRawState(upgrade ? new Version(3, 0) : null,
                null, false, false, null, false, false, false),
            ReadyState());
        var verifier = new StubVerifier();
        var runner = new StubRunner();
        var sut = Create(reader, verifier, runner, architecture: architecture);

        var result = await sut.InstallOrRepairAsync(default);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Changed);
        Assert.Equal(1, verifier.Calls);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(Path.Combine(@"C:\DComEasy", fileName), verifier.LastPath);
        Assert.Equal(verifier.LastPath, runner.LastPayloadPath);
        Assert.Equal(upgrade ? OpcCoreComponentsAction.Upgrade : OpcCoreComponentsAction.Install, runner.LastAction);
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task Newer_broken_installation_repairs_by_product_code_without_old_payload()
    {
        var broken = new OpcCoreComponentsRawState(
            new Version(3, 2), "{NEWER}", false, true, null, true, false, false);
        var reader = new SequenceReader(broken, ReadyState(new Version(3, 2), "{NEWER}"));
        var verifier = new StubVerifier();
        var runner = new StubRunner();
        var sut = Create(reader, verifier, runner);

        var result = await sut.InstallOrRepairAsync(default);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, verifier.Calls);
        Assert.Equal(OpcCoreComponentsAction.Repair, runner.LastAction);
        Assert.Equal("{NEWER}", runner.LastProductCode);
    }

    [Fact]
    public async Task Installer_failure_returns_log_path_and_does_not_claim_success()
    {
        var reader = new SequenceReader(
            new OpcCoreComponentsRawState(null, null, false, false, null, false, false, false));
        var runner = new StubRunner
        {
            Outcome = MsiExitCodeMapper.Map(1603, "C:\\Logs\\opc.msi.log")
        };
        var sut = Create(reader, new StubVerifier(), runner);

        var result = await sut.InstallOrRepairAsync(default);

        Assert.False(result.IsSuccess);
        Assert.Equal("1603", result.Error!.Code);
        Assert.Contains("C:\\Logs\\opc.msi.log", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restart_required_install_survives_audit_write_failure()
    {
        var reader = new SequenceReader(
            new OpcCoreComponentsRawState(null, null, false, false, null, false, false, false),
            ReadyState());
        var runner = new StubRunner { Outcome = MsiExitCodeMapper.Map(3010, "install.log") };
        var sut = Create(reader, new StubVerifier(), runner, new ThrowingLogger());

        var result = await sut.InstallOrRepairAsync(default);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.RestartRequired);
    }

    [Fact]
    public async Task Restart_required_install_preserves_outcome_when_post_check_fails()
    {
        var reader = new ThrowingAfterFirstReader(
            new OpcCoreComponentsRawState(null, null, false, false, null, false, false, false));
        var runner = new StubRunner { Outcome = MsiExitCodeMapper.Map(3010, "install.log") };
        var sut = Create(reader, new StubVerifier(), runner);

        var result = await sut.InstallOrRepairAsync(default);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Changed);
        Assert.True(result.Value.RestartRequired);
        Assert.Contains("复检失败", result.Value.Warning);
    }

    private static WindowsOpcCoreComponentsService Create(
        IOpcCoreComponentsStateReader reader,
        IOpcInstallerPayloadVerifier verifier,
        IMsiProcessRunner runner,
        IAuditLogger? logger = null,
        IOpcEnumServiceStarter? starter = null,
        Architecture architecture = Architecture.X64) => new(
            architecture,
            "C:\\DComEasy",
            reader,
            verifier,
            runner,
            logger ?? new NullLogger(),
            starter ?? new StubStarter());

    private sealed class StubStarter : IOpcEnumServiceStarter
    {
        public int Calls;
        public OperationResult<bool> Result = OperationResult<bool>.Success(true);
        public Task<OperationResult<bool>> EnsureRunningAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }

    private static OpcCoreComponentsRawState ReadyState(
        Version? version = null,
        string productCode = "{CURRENT}") => new(
            version ?? OpcCoreComponentsManifest.Version,
            productCode,
            true,
            true,
            @"C:\Windows\SysWOW64\OpcEnum.exe",
            true,
            true,
            false);

    private sealed class SequenceReader(params OpcCoreComponentsRawState[] states)
        : IOpcCoreComponentsStateReader
    {
        private int _index;
        public int Calls { get; private set; }

        public OpcCoreComponentsRawState Read()
        {
            Calls++;
            var state = states[Math.Min(_index, states.Length - 1)];
            _index++;
            return state;
        }
    }

    private sealed class StubVerifier : IOpcInstallerPayloadVerifier
    {
        public int Calls { get; private set; }
        public string? LastPath { get; private set; }

        public OperationResult<bool> Verify(string path, OpcCoreComponentsPayload payload)
        {
            Calls++;
            LastPath = path;
            return OperationResult<bool>.Success(true);
        }
    }

    private sealed class ThrowingAfterFirstReader(OpcCoreComponentsRawState first)
        : IOpcCoreComponentsStateReader
    {
        private int _calls;
        public OpcCoreComponentsRawState Read() => _calls++ == 0
            ? first
            : throw new IOException("复检读取失败");
    }

    private sealed class ThrowingLogger : IAuditLogger
    {
        public Task WriteAsync(string eventName, IReadOnlyDictionary<string, object?> fields, CancellationToken cancellationToken) =>
            Task.FromException(new IOException("日志磁盘已满"));
    }

    private sealed class StubRunner : IMsiProcessRunner
    {
        public int Calls { get; private set; }
        public OpcCoreComponentsAction? LastAction { get; private set; }
        public string? LastProductCode { get; private set; }
        public string? LastPayloadPath { get; private set; }
        public MsiExecutionOutcome Outcome { get; init; } = MsiExitCodeMapper.Map(0, "install.log");

        public Task<MsiExecutionOutcome> RunAsync(
            OpcCoreComponentsAction action,
            string? payloadPath,
            string? productCode,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastAction = action;
            LastProductCode = productCode;
            LastPayloadPath = payloadPath;
            return Task.FromResult(Outcome);
        }
    }

    private sealed class NullLogger : IAuditLogger
    {
        public Task WriteAsync(
            string eventName,
            IReadOnlyDictionary<string, object?> fields,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
