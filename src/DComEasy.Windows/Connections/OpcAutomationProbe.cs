using static DComEasy.Core.Common.BackendText;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Network;

namespace DComEasy.Windows.Connections;

internal sealed class OpcAutomationProbe(
    ConnectionNetworkPreflight? network = null,
    Func<ConnectionProbeRequest, CancellationToken, Task<ConnectionProbeResult>>? connect = null)
{
    internal async Task<ConnectionProbeResult> RunAsync(
        ConnectionProbeRequest request,
        CancellationToken cancellationToken,
        Func<IReadOnlyList<NetworkCheckResult>, Task>? reportNetwork = null)
    {
        var stopwatch = Stopwatch.StartNew();
        var preflight = await (network ?? new ConnectionNetworkPreflight())
            .RunAsync(request.Host, cancellationToken, request.Port).ConfigureAwait(false);
        if (reportNetwork is not null)
            await reportNetwork(preflight.Checks).ConfigureAwait(false);
        if (preflight.Failure is not null)
            return preflight.Failure with { NetworkChecks = preflight.Checks };

        cancellationToken.ThrowIfCancellationRequested();
        var result = connect is null
            ? await RunComOnStaAsync(request, stopwatch, preflight.ResolvedAddresses, cancellationToken).ConfigureAwait(false)
            : await connect(request, cancellationToken).ConfigureAwait(false);
        return result with { NetworkChecks = preflight.Checks, Elapsed = stopwatch.Elapsed };
    }

    private static async Task<ConnectionProbeResult> RunComOnStaAsync(
        ConnectionProbeRequest request,
        Stopwatch stopwatch,
        System.Net.IPAddress[] addresses,
        CancellationToken cancellationToken)
    {
        object? instance = null;
        RpcConnection? socket = null;
        Guid? resolvedClsid = request.Clsid;
        OpcNodeResult? nodeResult = null;
        ProbeStage stage = ProbeStage.ClassResolution;
        var result = await ProbeStaWorker.RunAsync(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (resolvedClsid is null)
                {
                    stage = ProbeStage.ServerDiscovery;
                    resolvedClsid = OpcServerResolver.Resolve(request.Host, request.ProgId);
                }
                {
                    var remoteType = Type.GetTypeFromCLSID(
                        resolvedClsid.Value,
                        request.Host,
                        throwOnError: true)!;
                    var checkList = request.InspectRpcPort && request.Clsid == OpcPortDiagnostics.ServerListClsid;
                    stage = checkList ? ProbeStage.ServerDiscovery : ProbeStage.DcomActivation;
                    instance = Activator.CreateInstance(remoteType)
                        ?? throw TextException<COMException>(B("Probe.CreateRemote"));
                    if (checkList)
                    {
                        resolvedClsid = request.ProgId.Length == 0 ? null :
                            OpcServerResolver.ResolveFromServerList(instance, request.ProgId);
                        return ProbeErrorClassifier.Succeeded(stopwatch.Elapsed);
                    }
                    stage = ProbeStage.ServerStatus;
                    var server = (IOpcServer)instance;
                    var hr = server.GetStatus(out var statusPointer);
                    if (hr < 0)
                    {
                        Marshal.ThrowExceptionForHR(hr);
                    }

                    try
                    {
                        var status = Marshal.PtrToStructure<OpcServerStatus>(statusPointer);
                        if (status.VendorInfo != IntPtr.Zero)
                        {
                            Marshal.FreeCoTaskMem(status.VendorInfo);
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(statusPointer);
                    }
                    if (request.NodeOperation != OpcNodeOperation.None)
                        nodeResult = OpcNodeReader.Run(() => new CustomNodeAccess(instance), request, cancellationToken);
                }

                return ProbeErrorClassifier.Succeeded(stopwatch.Elapsed) with
                {
                    NodeResult = nodeResult,
                    VerifiedInterfaces = ["IOPCServer::GetStatus"]
                };
            }
            catch (Exception exception)
            {
                var cause = exception is TargetInvocationException { InnerException: not null }
                    ? exception.InnerException
                    : exception;
                return cause is OperationCanceledException
                    ? ProbeErrorClassifier.ObservedFailure(
                        stage,
                        "cancelled",
                        B("Probe.Cancelled"),
                        stopwatch.Elapsed,
                        null)
                    : ProbeErrorClassifier.Classify(
                        stage,
                        cause!.HResult,
                        stopwatch.Elapsed) with { FailureDetail = cause.Message };
            }
            finally
            {
                if (request.InspectRpcPort)
                    socket = ProbeTcpConnection.Find(System.Environment.ProcessId, addresses);
            }
        }, () =>
        {
            if (instance is not null && Marshal.IsComObject(instance))
            {
                _ = Marshal.FinalReleaseComObject(instance);
            }
        }, exception => ProbeErrorClassifier.Classify(ProbeStage.Cleanup, exception.HResult, stopwatch.Elapsed)
            with { FailureDetail = exception.Message }).ConfigureAwait(false);
        return result with { ResolvedClsid = resolvedClsid, RpcConnection = socket };
    }

    [ComImport]
    [Guid("39C13A4D-011E-11D0-9675-0020AFD8ADB3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOpcServer
    {
        [PreserveSig]
        int AddGroup(
            [MarshalAs(UnmanagedType.LPWStr)] string name,
            [MarshalAs(UnmanagedType.Bool)] bool active,
            int requestedUpdateRate,
            int clientGroup,
            IntPtr timeBias,
            IntPtr percentDeadband,
            int localeId,
            out int serverGroup,
            out int revisedUpdateRate,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.IUnknown)] out object group);

        [PreserveSig]
        int GetErrorString(int error, int localeId, out IntPtr errorString);

        [PreserveSig]
        int GetGroupByName(
            [MarshalAs(UnmanagedType.LPWStr)] string name,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.IUnknown)] out object group);

        [PreserveSig]
        int GetStatus(out IntPtr serverStatus);

        [PreserveSig]
        int RemoveGroup(int serverGroup, [MarshalAs(UnmanagedType.Bool)] bool force);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OpcServerStatus
    {
        internal FILETIME StartTime;
        internal FILETIME CurrentTime;
        internal FILETIME LastUpdateTime;
        internal int ServerState;
        internal int GroupCount;
        internal int Bandwidth;
        internal ushort MajorVersion;
        internal ushort MinorVersion;
        internal ushort BuildNumber;
        internal ushort Reserved;
        internal IntPtr VendorInfo;
    }
}
