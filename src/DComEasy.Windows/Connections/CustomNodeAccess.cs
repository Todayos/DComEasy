using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

// Interface order and native layouts follow the OPC Foundation DA custom interface IDL:
// https://github.com/OPCF-Members/UA-.NET-Legacy/blob/master/SampleApplications/Include/opcda.idl
internal sealed class CustomNodeAccess(object server) : IOpcNodeAccess
{
    private IAddressSpace Browser => (IAddressSpace)server;
    public bool IsFlat { get { Check(Browser.QueryOrganization(out var organization)); return organization == 2; } }
    public void Down(string name) => Check(Browser.ChangeBrowsePosition(2, name));
    public void Up() => Check(Browser.ChangeBrowsePosition(1, ""));
    public string ItemId(string name)
    {
        Check(Browser.GetItemID(name, out var id));
        return id;
    }

    public IEnumerable<string> Names(bool branches)
    {
        Check(Browser.BrowseOPCItemIDs(branches ? 1 : IsFlat ? 3 : 2, "", 0, 0, out var enumerator));
        if (enumerator is null) yield break;
        var fetched = Marshal.AllocCoTaskMem(sizeof(int));
        try
        {
            var names = new string[1];
            while (true)
            {
                Marshal.WriteInt32(fetched, 0);
                var hr = enumerator.Next(1, names, fetched);
                Check(hr);
                if (Marshal.ReadInt32(fetched) == 0) yield break;
                yield return names[0];
                if (hr == 1) yield break;
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(fetched);
            AutomationNodeAccess.Release(enumerator);
        }
    }

    public OpcNodeValue Read(string itemId)
    {
        var opcServer = (OpcAutomationProbe.IOpcServer)server;
        object? group = null;
        var groupHandle = 0;
        var added = false;
        IntPtr results = IntPtr.Zero, errors = IntPtr.Zero, states = IntPtr.Zero, readErrors = IntPtr.Zero;
        try
        {
            var iid = typeof(IItemManagement).GUID;
            Check(opcServer.AddGroup("DComEasy.Read." + Guid.NewGuid().ToString("N"), false, 1000, 1,
                IntPtr.Zero, IntPtr.Zero, 0, out groupHandle, out _, ref iid, out group));
            added = true;
            var definition = new ItemDefinition { AccessPath = "", ItemId = itemId, Active = false, Client = 1 };
            Check(((IItemManagement)group).AddItems(1, [definition], out results, out errors));
            Require(results); Require(errors);
            Check(Marshal.ReadInt32(errors));
            var result = Marshal.PtrToStructure<ItemResult>(results);
            Check(((ISyncRead)group).Read(2, 1, [result.Server], out states, out readErrors));
            Require(states); Require(readErrors);
            Check(Marshal.ReadInt32(readErrors));
            // OPCITEMSTATE: DWORD handle, FILETIME, WORD quality, WORD reserved, VARIANT.
            var fileTime = unchecked((long)((ulong)(uint)Marshal.ReadInt32(states, 8) << 32)
                | (uint)Marshal.ReadInt32(states, 4));
            return new(itemId, OpcNodeReader.FormatValue(Marshal.GetObjectForNativeVariant(states + 16)),
                (ushort)Marshal.ReadInt16(states, 12),
                fileTime > 0 ? new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime)) : null);
        }
        finally
        {
            if (states != IntPtr.Zero) { _ = VariantClear(states + 16); Marshal.FreeCoTaskMem(states); }
            Marshal.FreeCoTaskMem(readErrors);
            if (results != IntPtr.Zero)
            {
                var result = Marshal.PtrToStructure<ItemResult>(results);
                Marshal.FreeCoTaskMem(result.Blob);
                Marshal.FreeCoTaskMem(results);
            }
            Marshal.FreeCoTaskMem(errors);
            AutomationNodeAccess.Release(group);
            if (added) Check(opcServer.RemoveGroup(groupHandle, true));
        }
    }

    public void Dispose() { } // The probe owns the server RCW, including its QI aliases.
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    private static void Require(IntPtr pointer) { if (pointer == IntPtr.Zero) throw new COMException("OPC returned an empty result buffer."); }

    [DllImport("oleaut32.dll")]
    private static extern int VariantClear(IntPtr variant);

    [ComImport, Guid("39C13A4F-011E-11D0-9675-0020AFD8ADB3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAddressSpace
    {
        [PreserveSig] int QueryOrganization(out int organization);
        [PreserveSig] int ChangeBrowsePosition(int direction, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int BrowseOPCItemIDs(int filter, [MarshalAs(UnmanagedType.LPWStr)] string criteria,
            short dataType, int accessRights, out IEnumString? enumerator);
        [PreserveSig] int GetItemID([MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] out string itemId);
    }

    [ComImport, Guid("39C13A54-011E-11D0-9675-0020AFD8ADB3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IItemManagement
    {
        [PreserveSig] int AddItems(int count, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] ItemDefinition[] items,
            out IntPtr results, out IntPtr errors);
    }

    [ComImport, Guid("39C13A52-011E-11D0-9675-0020AFD8ADB3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISyncRead
    {
        [PreserveSig] int Read(int source, int count, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] int[] handles,
            out IntPtr states, out IntPtr errors);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ItemDefinition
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
    private struct ItemResult
    {
        public int Server;
        public short CanonicalType;
        public short Reserved;
        public int AccessRights;
        public int BlobSize;
        public IntPtr Blob;
    }
}
