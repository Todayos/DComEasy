using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Dcom;

public enum DcomAuthenticationLevelChoice
{
    KeepCurrent,
    None,
    Connect,
    Call,
    Packet,
    PacketIntegrity,
    PacketPrivacy
}

public static class DcomAuthenticationLevels
{
    public static int? ToRegistryValue(this DcomAuthenticationLevelChoice choice) => choice switch
    {
        DcomAuthenticationLevelChoice.KeepCurrent => null,
        DcomAuthenticationLevelChoice.None => 1,
        DcomAuthenticationLevelChoice.Connect => 2,
        DcomAuthenticationLevelChoice.Call => 3,
        DcomAuthenticationLevelChoice.Packet => 4,
        DcomAuthenticationLevelChoice.PacketIntegrity => 5,
        DcomAuthenticationLevelChoice.PacketPrivacy => 6,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null)
    };

    public static string ChoiceText(this DcomAuthenticationLevelChoice choice) => Legacy(choice.ChoiceMessage());

    public static LocalizedText ChoiceMessage(this DcomAuthenticationLevelChoice choice) => choice switch
    {
        DcomAuthenticationLevelChoice.KeepCurrent => B("Authentication.KeepCurrent"),
        DcomAuthenticationLevelChoice.None => B("Authentication.None"),
        DcomAuthenticationLevelChoice.Connect => B("Authentication.Connect"),
        DcomAuthenticationLevelChoice.Call => B("Authentication.Call"),
        DcomAuthenticationLevelChoice.Packet => B("Authentication.Packet"),
        DcomAuthenticationLevelChoice.PacketIntegrity => B("Authentication.PacketIntegrity"),
        DcomAuthenticationLevelChoice.PacketPrivacy => B("Authentication.PacketPrivacy"),
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null)
    };

    public static string RegistryValueText(int? value) => Legacy(RegistryValueMessage(value));

    public static LocalizedText RegistryValueMessage(int? value) => value switch
    {
        null => B("Authentication.Default"),
        1 => B("Authentication.None"),
        2 => B("Authentication.Connect"),
        3 => B("Authentication.Call"),
        4 => B("Authentication.Packet"),
        5 => B("Authentication.PacketIntegrity"),
        6 => B("Authentication.PacketPrivacy"),
        _ => B("Authentication.Invalid", value)
    };
}

public sealed record DcomBasicConfigurationRequest(
    DcomAuthenticationLevelChoice AuthenticationLevel,
    IReadOnlyList<string>? Protocols = null);

public sealed record DcomBasicConfigurationSnapshot(
    int? ExplicitAuthenticationLevel,
    bool AuthenticationLevelValueValid,
    IReadOnlyList<string> Protocols)
{
    public bool AuthenticationLevelValueExists { get; init; } = ExplicitAuthenticationLevel is not null;
    public IReadOnlyList<string> AvailableProtocols { get; init; } = Protocols;
}

public sealed record DcomProtocolState(
    string Code,
    string DisplayName,
    bool IsConfigured)
{
    public LocalizedText? DisplayNameText { get; init; }
}

public static class DcomProtocols
{
    public const string ConnectionOrientedTcpIp = "ncacn_ip_tcp";

    public static string DisplayName(string code) => Legacy(DisplayMessage(code));

    public static LocalizedText DisplayMessage(string code) => code.ToLowerInvariant() switch
    {
        "ncacn_ip_tcp" => B("Protocol.Tcp"),
        "ncacn_http" => B("Protocol.Http"),
        "ncacn_np" => B("Protocol.Pipe"),
        "ncadg_ip_udp" => B("Protocol.Udp"),
        "ncacn_spx" => B("Protocol.Spx"),
        "ncadg_ipx" => B("Protocol.Ipx"),
        _ => AsText(code)
    };

    public static IReadOnlyList<string> Normalize(IEnumerable<string> protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        var result = new List<string>();
        foreach (var protocol in protocols)
        {
            if (string.IsNullOrWhiteSpace(protocol)) continue;
            var value = protocol.Trim();
            if (!value.StartsWith("nc", StringComparison.OrdinalIgnoreCase)) continue;
            if (result.Contains(value, StringComparer.OrdinalIgnoreCase)) continue;
            result.Add(value);
        }

        return result;
    }
}

public sealed record DcomBasicConfigurationChange(
    string Target,
    string CurrentValue,
    string RequestedValue)
{
    public LocalizedText? TargetText { get; init; }
    public LocalizedText? CurrentValueText { get; init; }
    public LocalizedText? RequestedValueText { get; init; }

    public DcomBasicConfigurationChange(object Target, object CurrentValue, object RequestedValue)
        : this(Legacy(Target), Legacy(CurrentValue), Legacy(RequestedValue))
    {
        TargetText = AsText(Target);
        CurrentValueText = AsText(CurrentValue);
        RequestedValueText = AsText(RequestedValue);
    }
}

public interface IDcomBasicConfigurationStore
{
    Task<OperationResult<DcomBasicConfigurationSnapshot>> ReadAsync(
        CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<DcomBasicConfigurationChange>>> PreviewAsync(
        DcomBasicConfigurationRequest request,
        CancellationToken cancellationToken);

    Task<OperationResult<DcomBasicConfigurationSnapshot>> ApplyAsync(
        DcomBasicConfigurationRequest request,
        CancellationToken cancellationToken);

    Task<OperationResult<bool>> RestoreAsync(
        DcomBasicConfigurationSnapshot snapshot,
        CancellationToken cancellationToken);
}
