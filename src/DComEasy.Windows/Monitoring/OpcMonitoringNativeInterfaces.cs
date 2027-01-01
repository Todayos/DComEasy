using System.Runtime.InteropServices;
using DComEasy.Core.Monitoring;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Monitoring;

internal sealed class OpcMonitoringComGroup : IOpcMonitoringNativeGroup
{
    private readonly OpcAutomationProbe.IOpcServer _server;
    private readonly object _group;
    private readonly int _groupHandle;
    private bool _disposed;

    private OpcMonitoringComGroup(OpcAutomationProbe.IOpcServer server, object group, int groupHandle)
    {
        _server = server;
        _group = group;
        _groupHandle = groupHandle;
    }

    internal static OpcMonitoringComGroup Create(object serverObject, MonitoringTaskDefinition definition)
    {
        var server = (OpcAutomationProbe.IOpcServer)serverObject;
        object? group = null;
        var groupHandle = 0;
        var added = false;
        try
        {
            var iid = typeof(IOpcItemManagement).GUID;
            Check(server.AddGroup("DComEasy.Monitor." + definition.TaskId.ToString("N"), false,
                checked(definition.SamplingIntervalSeconds * 1000), 1, IntPtr.Zero, IntPtr.Zero, 0,
                out groupHandle, out _, ref iid, out group));
            added = true;
            return new OpcMonitoringComGroup(server, group, groupHandle);
        }
        catch
        {
            AutomationNodeAccess.Release(group);
            if (added) _ = server.RemoveGroup(groupHandle, true);
            throw;
        }
    }

    public IReadOnlyList<OpcMonitoringItemRegistration> AddItems(IReadOnlyList<string> itemIds)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(OpcMonitoringComGroup));
        var definitions = itemIds.Select((itemId, index) => new OpcItemDefinition
        {
            AccessPath = string.Empty,
            ItemId = itemId,
            Active = false,
            Client = index + 1
        }).ToArray();
        IntPtr results = IntPtr.Zero, errors = IntPtr.Zero;
        try
        {
            Check(((IOpcItemManagement)_group).AddItems(definitions.Length, definitions, out results, out errors));
            Require(results); Require(errors);
            var size = Marshal.SizeOf<OpcItemResult>();
            var registrations = new OpcMonitoringItemRegistration[definitions.Length];
            for (var index = 0; index < definitions.Length; index++)
            {
                var error = Marshal.ReadInt32(errors, index * sizeof(int));
                var result = Marshal.PtrToStructure<OpcItemResult>(results + index * size);
                registrations[index] = error < 0
                    ? new OpcMonitoringItemRegistration(null, Error(error))
                    : new OpcMonitoringItemRegistration(result.Server, null);
            }
            return registrations;
        }
        finally
        {
            if (results != IntPtr.Zero)
            {
                var size = Marshal.SizeOf<OpcItemResult>();
                for (var index = 0; index < definitions.Length; index++)
                {
                    var result = Marshal.PtrToStructure<OpcItemResult>(results + index * size);
                    if (result.Blob != IntPtr.Zero) Marshal.FreeCoTaskMem(result.Blob);
                }
                Marshal.FreeCoTaskMem(results);
            }
            if (errors != IntPtr.Zero) Marshal.FreeCoTaskMem(errors);
        }
    }

    public IReadOnlyList<OpcMonitoringNativeValue> Read(IReadOnlyList<int> serverHandles)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(OpcMonitoringComGroup));
        IntPtr states = IntPtr.Zero, errors = IntPtr.Zero;
        var stateSize = 16 + (IntPtr.Size == 8 ? 24 : 16);
        try
        {
            Check(((IOpcSyncRead)_group).Read(2, serverHandles.Count, serverHandles.ToArray(), out states, out errors));
            Require(states); Require(errors);
            var values = new OpcMonitoringNativeValue[serverHandles.Count];
            for (var index = 0; index < values.Length; index++)
            {
                var state = states + index * stateSize;
                var error = Marshal.ReadInt32(errors, index * sizeof(int));
                var quality = (ushort)Marshal.ReadInt16(state, 12);
                var fileTime = unchecked((long)((ulong)(uint)Marshal.ReadInt32(state, 8) << 32)
                    | (uint)Marshal.ReadInt32(state, 4));
                DateTimeOffset? timestamp = fileTime > 0
                    ? new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime))
                    : null;
                values[index] = error < 0
                    ? new OpcMonitoringNativeValue(null, quality, timestamp, Error(error))
                    : new OpcMonitoringNativeValue(Marshal.GetObjectForNativeVariant(state + 16), quality, timestamp, null);
            }
            return values;
        }
        finally
        {
            if (states != IntPtr.Zero)
            {
                for (var index = 0; index < serverHandles.Count; index++)
                    _ = VariantClear(states + index * stateSize + 16);
                Marshal.FreeCoTaskMem(states);
            }
            if (errors != IntPtr.Zero) Marshal.FreeCoTaskMem(errors);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AutomationNodeAccess.Release(_group);
        Check(_server.RemoveGroup(_groupHandle, true));
    }

    private static string Error(int hresult) => $"0x{hresult:X8}: {Marshal.GetExceptionForHR(hresult)?.Message ?? "OPC item error"}";
    private static void Check(int hresult) { if (hresult < 0) Marshal.ThrowExceptionForHR(hresult); }
    private static void Require(IntPtr pointer) { if (pointer == IntPtr.Zero) throw new COMException("OPC returned an empty result buffer."); }

    [DllImport("oleaut32.dll")]
    private static extern int VariantClear(IntPtr variant);

    [ComImport, Guid("39C13A54-011E-11D0-9675-0020AFD8ADB3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOpcItemManagement
    {
        [PreserveSig]
        int AddItems(int count,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] OpcItemDefinition[] definitions,
            out IntPtr results,
            out IntPtr errors);
    }

    [ComImport, Guid("39C13A52-011E-11D0-9675-0020AFD8ADB3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOpcSyncRead
    {
        [PreserveSig]
        int Read(int source, int count,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] int[] serverHandles,
            out IntPtr states,
            out IntPtr errors);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpcItemDefinition
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string AccessPath;
        [MarshalAs(UnmanagedType.LPWStr)] public string ItemId;
        [MarshalAs(UnmanagedType.Bool)] public bool Active;
        public int Client;
        public int BlobSize;
        public IntPtr Blob;
        public short RequestedType;
        public short Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OpcItemResult
    {
        public int Server;
        public short CanonicalType;
        public short Reserved;
        public int AccessRights;
        public int BlobSize;
        public IntPtr Blob;
    }
}
