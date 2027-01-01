using static DComEasy.Core.Common.BackendText;
using System.Globalization;
using Microsoft.Win32;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Dcom;

internal interface IDcomBasicRegistryAccessor
{
    DcomBasicConfigurationSnapshot Read();
    void WriteAuthenticationLevel(int value);
    void DeleteAuthenticationLevel();
    void WriteProtocols(IReadOnlyList<string> protocols);
}

internal sealed class WindowsDcomBasicRegistryAccessor(Func<RegistryKey>? openMachine = null) : IDcomBasicRegistryAccessor
{
    private readonly Func<RegistryKey> _openMachine = openMachine ?? OpenLocalMachine;
    private const string OlePath = @"SOFTWARE\Microsoft\Ole";
    private const string RpcPath = @"SOFTWARE\Microsoft\Rpc";
    private const string ClientProtocolsPath = @"SOFTWARE\Microsoft\Rpc\ClientProtocols";

    public DcomBasicConfigurationSnapshot Read()
    {
        EnsureWindows();
        using var machine = _openMachine();
        using var ole = machine.OpenSubKey(OlePath);
        var rawAuthentication = ole?.GetValue("LegacyAuthenticationLevel");
        var valid = TryConvertAuthenticationLevel(rawAuthentication, out var authenticationLevel);

        using var protocolsKey = machine.OpenSubKey(RpcPath);
        var configured = ReadProtocols(protocolsKey);
        using var clientProtocolsKey = machine.OpenSubKey(ClientProtocolsPath);
        var available = configured
            .Concat(ReadClientProtocols(clientProtocolsKey))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new DcomBasicConfigurationSnapshot(
            authenticationLevel,
            valid,
            configured)
        {
            AuthenticationLevelValueExists = rawAuthentication is not null,
            AvailableProtocols = available
        };
    }

    public void WriteAuthenticationLevel(int value)
    {
        EnsureWindows();
        using var machine = _openMachine();
        using var ole = machine.CreateSubKey(OlePath, writable: true)
                        ?? throw TextException<InvalidOperationException>(B("Dcom.RegistryOpen"));
        ole.SetValue("LegacyAuthenticationLevel", value, RegistryValueKind.DWord);
    }

    public void DeleteAuthenticationLevel()
    {
        EnsureWindows();
        using var machine = _openMachine();
        using var ole = machine.CreateSubKey(OlePath, writable: true)
                        ?? throw TextException<InvalidOperationException>(B("Dcom.RegistryOpen"));
        ole.DeleteValue("LegacyAuthenticationLevel", throwOnMissingValue: false);
    }

    public void WriteProtocols(IReadOnlyList<string> protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        var normalized = DcomProtocols.Normalize(protocols);
        EnsureWindows();
        using var machine = _openMachine();
        using var rpc = machine.CreateSubKey(RpcPath, writable: true)
                        ?? throw TextException<InvalidOperationException>(B("Dcom.ProtocolRegistryOpen"));
        rpc.SetValue("DCOM Protocols", normalized.ToArray(), RegistryValueKind.MultiString);
    }

    internal static IReadOnlyList<string> ReadProtocols(RegistryKey? rpcKey) =>
        rpcKey?.GetValue("DCOM Protocols") is string[] protocols
            ? DcomProtocols.Normalize(protocols)
            : [];

    internal static IReadOnlyList<string> ReadClientProtocols(RegistryKey? protocolsKey)
    {
        if (protocolsKey is null) return [];
        return DcomProtocols.Normalize(protocolsKey.GetValueNames())
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool TryConvertAuthenticationLevel(object? raw, out int? value)
    {
        if (raw is null)
        {
            value = null;
            return true;
        }

        try
        {
            value = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            return value is >= 1 and <= 6;
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
        {
            value = int.MinValue;
            return false;
        }
    }

    private static RegistryKey OpenLocalMachine() => RegistryKey.OpenBaseKey(
        RegistryHive.LocalMachine,
        global::System.Environment.Is64BitOperatingSystem
            ? RegistryView.Registry64
            : RegistryView.Registry32);

    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
            throw TextException<PlatformNotSupportedException>(B("Platform.DcomBasic"));
    }
}

public sealed class RegistryDcomBasicConfigurationStore : IDcomBasicConfigurationStore
{
    private readonly IDcomBasicRegistryAccessor _registry;
    private readonly IAuditLogger _logger;

