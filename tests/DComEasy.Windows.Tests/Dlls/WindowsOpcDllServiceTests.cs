using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using DComEasy.Core.Common;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Windows.Dlls;
using DComEasy.Windows.Storage;

namespace DComEasy.Windows.Tests.Dlls;

public sealed class WindowsOpcDllServiceTests
{
    [Theory]
    [InlineData(0, "Graybox")]
    [InlineData(1, "OPC Foundation")]
    public async Task Locked_file_only_affects_the_matching_interface(int index, string vendor)
    {
        using var temp = new TestDirectory();
        var payload = CreateX86Pe();
        var files = OpcDllManifest.Files.Select(file => file with
            { Sha256 = Convert.ToHexString(SHA256.HashData(payload)) }).ToArray();
        foreach (var file in files) await File.WriteAllBytesAsync(Path.Combine(temp.Path, file.FileName), payload);
        using var locked = File.Open(Path.Combine(temp.Path, files[index].FileName), FileMode.Open, FileAccess.Read, FileShare.None);
        var runner = new FakeProcessRunner();
        var service = new WindowsOpcDllService(temp.Path, new OpcDllPathSet(temp.Path, "unused"), files,
            new RejectingBackupStore(), new NullLogger(), runner, new AlwaysRegistered(), new AlwaysActivates());
        var rows = await new DComEasy.Windows.Inspection.DllInspectionSection(service).InspectAsync(null, default);
        Assert.Equal(2, rows.Count);
        var row = rows[index];
        Assert.Equal(files[index].FileName, row.Name);
        Assert.Equal(InspectionStatus.ReadFailed, row.Status);
        Assert.False(DComEasy.Core.Configuration.RepairChoice.CanRepair(row));
        var detail = BackendText.Legacy(row.TechnicalDetail);
        Assert.Contains(files[index].FileName, detail);
        Assert.Contains(vendor, detail);
        Assert.Contains("dll.check", detail);
        Assert.Equal(InspectionStatus.Passed, rows[1 - index].Status);
        var install = await service.InstallAndRegisterAsync(new HashSet<string>(), default,
            new HashSet<string> { files[index].FileName });
        Assert.Equal("dll.check", install.Error!.Stage);
        Assert.Equal(0, runner.Calls);
    }

