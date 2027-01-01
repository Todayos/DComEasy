using System.Runtime.InteropServices;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class OpcServerResolverTests
{
    [Fact]
    public void Modern_and_legacy_discovery_pass_the_exact_ProgID_and_return_the_remote_CLSID()
    {
        var modern = new Modern();
        var legacy = new Legacy();
        Assert.Equal(Modern.Id, OpcServerResolver.ResolveFromServerList(modern, "Vendor.Server.V6"));
        Assert.Equal(Modern.Id, OpcServerResolver.ResolveFromServerList(legacy, "Vendor.Server.V6"));
        Assert.Equal("Vendor.Server.V6", modern.Received);
        Assert.Equal("Vendor.Server.V6", legacy.Received);
    }

    [Fact]
    public void Empty_CLSID_and_remote_access_denial_are_not_silently_retried_through_automation()
    {
        Assert.Equal(unchecked((int)0x80040154), Assert.Throws<COMException>(() =>
            OpcServerResolver.ResolveFromServerList(new Modern { Empty = true }, "Server")).HResult);
        Assert.Equal(unchecked((int)0x80070005), Assert.Throws<COMException>(() =>
            OpcServerResolver.ResolveFromServerList(new Modern { Denied = true }, "Server")).HResult);
    }

    private sealed class Modern : OpcServerResolver.IServerList2
    {
        internal static readonly Guid Id = Guid.Parse("7bc0cc8e-482c-47ca-abdc-0fe7f9c6e729");
        internal string? Received;
        internal bool Empty, Denied;
        public void CLSIDFromProgID(string progId, out Guid clsid)
        {
            Received = progId;
            if (Denied) throw new COMException("denied", unchecked((int)0x80070005));
            clsid = Empty ? Guid.Empty : Id;
        }
        public void EnumClassesOfCategories(uint a, IntPtr b, uint c, IntPtr d, out IntPtr e) => throw new NotSupportedException();
        public void GetClassDetails(ref Guid a, out IntPtr b, out IntPtr c, out IntPtr d) => throw new NotSupportedException();
    }
    private sealed class Legacy : OpcServerResolver.IServerList
    {
        internal string? Received;
        public void CLSIDFromProgID(string progId, out Guid clsid) { Received = progId; clsid = Modern.Id; }
        public void EnumClassesOfCategories(uint a, IntPtr b, uint c, IntPtr d, out IntPtr e) => throw new NotSupportedException();
        public void GetClassDetails(ref Guid a, out IntPtr b, out IntPtr c) => throw new NotSupportedException();
    }
}
