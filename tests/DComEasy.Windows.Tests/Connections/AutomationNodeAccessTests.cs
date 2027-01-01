using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;
using static DComEasy.Windows.Connections.OpcAutomationInterfaces;

namespace DComEasy.Windows.Tests.Connections;

public sealed partial class AutomationNodeAccessTests
{
    [Fact]
    public void Automation_browse_uses_one_based_items_and_clears_filters()
    {
        var server = new AutomationServer();
        var result = OpcNodeReader.Run(() => new AutomationNodeAccess(server),
            new("server", "Test.Server", nodeOperation: OpcNodeOperation.Browse), default);
        Assert.Null(result.Error);
        Assert.Equal("opaque:first", Assert.Single(result.Nodes).ItemId);
        Assert.Equal("", server.Browser.FilterValue);
        Assert.Equal(0, server.Browser.AccessRightsValue);
        Assert.Equal(0, server.Browser.DataTypeValue);
        Assert.Equal(0, server.OPCGroups.Adds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Explicit_device_read_receives_byref_outputs_and_removes_temporary_group_even_on_failure(bool fail)
    {
        var server = new AutomationServer();
        server.OPCGroups.Group.OPCItems.Point.Fail = fail;
        var result = OpcNodeReader.Run(() => new AutomationNodeAccess(server),
            new("server", "Test.Server", nodeOperation: OpcNodeOperation.Read, itemId: "opaque:first"), default);
        Assert.Equal(2, server.OPCGroups.Group.OPCItems.Point.Source);
        Assert.Equal("opaque:first", server.OPCGroups.Group.OPCItems.ItemId);
        Assert.Equal(42, server.OPCGroups.Removed);
        if (fail) Assert.NotNull(result.Error);
        else
        {
            Assert.Null(result.Error);
            Assert.Equal("[1, 2]", result.Value!.Value);
            Assert.Equal(0xC0, result.Value.Quality);
            Assert.Equal(new DateTimeOffset(2026, 9, 10, 0, 0, 0, TimeSpan.Zero), result.Value.Timestamp);
        }
    }

    [Theory]
    [InlineData(false, "0")]
    [InlineData(true, "1")]
    [InlineData("", "")]
    public void Automation_read_keeps_boolean_and_empty_values_distinct(object readValue, string expected)
    {
        var server = new AutomationServer();
        server.OPCGroups.Group.OPCItems.Point.ReadValue = readValue;

        var result = OpcNodeReader.Run(() => new AutomationNodeAccess(server),
            new("server", "Test.Server", nodeOperation: OpcNodeOperation.Read, itemId: "opaque:first"), default);

        Assert.Null(result.Error);
        Assert.Equal(expected, result.Value!.Value);
        Assert.Equal(0xC0, result.Value.Quality);
        Assert.NotNull(result.Value.Timestamp);
    }

    private sealed class AutomationServer : IAutomationServer
    {
        public AutomationBrowser Browser { get; } = new();
        public IAutomationBrowser? BrowserOverride { get; init; }
        public AutomationGroups OPCGroups { get; } = new();
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public void StartTime() { throw new NotSupportedException(); }
        public void CurrentTime() { throw new NotSupportedException(); }
        public void LastUpdateTime() { throw new NotSupportedException(); }
        public void MajorVersion() { throw new NotSupportedException(); }
        public void MinorVersion() { throw new NotSupportedException(); }
        public void BuildNumber() { throw new NotSupportedException(); }
        public void VendorInfo() { throw new NotSupportedException(); }
        public int GetServerState() { throw new NotSupportedException(); }
        public void ServerName() { throw new NotSupportedException(); }
        public void ServerNode() { throw new NotSupportedException(); }
        public void ClientName() { throw new NotSupportedException(); }
        public void SetClientName() { throw new NotSupportedException(); }
        public void LocaleId() { throw new NotSupportedException(); }
        public void SetLocaleId() { throw new NotSupportedException(); }
        public void Bandwidth() { throw new NotSupportedException(); }
        public IAutomationGroups GetGroups() { return OPCGroups; }
        public void PublicGroupNames() { throw new NotSupportedException(); }
        public void GetOPCServers() { throw new NotSupportedException(); }
        public void Connect(string progId, object host) { throw new NotSupportedException(); }
        public void Disconnect() { throw new NotSupportedException(); }
        public IAutomationBrowser CreateBrowser() { return BrowserOverride ?? Browser; }
    }
    private sealed class AutomationBrowser : IAutomationBrowser
    {
        public string FilterValue { get; private set; } = "old filter";
        public short DataTypeValue { get; private set; } = 8;
        public int AccessRightsValue { get; private set; } = 3;
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public int GetOrganization() { return 2; }
        public void Filter() { throw new NotSupportedException(); }
        public void SetFilter(string value) { FilterValue = value; }
        public void DataType() { throw new NotSupportedException(); }
        public void SetDataType(short value) { DataTypeValue = value; }
        public void AccessRights() { throw new NotSupportedException(); }
        public void SetAccessRights(int value) { AccessRightsValue = value; }
        public void CurrentPosition() { throw new NotSupportedException(); }
        public int GetCount() { return 1; }
        public void NewEnum() { throw new NotSupportedException(); }
        public string Item(object index) { return (int)index == 1 ? "first" : throw new IndexOutOfRangeException(); }
        public void ShowBranches() { throw new NotSupportedException(); }
        public void ShowLeafs(object flat) { Assert.Equal(false, flat); }
        public void MoveUp() { throw new NotSupportedException(); }
        public void MoveToRoot() { throw new NotSupportedException(); }
        public void MoveDown(string name) { throw new NotSupportedException(); }
        public void MoveTo() { throw new NotSupportedException(); }
        public string GetItemID(string name) { return "opaque:" + name; }
    }
    private sealed class AutomationGroups : IAutomationGroups
    {
        public AutomationGroup Group { get; } = new();
        public int Adds { get; private set; }
        public int Removed { get; private set; }
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public void Parent() { throw new NotSupportedException(); }
        public void DefaultGroupIsActive() { throw new NotSupportedException(); }
        public void SetDefaultGroupIsActive() { throw new NotSupportedException(); }
        public void DefaultGroupUpdateRate() { throw new NotSupportedException(); }
        public void SetDefaultGroupUpdateRate() { throw new NotSupportedException(); }
        public void DefaultGroupDeadband() { throw new NotSupportedException(); }
        public void SetDefaultGroupDeadband() { throw new NotSupportedException(); }
        public void DefaultGroupLocaleID() { throw new NotSupportedException(); }
        public void SetDefaultGroupLocaleID() { throw new NotSupportedException(); }
        public void DefaultGroupTimeBias() { throw new NotSupportedException(); }
        public void SetDefaultGroupTimeBias() { throw new NotSupportedException(); }
        public void Count() { throw new NotSupportedException(); }
        public void NewEnum() { throw new NotSupportedException(); }
        public void Item() { throw new NotSupportedException(); }
        public IAutomationGroup Add(object name) { Adds++; return Group; }
        public void GetOPCGroup() { throw new NotSupportedException(); }
        public void RemoveAll() { throw new NotSupportedException(); }
        public void Remove(object handle) { Removed = (int)handle; }
    }
    private sealed class AutomationGroup : IAutomationGroup
    {
        public AutomationItems OPCItems { get; } = new();
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public void Parent() { throw new NotSupportedException(); }
        public void Name() { throw new NotSupportedException(); }
        public void SetName() { throw new NotSupportedException(); }
        public void IsPublic() { throw new NotSupportedException(); }
        public void IsActive() { throw new NotSupportedException(); }
        public void SetIsActive(bool value) { Assert.False(value); }
        public void IsSubscribed() { throw new NotSupportedException(); }
        public void SetIsSubscribed(bool value) { Assert.False(value); }
        public void ClientHandle() { throw new NotSupportedException(); }
        public void SetClientHandle() { throw new NotSupportedException(); }
        public int GetServerHandle() { return 42; }
        public void LocaleID() { throw new NotSupportedException(); }
        public void SetLocaleID() { throw new NotSupportedException(); }
        public void TimeBias() { throw new NotSupportedException(); }
        public void SetTimeBias() { throw new NotSupportedException(); }
        public void DeadBand() { throw new NotSupportedException(); }
        public void SetDeadBand() { throw new NotSupportedException(); }
        public void UpdateRate() { throw new NotSupportedException(); }
        public void SetUpdateRate() { throw new NotSupportedException(); }
        public IAutomationItems GetItems() { return OPCItems; }
    }
    private sealed class AutomationItems : IAutomationItems
    {
        public string? ItemId { get; private set; }
        public AutomationItem Point { get; } = new();
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public void Parent() { throw new NotSupportedException(); }
        public void DefaultRequestedDataType() { throw new NotSupportedException(); }
        public void SetDefaultRequestedDataType() { throw new NotSupportedException(); }
        public void DefaultAccessPath() { throw new NotSupportedException(); }
        public void SetDefaultAccessPath() { throw new NotSupportedException(); }
        public void DefaultIsActive() { throw new NotSupportedException(); }
        public void SetDefaultIsActive() { throw new NotSupportedException(); }
        public void Count() { throw new NotSupportedException(); }
        public void NewEnum() { throw new NotSupportedException(); }
        public void Item() { throw new NotSupportedException(); }
        public void GetOPCItem() { throw new NotSupportedException(); }
        public IAutomationItem AddItem(string itemId, int clientHandle) { ItemId = itemId; return Point; }
    }
    private sealed class AutomationItem : IAutomationItem
    {
        public bool Fail { get; set; }
        public object ReadValue { get; set; } = new[] { 1, 2 };
        public short Source { get; private set; }
        public void ReservedGetTypeInfoCount() { throw new NotSupportedException(); }
        public void ReservedGetTypeInfo() { throw new NotSupportedException(); }
        public void ReservedGetIDsOfNames() { throw new NotSupportedException(); }
        public void ReservedInvoke() { throw new NotSupportedException(); }
        public void Parent() { throw new NotSupportedException(); }
        public void ClientHandle() { throw new NotSupportedException(); }
        public void SetClientHandle() { throw new NotSupportedException(); }
        public void ServerHandle() { throw new NotSupportedException(); }
        public void AccessPath() { throw new NotSupportedException(); }
        public void AccessRights() { throw new NotSupportedException(); }
        public void ItemID() { throw new NotSupportedException(); }
        public void IsActive() { throw new NotSupportedException(); }
        public void SetIsActive() { throw new NotSupportedException(); }
        public void RequestedDataType() { throw new NotSupportedException(); }
        public void SetRequestedDataType() { throw new NotSupportedException(); }
        public void Value() { throw new NotSupportedException(); }
        public void Quality() { throw new NotSupportedException(); }
        public void TimeStamp() { throw new NotSupportedException(); }
        public void CanonicalDataType() { throw new NotSupportedException(); }
        public void EUType() { throw new NotSupportedException(); }
        public void EUInfo() { throw new NotSupportedException(); }
        public void Read(short source, out object value, out object quality, out object timestamp) { Source = source; if (Fail) throw new InvalidOperationException("device unavailable"); value = ReadValue; quality = 0xC0; timestamp = new DateTime(2026, 9, 10, 0, 0, 0, DateTimeKind.Utc); }
    }
}