    [Theory]
    [InlineData(0, "Graybox")]
    [InlineData(1, "OPC Foundation")]
    public async Task Registration_failure_identifies_only_the_selected_interface(int index, string vendor)
    {
        using var temp = new TestDirectory();
        var payload = CreateX86Pe();
        var file = OpcDllManifest.Files[index] with { Sha256 = Convert.ToHexString(SHA256.HashData(payload)) };
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, file.FileName), payload);
        var target = Path.Combine(temp.Path, "target");
        var service = new WindowsOpcDllService(temp.Path, new OpcDllPathSet(target, "unused"), [file],
            new RejectingBackupStore(), new NullLogger(), new SequencedProcessRunner(false),
            new AlwaysRegistered(), new AlwaysActivates());
        var result = await service.InstallAndRegisterAsync(new HashSet<string>(), default);
        var error = result.Error!;
        Assert.Equal("dll.install", error.Stage);
        Assert.Contains(vendor + " 自动化接口注册失败", error.Message);
        Assert.Contains(file.ProgId, error.Message);
        Assert.Contains(Path.Combine(target, file.FileName), error.Message);
        Assert.Contains("已删除", error.Message);
        Assert.False(File.Exists(Path.Combine(target, file.FileName)));
        var english = new DComEasy.Core.Localization.TextLocalizer().Render(error.MessageText!,
            System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("Registration of the " + vendor + " Automation interface failed.", english);
        Assert.Contains("regsvr32", english);
    }

    [Theory]
    [InlineData(0, "Graybox", true)]
    [InlineData(1, "OPC Foundation", true)]
    [InlineData(0, "Graybox", false)]
    [InlineData(1, "OPC Foundation", false)]
    public async Task Failed_replacement_reports_both_the_cause_and_recovery(int index, string vendor, bool recovered)
    {
        using var temp = new TestDirectory();
        var payload = CreateX86Pe();
        var file = OpcDllManifest.Files[index] with { Sha256 = Convert.ToHexString(SHA256.HashData(payload)) };
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, file.FileName), payload);
        var directory = Directory.CreateDirectory(Path.Combine(temp.Path, "target")).FullName;
        var target = Path.Combine(directory, file.FileName);
        byte[] original = [1, 2, 3];
        await File.WriteAllBytesAsync(target, original);
        var service = new WindowsOpcDllService(temp.Path, new OpcDllPathSet(directory, "unused"), [file],
            new FileBackupStore(Path.Combine(temp.Path, "backups")), new NullLogger(),
            new SequencedProcessRunner(false, recovered), new AlwaysRegistered(), new AlwaysActivates());
        var result = await service.InstallAndRegisterAsync(new HashSet<string> { file.FileName }, default);
        Assert.Equal(original, await File.ReadAllBytesAsync(target));
        Assert.Equal(recovered ? "dll.install" : "dll.install-restore", result.Error!.Stage);
        Assert.Contains(vendor, result.Error.Message);
        Assert.Contains("5", result.Error.Message);
        Assert.Contains(recovered ? "已恢复并重新注册" : "恢复失败", result.Error.Message);
        if (!recovered) Assert.Contains("错误代码 3", result.Error.Message);
    }

    [Fact]
    public void Registration_process_has_a_bounded_default_timeout()
    {
        Assert.InRange(ProcessRunner.DefaultTimeout, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Already_cancelled_registration_does_not_attempt_to_start_a_process()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ProcessRunner().RunAsync("missing-registrar", [], cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Fact]
    public async Task Cancellation_before_replacement_preserves_original_without_registering_it()
    {
        using var temp = new TestDirectory();
        var targetDirectory = Path.Combine(temp.Path, "target");
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        byte[] original = [9, 8, 7];
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, "test.dll"), payload);
        var target = Path.Combine(targetDirectory, "test.dll");
        await File.WriteAllBytesAsync(target, original);
        using var cancellation = new CancellationTokenSource();
        var runner = new FakeProcessRunner();
        var service = new WindowsOpcDllService(
            temp.Path, new OpcDllPathSet(targetDirectory, "missing-registrar"),
            [new OpcDllDefinition("test.dll", Convert.ToHexString(SHA256.HashData(payload)), "Test.ProgId")],
            new CancellingBackupStore(cancellation), new NullLogger(), runner,
            new AlwaysRegistered(), new AlwaysActivates());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InstallAndRegisterAsync(new HashSet<string> { "test.dll" }, cancellation.Token));

        Assert.Equal(original, await File.ReadAllBytesAsync(target));
        Assert.Equal(0, runner.Calls);
        Assert.Equal([target], Directory.GetFiles(targetDirectory));
    }

    private sealed class CancellingBackupStore(CancellationTokenSource cancellation) : IBackupStore
    {
        public Task<string> SaveAsync(string category, ReadOnlyMemory<byte> data, CancellationToken token)
        {
            cancellation.Cancel();
            return Task.FromCanceled<string>(token);
        }
    }

    [Fact]
    public async Task Caller_cancellation_waits_for_registration_process_to_exit()
    {
        using var temp = new TestDirectory();
        using var cancellation = new CancellationTokenSource();
        var pidFile = Path.Combine(temp.Path, "registrar.pid");
        var executable = OperatingSystem.IsWindows()
            ? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe")
            : "/bin/sh";
        string[] arguments = OperatingSystem.IsWindows()
            ? ["-NoProfile", "-NonInteractive", "-Command",
                $"[IO.File]::WriteAllText('{pidFile.Replace("'", "''")}', [string]$PID); Start-Sleep -Seconds 30"]
            : ["-c", "echo $$ > \"$1\"; exec sleep 30", "registrar", pidFile];
        var run = new ProcessRunner().RunAsync(executable, arguments, cancellation.Token);
        Process? registrar = null;
        try
        {
            using var started = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!File.Exists(pidFile) || new FileInfo(pidFile).Length == 0)
                await Task.Delay(20, started.Token);
            registrar = Process.GetProcessById(int.Parse(await File.ReadAllTextAsync(pidFile)));

            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            Assert.True(registrar.HasExited, "Cancellation returned while the registration process was still running.");
        }
        finally
        {
            cancellation.Cancel();
            try { await run; } catch (OperationCanceledException) { }
            if (registrar is not null)
            {
                if (!registrar.HasExited)
                {
                    registrar.Kill(entireProcessTree: true);
                    await registrar.WaitForExitAsync();
                }
                registrar.Dispose();
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelled_install_restores_target_before_propagating_cancellation(bool targetExisted)
    {
        using var temp = new TestDirectory();
        var targetDirectory = Path.Combine(temp.Path, "target");
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        byte[] original = [9, 8, 7];
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, "test.dll"), payload);
        var target = Path.Combine(targetDirectory, "test.dll");
        if (targetExisted) await File.WriteAllBytesAsync(target, original);
        using var cancellation = new CancellationTokenSource();
        var runner = new CancellingProcessRunner(cancellation, target, original);
        var service = CreateCancellableService(temp.Path, targetDirectory, payload, runner);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InstallAndRegisterAsync(new HashSet<string> { "test.dll" }, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        if (targetExisted)
        {
            Assert.Equal(original, await File.ReadAllBytesAsync(target));
            Assert.True(runner.RestoredRegistration);
        }
        else
        {
            Assert.False(File.Exists(target));
        }
        Assert.Empty(Directory.GetFiles(targetDirectory, "*.rollback"));
        Assert.Empty(Directory.GetFiles(targetDirectory, "*.tmp"));
    }

    [Fact]
    public async Task Cancelled_install_reports_restore_failure_instead_of_hiding_it_as_cancellation()
    {
        using var temp = new TestDirectory();
        var targetDirectory = Path.Combine(temp.Path, "target");
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        byte[] original = [9, 8, 7];
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, "test.dll"), payload);
        var target = Path.Combine(targetDirectory, "test.dll");
        await File.WriteAllBytesAsync(target, original);
        using var cancellation = new CancellationTokenSource();
        var runner = new CancellingProcessRunner(cancellation, target, original, restoreExitCode: 5);
        var service = CreateCancellableService(temp.Path, targetDirectory, payload, runner);

        var result = await service.InstallAndRegisterAsync(
            new HashSet<string> { "test.dll" }, cancellation.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal("dll.install-restore", result.Error!.Stage);
        Assert.Equal(original, await File.ReadAllBytesAsync(target));
        Assert.Contains("恢复", result.Error.Message);
    }

    private static WindowsOpcDllService CreateCancellableService(
        string root, string targetDirectory, byte[] payload, IProcessRunner runner) => new(
        root, new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
        [new OpcDllDefinition("test.dll", Convert.ToHexString(SHA256.HashData(payload)), "Test.ProgId")],
        new FileBackupStore(Path.Combine(root, "backups")), new NullLogger(), runner,
        new AlwaysRegistered(), new AlwaysActivates());

    private sealed class CancellingProcessRunner(
        CancellationTokenSource cancellation, string target, byte[] original,
        int restoreExitCode = 0) : IProcessRunner
    {
        private bool _cancelled;
        public bool RestoredRegistration { get; private set; }

        public Task<int> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken token)
        {
            if (!_cancelled)
            {
                _cancelled = true;
                Assert.NotEqual(original, File.ReadAllBytes(target));
                cancellation.Cancel();
                return Task.FromCanceled<int>(token);
            }

            token.ThrowIfCancellationRequested();
            Assert.Equal(original, File.ReadAllBytes(target));
            RestoredRegistration = true;
            return Task.FromResult(restoreExitCode);
        }
    }

    [Fact]
    public async Task Only_selected_dll_is_checked_for_installation()
    {
        using var temp = new TestDirectory();
        var target = Directory.CreateDirectory(Path.Combine(temp.Path, "target")).FullName;
        var payload = CreateX86Pe();
        await File.WriteAllBytesAsync(Path.Combine(temp.Path, "selected.dll"), payload);
        await File.WriteAllBytesAsync(Path.Combine(target, "selected.dll"), payload);
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        var process = new FakeProcessRunner();
        var service = new WindowsOpcDllService(temp.Path, new OpcDllPathSet(target, "missing-registrar"),
            [new("other.dll", hash, "Other.ProgId"), new("selected.dll", hash, "Test.ProgId")],
            new RejectingBackupStore(), new NullLogger(), process, new AlwaysRegistered(), new AlwaysActivates());

        var result = await service.InstallAndRegisterAsync(new HashSet<string>(), default,
            new HashSet<string> { "selected.dll" });

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
        Assert.False(File.Exists(Path.Combine(target, "other.dll")));
        Assert.Equal(0, process.Calls);
    }

    [Fact]
    public async Task Different_target_without_confirmation_is_not_modified()
    {
        using var temp = new TestDirectory();
        var payloadDirectory = temp.Path;
        var targetDirectory = Path.Combine(temp.Path, "target");
        Directory.CreateDirectory(payloadDirectory);
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        var source = Path.Combine(payloadDirectory, "test.dll");
        var target = Path.Combine(targetDirectory, "test.dll");
        await File.WriteAllBytesAsync(source, payload);
        var original = new byte[] { 9, 8, 7 };
        await File.WriteAllBytesAsync(target, original);
        var definition = new OpcDllDefinition(
            "test.dll",
            Convert.ToHexString(SHA256.HashData(payload)),
            "Test.ProgId");
        var process = new FakeProcessRunner();
        var service = new WindowsOpcDllService(
            temp.Path,
            new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
            [definition],
            new RejectingBackupStore(),
            new NullLogger(),
            process,
            new AlwaysRegistered(),
            new AlwaysActivates());

        var result = await service.InstallAndRegisterAsync(new HashSet<string>(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(OpcDllState.NeedsReplacementConfirmation, Assert.Single(result.Value!).State);
        Assert.Equal(original, await File.ReadAllBytesAsync(target));
        Assert.Equal(0, process.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Persisted_backup_can_be_restored_by_a_new_service_instance(bool inUse)
    {
        using var temp = new TestDirectory();
        var payloadDirectory = temp.Path;
        var targetDirectory = Path.Combine(temp.Path, "target");
        var backupDirectory = Path.Combine(temp.Path, "backups");
        Directory.CreateDirectory(payloadDirectory);
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        var original = new byte[] { 9, 8, 7 };
        await File.WriteAllBytesAsync(Path.Combine(payloadDirectory, "test.dll"), payload);
        await File.WriteAllBytesAsync(Path.Combine(targetDirectory, "test.dll"), original);
        var definition = new OpcDllDefinition(
            "test.dll", Convert.ToHexString(SHA256.HashData(payload)), "Test.ProgId");
        WindowsOpcDllService CreateService() => new(
            temp.Path,
            new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
            [definition],
            new FileBackupStore(backupDirectory),
            new NullLogger(),
            new FakeProcessRunner(),
            new AlwaysRegistered(),
            new AlwaysActivates());

        var install = await CreateService().InstallAndRegisterAsync(
            new HashSet<string> { "test.dll" }, default);
        var backupId = Assert.Single(Directory.GetFiles(backupDirectory, "*.bin"));
        Assert.True(install.IsSuccess);

        var target = Path.Combine(targetDirectory, "test.dll");
        if (inUse)
        {
            using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var busy = await CreateService().RestoreAsync(backupId, default);
                Assert.Equal("80070020", busy.Error!.Code);
                Assert.NotNull(busy.Error.Suggestion);
            }
            Assert.Equal(payload, await File.ReadAllBytesAsync(target));
            Assert.Empty(Directory.GetFiles(targetDirectory, "*.tmp"));
        }
        using var reader = inUse ? File.Open(target,
            FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
        var restore = await CreateService().RestoreAsync(backupId, default);

        Assert.True(restore.IsSuccess, restore.Error?.Message);
        Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(targetDirectory, "test.dll")));
    }

    [Fact]
    public async Task Restore_rejects_persisted_target_outside_managed_directory()
    {
        using var temp = new TestDirectory();
        var targetDirectory = Path.Combine(temp.Path, "target");
        var backupDirectory = Path.Combine(temp.Path, "backups");
        Directory.CreateDirectory(targetDirectory);
        var content = new byte[] { 1, 2, 3 };
        var digest = Convert.ToHexString(SHA256.HashData(content));
        var store = new FileBackupStore(backupDirectory);
        var backupId = await store.SaveWithMetadataAsync(
            "dll-test.dll", content, new BackupMetadata(Path.Combine(temp.Path, "outside.dll"), digest), default);
        var definition = new OpcDllDefinition("test.dll", digest, "Test.ProgId");
        var service = new WindowsOpcDllService(
            temp.Path,
            new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
            [definition], store, new NullLogger(), new FakeProcessRunner(),
            new AlwaysRegistered(), new AlwaysActivates());

        var restore = await service.RestoreAsync(backupId, default);

        Assert.False(restore.IsSuccess);
        Assert.Equal("unsafe-target", restore.Error!.Code);
        Assert.False(File.Exists(Path.Combine(temp.Path, "outside.dll")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_install_reports_restore_registration_failure(bool restoreThrows)
    {
        using var temp = new TestDirectory();
        var payloadDirectory = temp.Path;
        var targetDirectory = Path.Combine(temp.Path, "target");
        Directory.CreateDirectory(payloadDirectory);
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        var original = new byte[] { 9, 8, 7 };
        await File.WriteAllBytesAsync(Path.Combine(payloadDirectory, "test.dll"), payload);
        var target = Path.Combine(targetDirectory, "test.dll");
        await File.WriteAllBytesAsync(target, original);
        var definition = new OpcDllDefinition(
            "test.dll", Convert.ToHexString(SHA256.HashData(payload)), "Test.ProgId");
        var runner = new SequencedProcessRunner(restoreThrows);
        var service = new WindowsOpcDllService(
            temp.Path,
            new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
            [definition], new FileBackupStore(Path.Combine(temp.Path, "backups")),
            new NullLogger(), runner, new AlwaysRegistered(), new AlwaysActivates());

        var result = await service.InstallAndRegisterAsync(
            new HashSet<string> { "test.dll" }, default);

        Assert.False(result.IsSuccess);
        Assert.Equal("dll.install-restore", result.Error!.Stage);
        Assert.Contains("原始失败", result.Error.Message);
        Assert.Contains("恢复", result.Error.Message);
        Assert.Equal(original, await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task Missing_sidecar_and_corrupted_backup_cannot_use_in_memory_fallback()
    {
        using var temp = new TestDirectory();
        var payloadDirectory = temp.Path;
        var targetDirectory = Path.Combine(temp.Path, "target");
        var backupDirectory = Path.Combine(temp.Path, "backups");
        Directory.CreateDirectory(payloadDirectory);
        Directory.CreateDirectory(targetDirectory);
        var payload = CreateX86Pe();
        var original = new byte[] { 9, 8, 7 };
        await File.WriteAllBytesAsync(Path.Combine(payloadDirectory, "test.dll"), payload);
        var target = Path.Combine(targetDirectory, "test.dll");
        await File.WriteAllBytesAsync(target, original);
        var definition = new OpcDllDefinition(
            "test.dll", Convert.ToHexString(SHA256.HashData(payload)), "Test.ProgId");
        var service = new WindowsOpcDllService(
            temp.Path, new OpcDllPathSet(targetDirectory, Path.Combine(targetDirectory, "regsvr32.exe")),
            [definition], new FileBackupStore(backupDirectory), new NullLogger(),
            new FakeProcessRunner(), new AlwaysRegistered(), new AlwaysActivates());
        Assert.True((await service.InstallAndRegisterAsync(
            new HashSet<string> { "test.dll" }, default)).IsSuccess);
        var backupId = Assert.Single(Directory.GetFiles(backupDirectory, "*.bin"));
        File.Delete(backupId + ".metadata.json");
        await File.WriteAllBytesAsync(backupId, new byte[] { 6, 6, 6 });
        var installed = await File.ReadAllBytesAsync(target);

        var restore = await service.RestoreAsync(backupId, default);

        Assert.False(restore.IsSuccess);
        Assert.Equal("hash-mismatch", restore.Error!.Code);
        Assert.Equal(installed, await File.ReadAllBytesAsync(target));
    }

    private static byte[] CreateX86Pe()
    {
        var bytes = new byte[128];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x3c, 4), 0x50);
        "PE\0\0"u8.CopyTo(bytes.AsSpan(0x50));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x54, 2), 0x014c);
        return bytes;
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public int Calls { get; private set; }
        public Task<int> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(0);
        }
    }

    private sealed class SequencedProcessRunner(bool restoreThrows, bool recovered = false) : IProcessRunner
    {
        private int _calls;
        public Task<int> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken token)
        {
            _calls++;
            if (_calls == 1)
                return Task.FromResult(5);
            return restoreThrows
                ? Task.FromException<int>(new TimeoutException("恢复注册超时"))
                : Task.FromResult(recovered ? 0 : 3);
        }
    }

    private sealed class RejectingBackupStore : IBackupStore
    {
        public Task<string> SaveAsync(string category, ReadOnlyMemory<byte> data, CancellationToken token) =>
            throw new Xunit.Sdk.XunitException("未确认替换时不应创建备份。");
    }

    private sealed class NullLogger : IAuditLogger
    {
        public Task WriteAsync(string eventName, IReadOnlyDictionary<string, object?> fields, CancellationToken token) =>
            Task.CompletedTask;
    }

    private sealed class AlwaysRegistered : IOpcRegistrationVerifier
    {
        public bool PointsTo(OpcDllDefinition definition, string expectedPath) => true;
    }

    private sealed class AlwaysActivates : IComActivator
    {
        public OperationResult<bool> ActivateAndRelease(string progId) => OperationResult<bool>.Success(true);
    }
}
