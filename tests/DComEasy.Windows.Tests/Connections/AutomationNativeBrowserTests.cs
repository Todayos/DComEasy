using System.Reflection;
using System.Runtime.InteropServices;
using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;
using static DComEasy.Windows.Connections.OpcAutomationInterfaces;

namespace DComEasy.Windows.Tests.Connections;

public sealed partial class AutomationNodeAccessTests
{
    [WindowsFact]
    public void Native_browser_without_generic_IDispatch_is_browsed_through_its_specific_interface()
    {
        using var native = new NativeBrowser();
        var instance = Marshal.GetObjectForIUnknown(native.Instance);
        try
        {
            var legacyError = Record.Exception(() => instance.GetType().InvokeMember("Organization",
                BindingFlags.GetProperty, null, instance, null));
            Assert.NotNull(legacyError);
            Assert.Contains("IDispatch", legacyError.ToString());
            var server = new AutomationServer { BrowserOverride = (IAutomationBrowser)instance };
            var result = OpcNodeReader.Run(() => new AutomationNodeAccess(server),
                new("server", "Test.Server", nodeOperation: OpcNodeOperation.Browse), default);
            Assert.Null(result.Error);
            Assert.Equal("opaque:first", Assert.Single(result.Nodes).ItemId);
            Assert.Equal(1, native.ItemIndex);
            GC.KeepAlive(instance);
        }
        finally
        {
            try { Marshal.FinalReleaseComObject(instance); }
            catch (InvalidComObjectException) { /* The reader already released its browser. */ }
        }
    }

    private sealed class NativeBrowser : IDisposable
    {
        private readonly List<Delegate> _callbacks = [];
        private readonly IntPtr _vtable = Marshal.AllocCoTaskMem(25 * IntPtr.Size);
        internal IntPtr Instance { get; } = Marshal.AllocCoTaskMem(IntPtr.Size);
        internal int ItemIndex { get; private set; }
        private int _references = 1;

        internal NativeBrowser()
        {
            for (var slot = 0; slot < 25; slot++) Marshal.WriteIntPtr(_vtable, slot * IntPtr.Size, IntPtr.Zero);
            Marshal.WriteIntPtr(Instance, _vtable);
            Add(0, new Query((IntPtr self, ref Guid iid, out IntPtr value) =>
            {
                var supported = iid == typeof(IAutomationBrowser).GUID || iid == new Guid("00000000-0000-0000-C000-000000000046");
                value = supported ? self : IntPtr.Zero;
                if (supported) _references++;
                return supported ? 0 : unchecked((int)0x80004002);
            }));
            Add(1, new Reference(_ => ++_references));
            Add(2, new Reference(_ => --_references));
            Add(7, new GetNumber((IntPtr self, out int value) => { value = 2; return 0; }));
            Add(9, new SetText((_, _) => 0));
            Add(11, new SetShort((_, _) => 0));
            Add(13, new SetNumber((_, _) => 0));
            Add(15, new GetNumber((IntPtr self, out int value) => { value = 1; return 0; }));
            Add(17, new GetItem((IntPtr self, NativeVariant index, out IntPtr value) =>
            { ItemIndex = (int)index.Data1; value = Marshal.StringToBSTR("first"); return 0; }));
            Add(19, new ShowLeafs((_, _) => 0));
            Add(24, new GetItemId((IntPtr self, IntPtr name, out IntPtr value) =>
            { value = Marshal.StringToBSTR("opaque:" + Marshal.PtrToStringBSTR(name)); return 0; }));
        }

        private void Add(int slot, Delegate callback)
        {
            _callbacks.Add(callback);
            Marshal.WriteIntPtr(_vtable, slot * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(callback));
        }

        public void Dispose()
        {
            Marshal.FreeCoTaskMem(Instance);
            Marshal.FreeCoTaskMem(_vtable);
            GC.KeepAlive(_callbacks);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeVariant
        {
            public ushort Type, Reserved1, Reserved2, Reserved3;
            public IntPtr Data1, Data2;
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Query(IntPtr self, ref Guid iid, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Reference(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetNumber(IntPtr self, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetText(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetShort(IntPtr self, short value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetNumber(IntPtr self, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetItem(IntPtr self, NativeVariant index, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ShowLeafs(IntPtr self, NativeVariant flat);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetItemId(IntPtr self, IntPtr name, out IntPtr value);
    }
}
