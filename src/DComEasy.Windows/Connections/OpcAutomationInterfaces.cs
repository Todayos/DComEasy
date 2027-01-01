using System.Runtime.InteropServices;

namespace DComEasy.Windows.Connections;

// OPC DA Automation 2.02 dual interfaces, called through their native vtables.
// Do not late-bind a returned RCW via object.GetType().InvokeMember: some wrappers
// expose their specific dual interface but cannot be invoked through generic IDispatch.
// Slot order is verified against the shipped OPCDAAuto.dll type library in tests.
// Parameterless unused members reserve native slots and must never be invoked.
internal static class OpcAutomationInterfaces
{
    [ComImport, Guid("28E68F92-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationServer
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        void StartTime();
        void CurrentTime();
        void LastUpdateTime();
        void MajorVersion();
        void MinorVersion();
        void BuildNumber();
        void VendorInfo();
        int GetServerState();
        void ServerName();
        void ServerNode();
        void ClientName();
        void SetClientName();
        void LocaleId();
        void SetLocaleId();
        void Bandwidth();
        IAutomationGroups GetGroups();
        void PublicGroupNames();
        void GetOPCServers();
        void Connect([MarshalAs(UnmanagedType.BStr)] string progId, [MarshalAs(UnmanagedType.Struct)] object host);
        void Disconnect();
        IAutomationBrowser CreateBrowser();
    }

    [ComImport, Guid("28E68F94-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationBrowser
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        int GetOrganization();
        void Filter();
        void SetFilter([MarshalAs(UnmanagedType.BStr)] string value);
        void DataType();
        void SetDataType(short value);
        void AccessRights();
        void SetAccessRights(int value);
        void CurrentPosition();
        int GetCount();
        void NewEnum();
        [return: MarshalAs(UnmanagedType.BStr)] string Item([MarshalAs(UnmanagedType.Struct)] object index);
        void ShowBranches();
        void ShowLeafs([MarshalAs(UnmanagedType.Struct)] object flat);
        void MoveUp();
        void MoveToRoot();
        void MoveDown([MarshalAs(UnmanagedType.BStr)] string name);
        void MoveTo();
        [return: MarshalAs(UnmanagedType.BStr)] string GetItemID([MarshalAs(UnmanagedType.BStr)] string name);
    }

    [ComImport, Guid("28E68F95-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationGroups
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        void Parent();
        void DefaultGroupIsActive();
        void SetDefaultGroupIsActive();
        void DefaultGroupUpdateRate();
        void SetDefaultGroupUpdateRate();
        void DefaultGroupDeadband();
        void SetDefaultGroupDeadband();
        void DefaultGroupLocaleID();
        void SetDefaultGroupLocaleID();
        void DefaultGroupTimeBias();
        void SetDefaultGroupTimeBias();
        void Count();
        void NewEnum();
        void Item();
        IAutomationGroup Add([MarshalAs(UnmanagedType.Struct)] object name);
        void GetOPCGroup();
        void RemoveAll();
        void Remove([MarshalAs(UnmanagedType.Struct)] object handle);
    }

    [ComImport, Guid("28E68F96-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationGroup
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        void Parent();
        void Name();
        void SetName();
        void IsPublic();
        void IsActive();
        void SetIsActive([MarshalAs(UnmanagedType.VariantBool)] bool value);
        void IsSubscribed();
        void SetIsSubscribed([MarshalAs(UnmanagedType.VariantBool)] bool value);
        void ClientHandle();
        void SetClientHandle();
        int GetServerHandle();
        void LocaleID();
        void SetLocaleID();
        void TimeBias();
        void SetTimeBias();
        void DeadBand();
        void SetDeadBand();
        void UpdateRate();
        void SetUpdateRate();
        IAutomationItems GetItems();
    }

    [ComImport, Guid("28E68F98-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationItems
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        void Parent();
        void DefaultRequestedDataType();
        void SetDefaultRequestedDataType();
        void DefaultAccessPath();
        void SetDefaultAccessPath();
        void DefaultIsActive();
        void SetDefaultIsActive();
        void Count();
        void NewEnum();
        void Item();
        void GetOPCItem();
        IAutomationItem AddItem([MarshalAs(UnmanagedType.BStr)] string itemId, int clientHandle);
    }

    [ComImport, Guid("28E68F99-8D75-11D1-8DC3-3C302A000000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomationItem
    {
        void ReservedGetTypeInfoCount();
        void ReservedGetTypeInfo();
        void ReservedGetIDsOfNames();
        void ReservedInvoke();
        void Parent();
        void ClientHandle();
        void SetClientHandle();
        void ServerHandle();
        void AccessPath();
        void AccessRights();
        void ItemID();
        void IsActive();
        void SetIsActive();
        void RequestedDataType();
        void SetRequestedDataType();
        void Value();
        void Quality();
        void TimeStamp();
        void CanonicalDataType();
        void EUType();
        void EUInfo();
        void Read(short source, [MarshalAs(UnmanagedType.Struct)] out object value, [MarshalAs(UnmanagedType.Struct)] out object quality, [MarshalAs(UnmanagedType.Struct)] out object timestamp);
    }

}