    public RegistryDcomBasicConfigurationStore(IAuditLogger logger)
        : this(new WindowsDcomBasicRegistryAccessor(), logger)
    {
    }

    internal RegistryDcomBasicConfigurationStore(
        IDcomBasicRegistryAccessor registry,
        IAuditLogger logger)
    {
        _registry = registry;
        _logger = logger;
    }

    public OperationResult<DcomBasicConfigurationSnapshot> Read()
    {
        try { return OperationResult<DcomBasicConfigurationSnapshot>.Success(_registry.Read()); }
        catch (Exception exception)
        {
            return OperationResult<DcomBasicConfigurationSnapshot>.Failure(
                Error("read-failed", B("Dcom.BasicRead"), exception));
        }
    }

    public Task<OperationResult<DcomBasicConfigurationSnapshot>> ReadAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Read());
    }

    public Task<OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>> PreviewAsync(
        DcomBasicConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (request.Protocols is not null
                && DcomProtocols.Normalize(request.Protocols).Count == 0)
            {
                return Task.FromResult(OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>.Failure(
                    ProtocolRequiredError()));
            }

            return Task.FromResult(OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>.Success(
                Changes(_registry.Read(), request)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Task.FromResult(OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>.Failure(
                Error("preview-failed", B("Dcom.BasicRead"), exception)));
        }
    }

    public async Task<OperationResult<DcomBasicConfigurationSnapshot>> ApplyAsync(
        DcomBasicConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var before = _registry.Read();
            var requestedProtocols = request.Protocols is null
                ? null
                : DcomProtocols.Normalize(request.Protocols);
            if (request.Protocols is not null && requestedProtocols!.Count == 0)
            {
                return OperationResult<DcomBasicConfigurationSnapshot>.Failure(ProtocolRequiredError());
            }

            var requestedAuthentication = request.AuthenticationLevel.ToRegistryValue();
            if (requestedAuthentication is not null
                && before.ExplicitAuthenticationLevel != requestedAuthentication)
            {
                _registry.WriteAuthenticationLevel(requestedAuthentication.Value);
            }

            var protocolsChanged = requestedProtocols is not null
                                   && !ProtocolSequenceEqual(before.Protocols, requestedProtocols);
            if (protocolsChanged)
            {
                _registry.WriteProtocols(requestedProtocols!);
            }

            var after = _registry.Read();
            if (requestedAuthentication is not null
                && after.ExplicitAuthenticationLevel != requestedAuthentication)
            {
                return OperationResult<DcomBasicConfigurationSnapshot>.Failure(new OperationError(
                    "dcom.basic", "verification-failed", B("Dcom.AuthenticationVerify"),
                    ErrorConfidence.Confirmed));
            }

            if (requestedProtocols is not null
                && !ProtocolSequenceEqual(after.Protocols, requestedProtocols))
            {
                return OperationResult<DcomBasicConfigurationSnapshot>.Failure(new OperationError(
                    "dcom.basic", "verification-failed", B("Dcom.ProtocolVerify"),
                    ErrorConfidence.Confirmed));
            }

            _ = await _logger.TryWriteAsync(
                "dcom.basic.applied",
                new Dictionary<string, object?>
                {
                    ["authenticationLevel"] = after.ExplicitAuthenticationLevel,
                    ["authenticationChanged"] = requestedAuthentication is not null
                                                   && before.ExplicitAuthenticationLevel != requestedAuthentication,
                    ["protocolsChanged"] = protocolsChanged,
                    ["protocols"] = string.Join(",", after.Protocols)
                },
                cancellationToken).ConfigureAwait(false);
            return OperationResult<DcomBasicConfigurationSnapshot>.Success(after);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return OperationResult<DcomBasicConfigurationSnapshot>.Failure(
                Error("apply-failed", B("Dcom.BasicWrite"), exception));
        }
    }

    public async Task<OperationResult<bool>> RestoreAsync(
        DcomBasicConfigurationSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (snapshot.AuthenticationLevelValueExists)
            {
                if (snapshot.ExplicitAuthenticationLevel is null)
                {
                    return OperationResult<bool>.Failure(new OperationError(
                        "dcom.basic.restore",
                        "snapshot-invalid",
                        B("Dcom.BasicRestoreSnapshot"),
                        ErrorConfidence.Confirmed));
                }

                _registry.WriteAuthenticationLevel(snapshot.ExplicitAuthenticationLevel.Value);
            }
            else
            {
                _registry.DeleteAuthenticationLevel();
            }

            _registry.WriteProtocols(snapshot.Protocols);
            var restored = _registry.Read();
            var authenticationMatches = restored.AuthenticationLevelValueExists
                                        == snapshot.AuthenticationLevelValueExists
                                        && (!snapshot.AuthenticationLevelValueExists
                                            || restored.ExplicitAuthenticationLevel
                                            == snapshot.ExplicitAuthenticationLevel)
                                        && restored.AuthenticationLevelValueValid
                                        == snapshot.AuthenticationLevelValueValid;
            var protocolsMatch = ProtocolSequenceEqual(restored.Protocols, snapshot.Protocols);
            var verified = authenticationMatches && protocolsMatch;
            _ = await _logger.TryWriteAsync(
                "dcom.basic.restored",
                new Dictionary<string, object?>
                {
                    ["authenticationLevel"] = restored.ExplicitAuthenticationLevel,
                    ["authenticationValueExists"] = restored.AuthenticationLevelValueExists,
                    ["authenticationValueValid"] = restored.AuthenticationLevelValueValid,
                    ["protocols"] = string.Join(",", restored.Protocols),
                    ["verified"] = verified
                },
                cancellationToken).ConfigureAwait(false);
            return verified
                ? OperationResult<bool>.Success(true)
                : OperationResult<bool>.Failure(new OperationError(
                    "dcom.basic.restore",
                    "verification-failed",
                    B("Dcom.BasicRestoreVerify"),
                    ErrorConfidence.Confirmed));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return OperationResult<bool>.Failure(
                Error("restore-failed", B("Dcom.BasicRestore"), exception));
        }
    }

    private static IReadOnlyList<DcomBasicConfigurationChange> Changes(
        DcomBasicConfigurationSnapshot snapshot,
        DcomBasicConfigurationRequest request)
    {
        var result = new List<DcomBasicConfigurationChange>();
        var requestedAuthentication = request.AuthenticationLevel.ToRegistryValue();
        if (requestedAuthentication is not null
            && snapshot.ExplicitAuthenticationLevel != requestedAuthentication)
        {
            result.Add(new DcomBasicConfigurationChange(
                B("Dcom.Authentication"),
                snapshot.AuthenticationLevelValueValid
                    ? DcomAuthenticationLevels.RegistryValueMessage(snapshot.ExplicitAuthenticationLevel)
                    : B("Authentication.Invalid", snapshot.ExplicitAuthenticationLevel),
                DcomAuthenticationLevels.RegistryValueMessage(requestedAuthentication)));
        }

        var requestedProtocols = request.Protocols is null
            ? null
            : DcomProtocols.Normalize(request.Protocols);
        if (requestedProtocols is not null
            && !ProtocolSequenceEqual(snapshot.Protocols, requestedProtocols))
        {
            result.Add(new DcomBasicConfigurationChange(
                B("Dcom.Protocols"),
                snapshot.Protocols.Count == 0 ? B("Dcom.NotExplicit") : string.Join("，", snapshot.Protocols),
                requestedProtocols.Count == 0 ? B("Dcom.NoneInvalid") : string.Join("，", requestedProtocols)));
        }

        return result;
    }

    private static bool ProtocolSequenceEqual(
        IReadOnlyList<string> left,
        IReadOnlyList<string> right) =>
        left.Count == right.Count
        && left.Zip(right).All(pair =>
            string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));

    private static OperationError Error(string code, object message, Exception exception) => new(
        "dcom.basic", code, B("Error.WithDetail", message, FromException(exception)), ErrorConfidence.Confirmed,
        B("Dcom.AdminHint"));

    private static OperationError ProtocolRequiredError() => new(
        "dcom.basic",
        "protocol-required",
        B("Dcom.ProtocolRequired"),
        ErrorConfidence.Confirmed,
        B("Dcom.SelectProtocol"));
}
