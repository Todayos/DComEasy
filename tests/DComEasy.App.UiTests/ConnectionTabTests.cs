using DComEasy.App;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckConnectionTabs()
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        Field<TabControl>(form, "MainTabs").SelectedIndex = 2;
        var tabs = Field<TabControl>(form, "_connectionResultsTabs");
        var progId = Field<Control>(form, "ProgIdTextBox");
        var editor = progId.Controls.OfType<TextBox>().Single();
        var port = Field<TextBox>(form, "PortTextBox");
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            var hint = language == "zh-CN" ? "按 Tab 填入" : "Tab to fill";
            Check(port.PlaceholderText == "135" && editor.PlaceholderText == "Matrikon.OPC.Simulation.1",
                $"{language}: completion placeholders must contain just the values");
            Check(editor.AccessibleDescription?.Contains(hint) == true && !string.IsNullOrEmpty(port.AccessibleDescription),
                $"{language}: preserve accessible descriptions for both fields");
            var summary = Descendants(form).OfType<TableLayoutPanel>().Single(c => c.Name == "ConnectionSummary");
            Check(summary.GetRowHeights()[1] == 0, $"{language}: the idle summary must not repeat the banner");
            Check(tabs.TabCount == 2, "only result and history tabs remain");
            Check(!Descendants(form).Any(c => c.Name == "RefreshMonitorsButton"), "monitor header refresh button is removed");
            Check(Descendants(form).Any(c => c.Name == "RefreshTreeButton"), "left node browser refresh remains");
            Check(Descendants(form).Any(c => c.Name == "ClearMonitorsButton"), "monitor clear action remains");
            Check(Descendants(tabs.TabPages[0]).Any(c => c.Name == "OpcNodesTree"), "result retains OPC node browser");
            Check(Descendants(tabs.TabPages[0]).Any(c => c.Name == "OpcValueGrid"), "result retains monitoring list");
            tabs.SelectedIndex = 1;
            Application.DoEvents();
            Check(Descendants(tabs.SelectedTab!).Any(c => c.Name == "ConnectionHistoryGrid"), "second tab opens history");
            tabs.SelectedIndex = 0;
        }
        var status = Descendants(form).Single(c => c.Name == "ConnectionSummaryStatus");
        var result = ProbeErrorClassifier.Succeeded(TimeSpan.FromMilliseconds(10));
        form.ShowProbeResult(result);
        Check(!status.Visible, "successful connections should only show one success message");
        var reads = Field<Dictionary<string, LocalizedText>>(form, "_opcReadErrors");
        reads["test"] = LocalizedText.Raw("read failed");
        form.ShowProbeResult(result);
        Check(status.Visible && ((TableLayoutPanel)status.Parent!).GetRowHeights()[1] > 0,
            "a read error must not hide the successful connection status");
        reads.Clear();
        form.ShowProbeResult(result);
        Check(!status.Visible, "the duplicate status must disappear when the read error clears");
        var items = (ListBox.ObjectCollection)progId.GetType().GetProperty("Items", PrivateInstance)!.GetValue(progId)!;
        var selectedIndex = progId.GetType().GetProperty("SelectedIndex", PrivateInstance)!;
        var droppedDown = progId.GetType().GetProperty("DroppedDown", PrivateInstance)!;
        Check(editor.ReadOnly == false, "discovered ProgID list must remain editable");
        Check(progId.GetType().Name == "DiscoveryComboBox"
              && progId.Parent?.Height == 32
              && progId.Parent.Padding == new Padding(1)
              && progId.Margin == new Padding(9, 0, 0, 0)
              && progId.Height == 30
              && progId.Region is { } clip
              && !clip.IsVisible(progId.ClientSize.Width - 1, 0)
              && clip.IsVisible(progId.ClientSize.Width - 2, progId.ClientSize.Height / 2),
            "ProgID discovery input must use the same themed shell, height and spacing as existing inputs");
        Check(progId.Controls.OfType<TextBox>().Count() == 1
              && !progId.Controls.OfType<ComboBox>().Any()
              && progId.Controls.Count == 3,
            "ProgID discovery input must have one editor and two icon surfaces without a native ComboBox overlay");
        Check(progId.Controls.Find("DiscoverySearchButton", false).Single().BackColor == Color.White
              && progId.Controls.Find("DiscoveryDropDownButton", false).Single().BackColor == Color.White,
            "discovery and list actions must share the input's white default background");
        Check(progId.Controls.Find("DiscoverySearchButton", false).Single().Height == progId.ClientSize.Height
              && progId.Controls.Find("DiscoveryDropDownButton", false).Single().Height == progId.ClientSize.Height,
            "icon hover surfaces must fill the complete input interior height");
        var dropDownAction = progId.Controls.Find("DiscoveryDropDownButton", false).Single();
        Check((bool)dropDownAction.GetType().GetProperty("DrawsLeadingDivider", PrivateInstance)!
            .GetValue(dropDownAction)!,
            "the two icon actions must be separated by a short centered divider");
        Check(!Descendants(form).Any(control => control.Name == "DiscoverServersButton"),
            "server discovery must be initiated from the ProgID search icon instead of a separate button");
        Check(progId.GetType().GetEvent("EmptyDropDownRequested", PrivateInstance) is null,
            "an empty server list must not turn the dropdown action into discovery");
        var host = Field<TextBox>(form, "HostTextBox");
        var clsid = Field<TextBox>(form, "ClsidTextBox");
        Check(host.TextLength == 0 && editor.TextLength == 0 && port.Text == "135",
            "Tab defaults must not prefill empty connection fields");
        port.Clear();
        host.Focus();
        PressTab(host);
        Check(host.TextLength == 0 && port.Focused && port.TextLength == 0,
            "Tab from host must only focus the empty port without filling either field");
        foreach (var (input, value, next) in new[]
        {
            (port, "135", editor), (editor, "Matrikon.OPC.Simulation.1", clsid)
        })
        {
            input.Focus();
            Check(input.Focused && input.TextLength == 0, "focus alone must not insert a default");
            foreach (var modifier in new[] { Keys.Shift, Keys.Control })
            {
                var preview = new PreviewKeyDownEventArgs(modifier | Keys.Tab);
                typeof(Control).GetMethod("OnPreviewKeyDown", PrivateInstance)!.Invoke(input, [preview]);
                Check(!preview.IsInputKey && input.TextLength == 0, "modified Tab must remain available for navigation");
            }
            PressTab(input);
            Check(input.Focused && input.Text == value && input.SelectionStart == value.Length,
                $"Tab in an empty input must insert {value} and keep the caret at its end");
            PressTab(input);
            Check(next.Focused && next.TextLength == 0 && input.Text == value,
                $"Tab after accepting {value} must move to the next field without filling it");
            input.Focus();
            input.Text = value[..2];
            PressTab(input);
            Check(next.Focused && input.Text == value[..2],
                "Tab must preserve partial input and advance normally");
            input.Clear();
        }
        clsid.Focus();
        PressTab(clsid);
        Check(clsid.TextLength == 0 && !clsid.Focused, "a CLSID format hint is not a usable default");
        port.Text = "135";

        static void PressTab(TextBox input)
        {
            const int keyDown = 0x0100;
            var message = Message.Create(input.Handle, keyDown, (IntPtr)Keys.Tab, IntPtr.Zero);
            if (input.PreProcessControlMessage(ref message) == PreProcessControlState.MessageNeeded)
                MonitoringSendMessage(message.HWnd, keyDown, message.WParam, message.LParam);
            Application.DoEvents();
        }

        var first = new OpcServerDescriptor("KEPServerEX 6.18", "Kepware.KEPServerEX.V6", null,
            Guid.Parse("7bc0cc8e-482c-47ca-abdc-0fe7f9c6e729"),
            [OpcServerRegistrationCategory.Da10, OpcServerRegistrationCategory.Da20, OpcServerRegistrationCategory.Da30]);
        var second = new OpcServerDescriptor("Other server", "Other.Server.1", null, Guid.NewGuid(),
            [OpcServerRegistrationCategory.Da20]);
        form.ShowDiscoveredOpcServers(new([first], [], [], TimeSpan.FromMilliseconds(10), false));
        Check(!(bool)droppedDown.GetValue(progId)!,
            "discovery must only refresh choices and must not open the dropdown");
        Check((int)selectedIndex.GetValue(progId)! == -1 && progId.Text.Length == 0
              && Field<TextBox>(form, "ClsidTextBox").Text.Length == 0,
            "a single discovered server must still wait for an explicit user selection");
        form.ShowDiscoveredOpcServers(new([first, second], [], [], TimeSpan.FromMilliseconds(10), false));
        droppedDown.SetValue(progId, false);
        Check(items.Count == 2 && items[0]!.ToString()!.Contains("Kepware.KEPServerEX.V6")
              && !items[0]!.ToString()!.Contains("DA 1.0"),
            "dropdown must show name and ProgID without DA registration versions");
        selectedIndex.SetValue(progId, 0);
        typeof(MainForm).GetMethod("ApplyDiscoveredServerSelection", PrivateInstance)!.Invoke(form, null);
        Check(progId.Text == "Kepware.KEPServerEX.V6"
              && Field<TextBox>(form, "ClsidTextBox").Text.Equals(first.Clsid.ToString("B"), StringComparison.OrdinalIgnoreCase),
            "choosing a discovered server must fill ProgID and CLSID");
        editor.Text = "Manual.Server.1";
        Check(Field<TextBox>(form, "ClsidTextBox").Text.Length == 0,
            "manual ProgID edits must clear only a discovery-filled CLSID");
        selectedIndex.SetValue(progId, 0);
        typeof(MainForm).GetMethod("ApplyDiscoveredServerSelection", PrivateInstance)!.Invoke(form, null);
        Field<TextBox>(form, "ClsidTextBox").Text = "{11111111-2222-3333-4444-555555555555}";
        editor.Text = "Another.Manual.Server";
        Check(Field<TextBox>(form, "ClsidTextBox").Text == "{11111111-2222-3333-4444-555555555555}",
            "manual CLSID must be preserved when ProgID is edited");
        selectedIndex.SetValue(progId, 0);
        typeof(MainForm).GetMethod("ApplyDiscoveredServerSelection", PrivateInstance)!.Invoke(form, null);
        Field<TextBox>(form, "HostTextBox").Text = "another-host";
        Check(Field<TextBox>(form, "ClsidTextBox").Text.Length == 0 && items.Count == 0,
            "changing hosts must discard the old host's discovered CLSID and choices");
        form.Hide();
    }
}
