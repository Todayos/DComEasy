using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Network;

public static class OpcPortDiagnostics
{
    public static readonly Guid ServerListClsid = new("13486D51-4821-11D2-A494-3CB306C10000");

    public static InspectionItem[] Unchecked(string host, string reason) =>
        [Skipped(host, true, reason), Skipped(host, false, reason)];

    private static InspectionItem Skipped(string host, bool discovery, string reason) =>
        new(B("Network.Target", host), B(discovery ? "Network.EnumPort" : "Network.ServerPort"),
            B("Network.NotChecked"), InspectionStatus.Unverified, B("Network." + reason));

    public static async Task<InspectionItem[]> CheckAsync(string host, string server,
        Func<ConnectionProbeRequest, Task<OperationResult<ConnectionProbeResult>>> probe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var explicitClass = Guid.TryParse(server, out var clsid);
        var progId = explicitClass ? "" : server.Trim();
        var discovery = await probe(new(host, progId, ServerListClsid) { InspectRpcPort = true }).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var first = Describe(host, true, discovery);
        Guid? resolved = explicitClass ? clsid : discovery.Value is { Success: true } result ? result.ResolvedClsid : null;
        if (resolved is null || resolved == Guid.Empty || resolved == ServerListClsid)
            return [first, Skipped(host, false, server.Length == 0 ? "SelectOpc" : "NeedResolution")];

        var check = await probe(new(host, progId, resolved) { InspectRpcPort = true }).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return [first, Describe(host, false, check)];
    }

    private static InspectionItem Describe(string host, bool discovery, OperationResult<ConnectionProbeResult> check)
    {
        var name = B(discovery ? "Network.EnumPort" : "Network.ServerPort");
        var result = check.Value;
        var socket = result?.RpcConnection;
        var code = result?.Code ?? check.Error?.Code;
        var value = socket is null ? B("Network.PortUnknown") :
            B(socket.Connected ? "Network.PortConnected" : "Network.PortPending", socket.Port);
        var status = InspectionStatus.Failed;
        LocalizedText detail;
        if (result is { Success: true })
        {
            status = socket is { Connected: true } ? InspectionStatus.Passed : InspectionStatus.Unverified;
            detail = B(discovery ? "Network.EnumAnswered" : "Network.ServerAnswered");
        }
        else
        {
            var reason = code switch
            {
                "timeout" => B(socket is { Connected: false } ? "Network.PortTimeout" : "Network.CallTimeout"),
                "0x80070005" or "5" => B("Network.DeniedCode", code),
                "0x8007274D" or "10061" => B("Network.RefusedCode", code),
                _ => B("Network.CallError", code ?? "—")
            };
            value = JoinText(" · ", [value, reason]);
            detail = code is "0x80070005" or "5" ? B("Network.OpcDenied")
                : socket is { Connected: false } ? B("Network.CheckProgram")
                : code is "0x80040154" or "0x800401F3" ? B("Network.SelectOpc")
                : B("Network.CheckService");
        }
        return new(B("Network.Target", host), name, value, status, detail);
    }
}
