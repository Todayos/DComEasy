using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using static DComEasy.Windows.Connections.OpcAutomationInterfaces;

namespace DComEasy.Windows.Tests.Connections;

public sealed class AutomationTypeLibraryTests
{
    [WindowsFact]
    public void Native_call_slots_match_the_shipped_automation_type_library()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "dlls", "OPCDAAuto.dll"))) directory = directory.Parent;
        Assert.NotNull(directory);
        Marshal.ThrowExceptionForHR(LoadTypeLibEx(Path.Combine(directory.FullName, "dlls", "OPCDAAuto.dll"), 2, out var library));
        try
        {
            // OLE expands vtable offsets to the inspecting process's pointer size.
            var pointerSize = IntPtr.Size;
            foreach (var (type, managedName, nativeName) in new[]
            {
                (typeof(IAutomationServer), "Connect", "Connect"),
                (typeof(IAutomationServer), "GetServerState", "ServerState"),
                (typeof(IAutomationServer), "GetGroups", "OPCGroups"),
                (typeof(IAutomationServer), "CreateBrowser", "CreateBrowser"),
                (typeof(IAutomationBrowser), "GetOrganization", "Organization"),
                (typeof(IAutomationBrowser), "Item", "Item"),
                (typeof(IAutomationBrowser), "ShowBranches", "ShowBranches"),
                (typeof(IAutomationBrowser), "ShowLeafs", "ShowLeafs"),
                (typeof(IAutomationBrowser), "MoveDown", "MoveDown"),
                (typeof(IAutomationBrowser), "GetItemID", "GetItemID"),
                (typeof(IAutomationGroups), "Add", "Add"),
                (typeof(IAutomationGroups), "Remove", "Remove"),
                (typeof(IAutomationGroup), "GetServerHandle", "ServerHandle"),
                (typeof(IAutomationGroup), "GetItems", "OPCItems"),
                (typeof(IAutomationItems), "AddItem", "AddItem"),
                (typeof(IAutomationItem), "Read", "Read")
            })
            {
                var iid = type.GUID;
                library.GetTypeInfoOfGuid(ref iid, out var dispatch);
                dispatch.GetRefTypeOfImplType(-1, out var reference);
                dispatch.GetRefTypeInfo(reference, out var native);
                try
                {
                    native.GetTypeAttr(out var pointer);
                    short count;
                    try { count = Marshal.PtrToStructure<TYPEATTR>(pointer).cFuncs; }
                    finally { native.ReleaseTypeAttr(pointer); }
                    var matched = false;
                    for (var index = 0; index < count; index++)
                    {
                        native.GetFuncDesc(index, out pointer);
                        try
                        {
                            var function = Marshal.PtrToStructure<FUNCDESC>(pointer);
                            native.GetDocumentation(function.memid, out var name, out _, out _, out _);
                            if (name != nativeName) continue;
                            var methods = type.GetMethods().OrderBy(method => method.MetadataToken).ToArray();
                            var managedSlot = Array.FindIndex(methods, method => method.Name == managedName) + 3;
                            Assert.True(function.oVft / pointerSize == managedSlot,
                                $"{type.Name}.{managedName}: managed slot {managedSlot}, DLL slot {function.oVft / pointerSize}");
                            matched = true;
                            break;
                        }
                        finally { native.ReleaseFuncDesc(pointer); }
                    }
                    Assert.True(matched, nativeName + " must exist in the shipped type library");
                }
                finally { Marshal.ReleaseComObject(native); Marshal.ReleaseComObject(dispatch); }
            }
        }
        finally { Marshal.ReleaseComObject(library); }
    }

    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode)]
    private static extern int LoadTypeLibEx(string path, int registration, out ITypeLib library);
}
