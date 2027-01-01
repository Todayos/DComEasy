using System.Runtime.InteropServices;
using DComEasy.Core.Connections;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Connections;

internal static class OpcServerResolver
{
    private static readonly Guid ServerListClsid = DComEasy.Core.Network.OpcPortDiagnostics.ServerListClsid;
    private static readonly (OpcServerRegistrationCategory Category, Guid Id)[] DiscoveryCategories =
    [
        (OpcServerRegistrationCategory.Da10, new Guid("63D5F430-CFE4-11D1-B2C8-0060083BA1FB")),
        (OpcServerRegistrationCategory.Da20, new Guid("63D5F432-CFE4-11D1-B2C8-0060083BA1FB")),
        (OpcServerRegistrationCategory.Da30, new Guid("CC603642-66D7-48F1-B69A-B625E73652D7"))
    ];
    private const int MaximumServers = 512;

    internal static Guid Resolve(string host, string progId)
    {
        var instance = Activator.CreateInstance(Type.GetTypeFromCLSID(ServerListClsid, host, throwOnError: true)!);
        try
        {
            return ResolveFromServerList(instance!, progId);
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
    }

    internal static Guid ResolveFromServerList(object instance, string progId)
    {
        Guid clsid;
        if (instance is IServerList2 modern) modern.CLSIDFromProgID(progId, out clsid);
        else ((IServerList)instance).CLSIDFromProgID(progId, out clsid);
        if (clsid == Guid.Empty) throw TextException<COMException>(B("Probe.EmptyServerClass"), unchecked((int)0x80040154));
        return clsid;
    }

    internal static (IReadOnlyList<OpcServerDescriptor> Servers,
        IReadOnlyList<OpcServerDiscoveryIssue> Issues, bool Truncated) Discover(
        string host, CancellationToken cancellationToken)
    {
        var instance = Activator.CreateInstance(Type.GetTypeFromCLSID(ServerListClsid, host, throwOnError: true)!);
        try
        {
            return DiscoverFromServerList(instance!, cancellationToken);
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
    }

    internal static (IReadOnlyList<OpcServerDescriptor> Servers,
        IReadOnlyList<OpcServerDiscoveryIssue> Issues, bool Truncated) DiscoverFromServerList(
        object instance, CancellationToken cancellationToken)
    {
        var registrations = new List<(Guid Clsid, string Name, string ProgId,
            string? VersionIndependentProgId, OpcServerRegistrationCategory Category)>();
        var issues = new List<OpcServerDiscoveryIssue>();
        var truncated = false;
        COMException? firstCategoryFailure = null;

        foreach (var (category, categoryId) in DiscoveryCategories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var categoryClasses = EnumerateCategory(instance, categoryId, cancellationToken);
                if (categoryClasses.Count >= MaximumServers) truncated = true;
                foreach (var clsid in categoryClasses)
                {
                    var details = GetClassDetails(instance, clsid);
                    registrations.Add((clsid, details.Name, details.ProgId,
                        details.VersionIndependentProgId, category));
                }
            }
            catch (COMException exception)
            {
                firstCategoryFailure ??= exception;
                issues.Add(new(category, $"0x{exception.HResult:X8}", exception.Message));
            }
        }

        if (registrations.Count == 0 && issues.Count == DiscoveryCategories.Length)
            throw firstCategoryFailure!;

        var allServers = registrations
            .GroupBy(item => item.Clsid)
            .Select(group =>
            {
                var best = group.First();
                var progId = group.Select(item => item.ProgId).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                    ?? best.Clsid.ToString("B");
                var name = group.Select(item => item.Name).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                    ?? progId;
                var independent = group.Select(item => item.VersionIndependentProgId)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                return new OpcServerDescriptor(name, progId, independent, best.Clsid,
                    group.Select(item => item.Category).ToArray());
            })
            .OrderBy(server => server.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(server => server.ProgId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (allServers.Length > MaximumServers) truncated = true;
        var servers = allServers.Take(MaximumServers).ToArray();
        return (servers, issues, truncated);
    }

    private static IReadOnlyList<Guid> EnumerateCategory(
        object instance, Guid categoryId, CancellationToken cancellationToken)
    {
        var categoryPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf<Guid>());
        IntPtr enumerator = IntPtr.Zero;
        try
        {
            Marshal.StructureToPtr(categoryId, categoryPointer, false);
            if (instance is IServerList2 modern)
                modern.EnumClassesOfCategories(1, categoryPointer, 0, IntPtr.Zero, out enumerator);
            else
                ((IServerList)instance).EnumClassesOfCategories(1, categoryPointer, 0, IntPtr.Zero, out enumerator);
            if (enumerator == IntPtr.Zero) return [];

            var vtable = Marshal.ReadIntPtr(enumerator);
            var nextPointer = Marshal.ReadIntPtr(vtable, IntPtr.Size * 3);
            var next = Marshal.GetDelegateForFunctionPointer<EnumGuidNext>(nextPointer);
            var itemPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf<Guid>());
            try
            {
                var result = new List<Guid>();
                while (result.Count < MaximumServers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var hr = next(enumerator, 1, itemPointer, out var fetched);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                    if (fetched == 0) break;
                    result.Add(Marshal.PtrToStructure<Guid>(itemPointer));
                    if (hr != 0) break;
                }
                return result;
            }
            finally
            {
                Marshal.FreeCoTaskMem(itemPointer);
            }
        }
        finally
        {
            if (enumerator != IntPtr.Zero) Marshal.Release(enumerator);
            Marshal.FreeCoTaskMem(categoryPointer);
        }
    }

    private static (string Name, string ProgId, string? VersionIndependentProgId) GetClassDetails(
        object instance, Guid clsid)
    {
        IntPtr progId = IntPtr.Zero, name = IntPtr.Zero, independent = IntPtr.Zero;
        try
        {
            if (instance is IServerList2 modern)
                modern.GetClassDetails(ref clsid, out progId, out name, out independent);
            else
                ((IServerList)instance).GetClassDetails(ref clsid, out progId, out name);
            return (Marshal.PtrToStringUni(name) ?? string.Empty,
                Marshal.PtrToStringUni(progId) ?? string.Empty,
                independent == IntPtr.Zero ? null : Marshal.PtrToStringUni(independent));
        }
        finally
        {
            if (progId != IntPtr.Zero) Marshal.FreeCoTaskMem(progId);
            if (name != IntPtr.Zero) Marshal.FreeCoTaskMem(name);
            if (independent != IntPtr.Zero) Marshal.FreeCoTaskMem(independent);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumGuidNext(IntPtr self, uint count, IntPtr values, out uint fetched);

    [ComImport, Guid("9DD0B56C-AD9E-43EE-8305-487F3188BF7A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IServerList2
    {
        void EnumClassesOfCategories(uint implemented, IntPtr implementedIds, uint required, IntPtr requiredIds, out IntPtr enumerator);
        void GetClassDetails(ref Guid clsid, out IntPtr progId, out IntPtr userType, out IntPtr versionIndependentProgId);
        void CLSIDFromProgID([MarshalAs(UnmanagedType.LPWStr)] string progId, out Guid clsid);
    }

    [ComImport, Guid("13486D50-4821-11D2-A494-3CB306C10000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IServerList
    {
        void EnumClassesOfCategories(uint implemented, IntPtr implementedIds, uint required, IntPtr requiredIds, out IntPtr enumerator);
        void GetClassDetails(ref Guid clsid, out IntPtr progId, out IntPtr userType);
        void CLSIDFromProgID([MarshalAs(UnmanagedType.LPWStr)] string progId, out Guid clsid);
    }
}
