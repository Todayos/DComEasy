using System.Runtime.InteropServices;
using DComEasy.Core.Connections;
using static DComEasy.Windows.Connections.OpcAutomationInterfaces;

namespace DComEasy.Windows.Connections;

internal sealed class AutomationNodeAccess(IAutomationServer server) : IOpcNodeAccess
{
    private IAutomationBrowser? _browser;
    private IAutomationBrowser Browser
    {
        get
        {
            if (_browser is not null) return _browser;
            _browser = server.CreateBrowser();
            _browser.SetFilter("");
            _browser.SetDataType(0);
            _browser.SetAccessRights(0);
            return _browser;
        }
    }
    public bool IsFlat => Browser.GetOrganization() == 2;

    public IEnumerable<string> Names(bool branches)
    {
        if (branches) Browser.ShowBranches(); else Browser.ShowLeafs(false);
        var count = Browser.GetCount();
        for (var index = 1; index <= count; index++) yield return Browser.Item(index);
    }

    public string ItemId(string name) => Browser.GetItemID(name);
    public void Down(string name) => Browser.MoveDown(name);
    public void Up() => Browser.MoveUp();

    public OpcNodeValue Read(string itemId)
    {
        IAutomationGroups? groups = null;
        IAutomationGroup? group = null;
        IAutomationItems? items = null;
        IAutomationItem? item = null;
        int? handle = null;
        try
        {
            groups = server.GetGroups();
            group = groups.Add("DComEasy.Read." + Guid.NewGuid().ToString("N"));
            handle = group.GetServerHandle();
            group.SetIsSubscribed(false);
            group.SetIsActive(false);
            items = group.GetItems();
            item = items.AddItem(itemId, 1);
            item.Read(2, out var value, out var quality, out var timestamp);
            return new(itemId, OpcNodeReader.FormatValue(value), Convert.ToInt32(quality),
                timestamp is DateTime time ? new DateTimeOffset(time) : null);
        }
        finally
        {
            Release(item); Release(items); Release(group);
            try { if (groups is not null && handle is not null) groups.Remove(handle.Value); }
            finally { Release(groups); }
        }
    }

    internal static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
    }
    public void Dispose() => Release(_browser);
}
