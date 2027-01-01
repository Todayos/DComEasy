using static DComEasy.Core.Common.BackendText;
using DComEasy.Core.Localization;
using DComEasy.Core.Common;

namespace DComEasy.Core.Connections;

public static class ProbeErrorClassifier
{
    public static ConnectionProbeResult Classify(
        ProbeStage stage,
        int errorCode,
        TimeSpan elapsed)
    {
        var code = $"0x{unchecked((uint)errorCode):X8}";
        var (message, suggestion) = (stage, errorCode) switch
        {
            (ProbeStage.ServerDiscovery, unchecked((int)0x80070005)) => (
                B("Probe.DiscoveryAccessDenied"),
                B("Probe.DiscoveryAccessCheck")),
            (ProbeStage.ServerDiscovery, unchecked((int)0x800706BA)) => (
                B("Probe.DiscoveryUnavailable"),
                B("Probe.DiscoveryUnavailableCheck")),
            (ProbeStage.ServerDiscovery, unchecked((int)0x80040154)) => (
                B("Probe.DiscoveryMissing"),
                B("Probe.DiscoveryMissingCheck")),
            (ProbeStage.ServerDiscovery, _) => (
                B("Probe.ServerDiscoveryFailed"),
                B("Probe.ServerDiscoveryCheck")),
            (ProbeStage.LocalAutomation, unchecked((int)0x80040154)) => (
                B("Probe.LocalMissing"),
                B("Probe.LocalInstall")),
            (ProbeStage.LocalAutomation, _) => (
                B("Probe.LocalActivation"),
                B("Probe.LocalCheck")),
            (_, unchecked((int)0x80070005)) => (
                B("Probe.AccessDenied"),
                B("Probe.AccessCheck")),
            (_, unchecked((int)0x800706BA)) => (
                B("Probe.RpcUnavailable"),
                B("Probe.RpcCheck")),
            (_, unchecked((int)0x80040154)) => (
                B("Probe.RemoteClassMissing"),
                B("Probe.RemoteClassCheck")),
            (_, unchecked((int)0x80004002)) => (
                B("Probe.InterfaceMissing"),
                B("Probe.InterfaceCheck")),
            (_, unchecked((int)0x80080005)) => (
                B("Probe.ServerStartFailed"),
                B("Probe.ServerStartCheck")),
            _ => (
                B("Probe.Unknown"),
                B("Probe.UnknownCheck"))
        };

        return new ConnectionProbeResult(
            Success: false,
            stage,
            elapsed,
            code,
            message,
            ErrorConfidence.Probable,
            suggestion);
    }

    public static ConnectionProbeResult ObservedFailure(
        ProbeStage stage,
        string code,
        string message,
        TimeSpan elapsed,
        string? suggestion) => new(
            Success: false,
            stage,
            elapsed,
            code,
            message,
            ErrorConfidence.Confirmed,
            suggestion);

    public static ConnectionProbeResult ObservedFailure(
        ProbeStage stage, string code, LocalizedText message, TimeSpan elapsed, object? suggestion) =>
        new(false, stage, elapsed, code, message, ErrorConfidence.Confirmed, suggestion);

    public static ConnectionProbeResult Succeeded(TimeSpan elapsed) => new(
        Success: true,
        ProbeStage.Cleanup,
        elapsed,
        null,
        B("Probe.Success"),
        ErrorConfidence.Confirmed,
        null);
}
