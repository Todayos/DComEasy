using DComEasy.Core.Localization;
using DComEasy.Core.Connections;
#nullable enable

namespace DComEasy.App;

partial class MainForm
{
    private System.ComponentModel.IContainer? components;
    internal TabControl MainTabs = null!;
    internal TextBox UserNameTextBox = null!;
    internal TextBox PasswordTextBox = null!;
    internal ThemedButton PasswordVisibilityButton = null!;
    internal ToolStripMenuItem CreateUserMenuItem = null!;
    internal ThemedButton UserActionsButton = null!;
    internal AppIconControl UserStatusIcon = null!;
    internal Label UserStatusLabel = null!;
    private readonly GuideLink _userGuide = new("UserGuide");
    internal Label AuthenticationCurrentValueLabel = null!;
    internal ComboBox AuthenticationLevelComboBox = null!;
    internal DataGridView ProtocolsGrid = null!;
    internal Label ProtocolStatusLabel = null!;
    internal MergedCellsDataGridView PermissionsGrid = null!;
    internal TextBox HostTextBox = null!;
    internal TextBox PortTextBox = null!;
    internal DiscoveryComboBox ProgIdTextBox = null!;
    internal TextBox ClsidTextBox = null!;
    internal Button CheckButton = null!;
    internal Button ExportReportButton = null!;
    internal Button ConfigurationChangesTabButton = null!;
    internal Button ConfigurationTemplateButton = null!;
    private Action _showConfigurationChanges = null!;
    internal Button ImportConfigurationButton = null!;
    internal Button ExportConfigurationButton = null!;
    internal Button PreviewConfigurationButton = null!;
    internal DataGridView EnvironmentRepairGrid = null!;
    private Label _planHeading = null!;
    private FlowLayoutPanel _repairSummaryHeading = null!;
    internal Button ConfigureButton = null!;
    internal Button TestConnectionButton = null!;
    internal DataGridView InspectionGrid = null!;
    internal MergedCellsDataGridView DcomRolePermissionsGrid = null!;
    internal TextBox OperationLogTextBox = null!;
    internal RichTextBox ConfigurationPlanTextBox = null!;
    private readonly GuideLink _planGuide = new("ConfigurationResultGuide");
    internal Label ConnectionIdentityLabel = null!;
    internal ConnectionDetailsBox ConnectionLogTextBox = null!;
    private Action? _connectionSummaryRender;
    private Control _connectionDetails = null!;

    private NavigationButton InspectionNavigationButton = null!;
    private NavigationButton ConfigurationNavigationButton = null!;
    private NavigationButton ConnectionNavigationButton = null!;
    private NavigationButton NetworkNavigationButton = null!;
    private NavigationButton MonitoringNavigationButton = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeMonitoringServices();
            _opcCancellation?.Cancel();
            _parallelNetworkCheck?.Cancel();
            _operationCancellation?.Cancel();
            _operationCancellation?.Dispose();
            _operationCancellation = null;
            components?.Dispose();
            _trayApplicationIcon?.Dispose();
            _applicationIcon?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();

        CheckButton = ActionButton(() => UiText.Get("App.MainForm_Designer.RunCheck"), primary: true);
        ((ThemedButton)CheckButton).Icon = ThemedButtonIcon.Play;
        ExportReportButton = CreateReportExportButton();
        ConfigurationChangesTabButton = ConfigurationCardTabButton(
            () => UiText.Get("App.MainForm_Designer.Changes"),
            ThemedButtonIcon.Document);
        ConfigurationChangesTabButton.Name = "ConfigurationChangesTabButton";
        ConfigurationTemplateButton = ConfigurationCardTabButton(
            () => UiText.Get("App.Template.Menu"),
            ThemedButtonIcon.ConfigurationTemplate);
        ConfigurationTemplateButton.Name = "ConfigurationTemplateButton";
        UiBindings.Bind(ConfigurationTemplateButton, "AccessibleName", () => UiText.Get("App.Template.Menu"));
        UiBindings.Bind(ConfigurationTemplateButton, "AccessibleDescription", () => UiText.Get("App.Template.MenuHint"));
        ImportConfigurationButton = ActionButton(() => UiText.Get("App.Template.ImportAction"));
        ImportConfigurationButton.Name = "ImportConfigurationButton";
        ExportConfigurationButton = ActionButton(() => UiText.Get("App.Template.ExportAction"));
        ExportConfigurationButton.Name = "ExportConfigurationButton";
        PreviewConfigurationButton = ActionButton(() => UiText.Get("App.MainForm_Designer.PreviewChanges"));
        ((ThemedButton)PreviewConfigurationButton).Icon = ThemedButtonIcon.Preview;
        PreviewConfigurationButton.Enabled = false;
        ConfigureButton = ActionButton(() => UiText.Get("App.MainForm_Designer.ApplyConfiguration"), primary: true);
        ((ThemedButton)ConfigureButton).Icon = ThemedButtonIcon.Play;
        ConfigureButton.Enabled = false;
        TestConnectionButton = ActionButton(() => UiText.Get("App.MainForm_Designer.TestConnection"), primary: true);
        ((ThemedButton)TestConnectionButton).Icon = ThemedButtonIcon.Play;
        TestConnectionButton.Enabled = false;
        CreateUserMenuItem = UiBindings.Bind(new ToolStripMenuItem { Name = "CreateLocalUser", Enabled = false },
            "Text", () => UiText.Get("App.MainForm_Designer.CreateUser"));
        UserActionsButton = UiBindings.Bind(UiBindings.Bind(UiBindings.Bind(new ThemedButton
        {
            AccessibleDescription = UiText.Get("App.Configuration.UserActionsDescription"),
            AccessibleName = UiText.Get("App.Configuration.UserActions"),
            BackColor = UiTheme.SurfaceRaised,
            ForeColor = UiTheme.MutedText,
            FlatStyle = FlatStyle.Flat,
            Height = 36,
            Icon = ThemedButtonIcon.Shield,
            IconOnly = false,
            Margin = new Padding(4, 2, 0, 2),
            MinimumSize = new Size(148, 36),
            TabStop = true,
            Width = 148
        }, "Text", () => UiText.Get("App.Configuration.UserActions")),
            "AccessibleDescription", () => UiText.Get("App.Configuration.UserActionsDescription")),
            "AccessibleName", () => UiText.Get("App.Configuration.UserActions"));
        UserActionsButton.FlatAppearance.BorderColor = UiTheme.BorderStrong;
        UserActionsButton.FlatAppearance.MouseOverBackColor = UiTheme.Selection;
        var credentialToolTip = new ThemedToolTip(components);
        UiBindings.BindAction(UserActionsButton, "CredentialToolTip", () => credentialToolTip.SetToolTip(UserActionsButton, UiText.Get("App.Configuration.UserActionsDescription")));

        MainTabs = new TabControl
        {
            Appearance = TabAppearance.FlatButtons,
            Dock = DockStyle.Fill,
            ItemSize = new Size(0, 1),
            Margin = Padding.Empty,
            Padding = Point.Empty,
            SelectedIndex = 0,
            SizeMode = TabSizeMode.Fixed,
            TabStop = false
        };
        var inspectionPage = Page(() => UiText.Get("App.MainForm_Designer.ConfigurationCheck"));
        var configurationPage = Page(() => UiText.Get("App.MainForm_Designer.ApplyConfiguration94"));
        var connectionPage = Page(() => UiText.Get("App.MainForm_Designer.OPCDAConnectionTest"));
        var networkPage = Page(() => UiText.Get("App.Network.Title"));
        var monitoringPage = Page(() => UiText.Get("App.Monitoring.Menu"));
        monitoringPage.Name = "MonitoringPageTab";
        MainTabs.TabPages.AddRange([inspectionPage, configurationPage, connectionPage, networkPage]);

        InspectionNavigationButton = UiBindings.Bind(new NavigationButton(UiText.Get("App.MainForm_Designer.ConfigurationCheck96"), NavigationGlyph.Inspection), "Text", () => UiText.Get("App.MainForm_Designer.ConfigurationCheck96"));
        UiBindings.Bind(InspectionNavigationButton, nameof(Control.AccessibleName), () => UiText.Get("App.MainForm_Designer.ConfigurationCheck96"));
        ConfigurationNavigationButton = UiBindings.Bind(new NavigationButton(UiText.Get("App.MainForm_Designer.ApplyConfiguration97"), NavigationGlyph.Configuration), "Text", () => UiText.Get("App.MainForm_Designer.ApplyConfiguration97"));
        ConnectionNavigationButton = UiBindings.Bind(new NavigationButton(UiText.Get("App.MainForm_Designer.ConnectionTest"), NavigationGlyph.Connection), "Text", () => UiText.Get("App.MainForm_Designer.ConnectionTest"));
        NetworkNavigationButton = UiBindings.Bind(new NavigationButton(UiText.Get("App.Network.Menu"), NavigationGlyph.Network), "Text", () => UiText.Get("App.Network.Menu"));
        MonitoringNavigationButton = UiBindings.Bind(new NavigationButton(UiText.Get("App.Monitoring.Menu"), NavigationGlyph.Monitoring),
            "Text", () => UiText.Get("App.Monitoring.Menu"));
        UiBindings.Bind(NetworkNavigationButton, "AccessibleName", () => UiText.Get("App.Network.Title"));
        InspectionNavigationButton.Click += (_, _) => MainTabs.SelectedIndex = 0;
        ConfigurationNavigationButton.Click += (_, _) => MainTabs.SelectedIndex = 1;
        ConnectionNavigationButton.Click += (_, _) => MainTabs.SelectedIndex = 2;
        NetworkNavigationButton.Click += (_, _) => MainTabs.SelectedIndex = 3;
        MonitoringNavigationButton.Click += (_, _) => MainTabs.SelectedIndex = 4;
        MainTabs.SelectedIndexChanged += (_, _) => UpdateNavigationState();

        inspectionPage.Controls.Add(BuildInspectionPage());
        configurationPage.Controls.Add(BuildConfigurationPage());
        connectionPage.Controls.Add(BuildConnectionPage());
        networkPage.Controls.Add(BuildNetworkPage());
        MainTabs.TabPages.Add(monitoringPage);
        monitoringPage.Controls.Add(BuildMonitoringPage());

        OperationLogTextBox = LogTextBox();

        var workspace = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(24, 24, 24, 24),
            RowCount = 1
        };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var tabHost = new Panel
        {
            BackColor = UiTheme.Window,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        tabHost.Controls.Add(MainTabs);
        MainTabs.Dock = DockStyle.None;
        void FitTabControl()
        {
            // Keep the native tab border outside the workspace without clipping the page.
            const int border = 4;
            MainTabs.Bounds = new Rectangle(
                -border,
                -29,
                tabHost.ClientSize.Width + border * 2,
                tabHost.ClientSize.Height + 29 + border);
        }
        tabHost.Resize += (_, _) => FitTabControl();
        FitTabControl();
        var logSection = Section(() => UiText.Get("App.MainForm_Designer.OperationLog"), OperationLogTextBox);
        var logHelp = UiBindings.Bind(UiBindings.Bind(new HelpHintIcon
        {
            Name = "LogHelpLabel", Location = new Point(78, 10),
            AccessibleName = UiText.Get("App.MainForm_Designer.OperationLogHelp"),
            AccessibleDescription = UiText.Get("App.MainForm_Designer.LiveOutputFromChecksConfigurationAndSystem")
        }, "AccessibleName", () => UiText.Get("App.MainForm_Designer.OperationLogHelp")), "AccessibleDescription", () => UiText.Get("App.MainForm_Designer.LiveOutputFromChecksConfigurationAndSystem"));
        _logHelpToolTip = new ThemedToolTip(components!);
        UiBindings.BindAction(logHelp, "LogHelpToolTip", () => _logHelpToolTip.SetToolTip(logHelp, UiText.Get("App.MainForm_Designer.LiveOutputFromChecksConfigurationAndSystem102")));
        logSection.Controls.Add(logHelp);
        logHelp.BringToFront();
        logSection.Margin = new Padding(0, 12, 0, 0);
        workspace.Controls.Add(BuildLogWorkspace(tabHost, logSection), 0, 0);

        var sidebar = BuildSidebar();
        var root = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 1
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 216F));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.Controls.Add(sidebar, 0, 0);
        root.Controls.Add(workspace, 1, 0);

        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = UiTheme.Window;
        ClientSize = new Size(1672, 941);
        FormBorderStyle = FormBorderStyle.None;
        ForeColor = UiTheme.Text;
        Font = UiTheme.BodyFont();
        MinimumSize = new Size(1180, 760);
        var shellHost = new Panel { BackColor = UiTheme.Window, Dock = DockStyle.Fill, Margin = Padding.Empty };
        shellHost.Controls.Add(root);
        Controls.Add(shellHost);
        InstallDesignWindowChrome(shellHost);
        StartPosition = FormStartPosition.CenterScreen;
        UiBindings.Bind(this, "Text", () => UiText.Get("App.MainForm_Designer.DComEasyOPCDADCOMConfigurationAssistant"));
        UpdateNavigationState();
    }

    private Control BuildSidebar()
    {
        var sidebar = new Panel
        {
            BackColor = UiTheme.Sidebar,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 0, 20)
        };

        var brandAccent = new Panel
        {
            BackColor = UiTheme.Border,
            Height = 1,
            Dock = DockStyle.Top
        };
        var brandCaption = UiBindings.Bind(new Label
        {
            AutoSize = false,
            Cursor = Cursors.Hand,
            Dock = DockStyle.Top,
            Font = UiTheme.BodyFont(),
            ForeColor = UiTheme.FaintText,
            Height = 46,
            Padding = new Padding(61, 0, 0, 0),
            Text = UiText.Get("App.MainForm_Designer.OPCDADCOMTools"),
            TextAlign = ContentAlignment.TopLeft
        }, "Text", () => UiText.Get("App.MainForm_Designer.OPCDADCOMTools"));
        var brand = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Top,
            Font = UiTheme.BrandTitleFont(),
            ForeColor = UiTheme.Text,
            Height = 48,
            Padding = new Padding(66, 12, 0, 0),
            Text = "DComEasy",
            TextAlign = ContentAlignment.TopLeft
        };

        var footer = new Label
        {
            Name = "ApplicationVersionFooter",
            AutoSize = false,
            Dock = DockStyle.Bottom,
            Font = UiTheme.BodyFont(),
            ForeColor = UiTheme.FaintText,
            Height = 64,
            Padding = new Padding(27, 8, 16, 0),
            TextAlign = ContentAlignment.TopLeft
        };

        UiBindings.Bind(footer, "Text", () => "v" + AppVersion.Display + "\r\n" +
            UiText.Get("App.Sidebar.ProcessArchitecture", IntPtr.Size * 8));

        sidebar.Controls.Add(NetworkNavigationButton);
        sidebar.Controls.Add(MonitoringNavigationButton);
        sidebar.Controls.Add(ConnectionNavigationButton);
        sidebar.Controls.Add(ConfigurationNavigationButton);
        sidebar.Controls.Add(InspectionNavigationButton);
        sidebar.Controls.Add(BuildLanguageSelector());
        sidebar.Controls.Add(brandCaption);
        sidebar.Controls.Add(brand);
        sidebar.Controls.Add(brandAccent);
        var brandIcon = new BrandMark
        {
            Location = new Point(20, 16), Size = new Size(38, 38), BackColor = UiTheme.Sidebar
        };
        brand.Controls.Add(brandIcon);
        var contact = UiBindings.Bind(new SidebarContactButton
        {
            Name = "ContactDeveloperButton", Dock = DockStyle.Fill,
            Text = UiText.Get("App.Contact.Menu")
        }, nameof(Control.Text), () => UiText.Get("App.Contact.Menu"));
        UiBindings.Bind(contact, nameof(Control.AccessibleName), () => UiText.Get("App.Contact.Title"));
        contact.Click += (_, _) =>
        {
            var starHint = UiText.Get("App.Contact.StarHint");
            SelectableMessageDialog.Show(this,
                UiText.Get("App.Contact.Body", starHint).Replace("\n", Environment.NewLine, StringComparison.Ordinal),
                UiText.Get("App.Contact.Title"), MessageBoxButtons.OK, MessageBoxIcon.Information,
                showScrollbar: false, showButtons: false, detectLinks: true,
                emphasis: [new DialogTextEmphasis(starHint, Color.FromArgb(164, 78, 0), Enlarge: false)]);
        };
        var contactHost = new Panel
        {
            Name = "ContactDeveloperHost", Dock = DockStyle.Bottom, Height = 44,
            Padding = new Padding(16, 0, 16, 8), BackColor = UiTheme.Sidebar
        };
        contactHost.Controls.Add(contact);
        sidebar.Controls.Add(contactHost);
        sidebar.Controls.Add(footer);
        return sidebar;
    }

    private Control BuildInspectionPage()
    {
        return BuildModernInspectionPage();
    }

    private Control BuildConfigurationPage()
    {
        PreviewConfigurationButton.Name = "PreviewConfigurationHeaderButton";
        ConfigureButton.Name = "ApplyConfigurationHeaderButton";
        var header = BuildConfigurationHeader(() => UiText.Get("App.MainForm_Designer.ApplyConfiguration94"),
            PreviewConfigurationButton, ConfigureButton);
        var page = PageLayout(header, 2);
        page.RowStyles[0].Height = ConfigurationPageLayout.HeaderHeight;
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var body = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 0, 8),
            RowCount = 1
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ConfigurationPageLayout.SidebarWidth));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var editorViewport = new Panel
        {
            Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Window,
            Margin = new Padding(0, 0, 8, 0)
        };
        var editor = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            RowCount = 4
        };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        editorViewport.Controls.Add(editor);
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, ConfigurationPageLayout.CredentialSectionHeight));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 110F));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        UserNameTextBox = InputTextBox();
        PasswordTextBox = InputTextBox();
        PasswordTextBox.UseSystemPasswordChar = true;
        PasswordVisibilityButton = UiBindings.Bind(UiBindings.Bind(new ThemedButton
        {
            AccessibleDescription = UiText.Get("App.MainForm_Designer.ShowOrHideThePassword"),
            AccessibleName = UiText.Get("App.MainForm_Designer.ShowPassword"),
            BackColor = UiTheme.Input,
            CornerRadius = 6,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            ForeColor = UiTheme.MutedText,
            Icon = ThemedButtonIcon.ShowPassword,
            IconOnly = true,
            Kind = ThemedButtonKind.Input,
            Margin = new Padding(0, 2, 2, 2),
            TabStop = false
        }, "AccessibleDescription", () => UiText.Get("App.MainForm_Designer.ShowOrHideThePassword")), "AccessibleName", () => UiText.Get("App.MainForm_Designer.ShowPassword"));
        PasswordVisibilityButton.FlatAppearance.BorderSize = 0;

        var userNameShell = InputShell(UserNameTextBox);
        var passwordShell = InputShell(PasswordTextBox, PasswordVisibilityButton);
        UserActionsButton.AutoSize = false;
        UserActionsButton.MinimumSize = new Size(UserActionsButton.MinimumSize.Width, UiTheme.InputHeight);
        UserActionsButton.Height = UiTheme.InputHeight;
        UserActionsButton.Dock = DockStyle.None;
        UserActionsButton.Anchor = AnchorStyles.Left;
        var credentialFields = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface,
            ColumnCount = 5,
            Dock = DockStyle.Top,
            Height = 86,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 2
        };
        credentialFields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        credentialFields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        credentialFields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        credentialFields.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        credentialFields.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
        credentialFields.Controls.Add(FieldLabel(() => UiText.Get("App.MainForm_Designer.OPCUser")), 0, 0);
        credentialFields.Controls.Add(userNameShell, 1, 0);
        credentialFields.Controls.Add(FieldLabel(() => UiText.Get("App.MainForm_Designer.Password")), 2, 0);
        credentialFields.Controls.Add(passwordShell, 3, 0);
        credentialFields.Controls.Add(UserActionsButton, 4, 0);
        UserStatusIcon = new AppIconControl(AppIcon.Unset, UiTheme.MutedText, 16)
        {
            Name = "UserStatusIcon",
            AccessibleRole = AccessibleRole.PushButton,
            Cursor = Cursors.Hand,
            Dock = DockStyle.Fill,
            Margin = new Padding(4, 2, 0, 2),
            TabStop = true
        };
        UserStatusLabel = UiBindings.Bind(new Label
        {
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.MutedText,
            Margin = new Padding(4, 2, 0, 2),
            MinimumSize = new Size(0, 32),
            Text = UiText.Get("App.MainForm_Designer.OPCUserCredentialsHaveNotBeenValidated"),
            TextAlign = ContentAlignment.MiddleLeft
        }, "Text", () => UiText.Get("App.MainForm_Designer.OPCUserCredentialsHaveNotBeenValidated"));
        var userStatus = new TableLayoutPanel
        {
            ColumnCount = 3,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            RowCount = 1
        };
        userStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24F));
        userStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        userStatus.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        userStatus.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        userStatus.Controls.Add(UserStatusIcon, 0, 0);
        userStatus.Controls.Add(UserStatusLabel, 1, 0);
        userStatus.Controls.Add(_userGuide, 2, 0);
        credentialFields.Controls.Add(userStatus, 0, 1);
        credentialFields.SetColumnSpan(userStatus, 5);
        _credentialHint = SectionCaption(() => UiText.Get("App.MainForm_Designer.ValidateCredentialsBeforeApplyingConfigurationOrTesting"));
        var credentialSection = StepSection(1, AppIcon.User, () => UiText.Get("App.MainForm_Designer.OPCUserCredentials"),
            credentialFields, _credentialHint);
        credentialSection.Name = "CredentialSection";
        credentialSection.Padding = new Padding(16, 44, 16, 8);
        var repairs = BuildEnvironmentRepairs();
        editor.Controls.Add(repairs, 0, 1);
        credentialSection.Margin = new Padding(0, 0, 0, 8);
        editor.Controls.Add(credentialSection, 0, 0);

        AuthenticationCurrentValueLabel = UiBindings.Bind(new Label
        {
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.MutedText,
            Margin = new Padding(4, 4, 8, 0),
            Text = UiText.Get("App.MainForm_Designer.CheckTheCurrentConfigurationFirst"),
            TextAlign = ContentAlignment.MiddleLeft
        }, "Text", () => UiText.Get("App.MainForm_Designer.CheckTheCurrentConfigurationFirst"));
        AuthenticationLevelComboBox = new ThemedComboBox
        {
            BackColor = UiTheme.Input,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            ForeColor = UiTheme.Text,
            Font = UiTheme.BodyFont(),
            Margin = new Padding(8, 0, 6, 0)
        };
        AuthenticationLevelComboBox.Items.AddRange([UiText.Get("App.MainForm_Designer.None"), UiText.Get("App.MainForm_Designer.Connect"), UiText.Get("App.MainForm_Designer.Call"), UiText.Get("App.MainForm_Designer.Packet"), UiText.Get("App.MainForm_Designer.PacketIntegrity"), UiText.Get("App.MainForm_Designer.PacketPrivacy")]);
        AuthenticationLevelComboBox.SelectedIndex = -1;
        var authenticationFields = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            Height = 92,
            Margin = Padding.Empty,
            RowCount = 1
        };
        authenticationFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        authenticationFields.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var choices = new[]
        {
            "App.MainForm_Designer.None",
            "App.MainForm_Designer.Connect", "App.MainForm_Designer.Call",
            "App.MainForm_Designer.Packet", "App.MainForm_Designer.PacketIntegrity",
            "App.MainForm_Designer.PacketPrivacy"
        };
        var descriptions = new[]
        {
            "App.Configuration.AuthNoneHint",
            "App.Configuration.AuthConnectHint", "App.Configuration.AuthCallHint",
            "App.Configuration.AuthPacketHint", "App.Configuration.AuthIntegrityHint",
            "App.Configuration.AuthPrivacyHint"
        };
        var radioRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = false, ColumnCount = choices.Length, RowCount = 1,
            BackColor = UiTheme.Surface, Margin = Padding.Empty
        };
        radioRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        for (var index = 0; index < choices.Length; index++)
        {
            var choiceIndex = index;
            var radio = UiBindings.Bind(UiBindings.Bind(new ThemedRadioButton
            {
                AutoSize = true, Height = 28, Margin = Padding.Empty,
                Font = UiTheme.GridFont(), ForeColor = UiTheme.Text, Checked = false,
                TextAlign = ContentAlignment.MiddleLeft,
                AccessibleName = UiText.Get(choices[index])
            }, "Text", () => UiText.Get(choices[choiceIndex])), nameof(Control.AccessibleName),
                () => UiText.Get(choices[choiceIndex]));
            var choiceToolTip = new ThemedToolTip(components!);
            UiBindings.BindAction(radio, "AuthenticationChoiceToolTip", () =>
                choiceToolTip.SetToolTip(radio, UiText.Get(choices[choiceIndex])));
            radio.Disposed += (_, _) => choiceToolTip.Dispose();
            radio.CheckedChanged += (_, _) =>
            {
                if (radio.Checked && AuthenticationLevelComboBox.SelectedIndex != choiceIndex)
                    AuthenticationLevelComboBox.SelectedIndex = choiceIndex;
            };
            AuthenticationLevelComboBox.SelectedIndexChanged += (_, _) =>
                radio.Checked = AuthenticationLevelComboBox.SelectedIndex == choiceIndex;
            var choicePanel = new TableLayoutPanel
            {
                BackColor = UiTheme.Surface, ColumnCount = 1, Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0), RowCount = 2
            };
            choicePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            choicePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            choicePanel.Controls.Add(radio, 0, 0);
            var descriptionKey = descriptions[index];
            choicePanel.Controls.Add(UiBindings.Bind(new SmoothTextLabel
            {
                AutoEllipsis = false, Dock = DockStyle.Fill, Font = UiTheme.GridFont(),
                ForeColor = UiTheme.FaintText, Margin = new Padding(22, 0, 0, 0),
                TextAlign = ContentAlignment.TopLeft, UseCompatibleTextRendering = true
            }, "Text", () => UiText.Get(descriptionKey)), 0, 1);
            radioRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / choices.Length));
            radioRow.Controls.Add(choicePanel, index, 0);
        }
        void ArrangeAuthenticationChoices()
        {
            var chinese = UiText.Culture.TwoLetterISOLanguageName == "zh";
            var width = radioRow.ClientSize.Width;
            var compact = width < radioRow.LogicalToDeviceUnits(chinese ? 750 : 900);
            var visibleChoices = width >= radioRow.LogicalToDeviceUnits(chinese ? 480 : 680) ? 3 : 2;
            radioRow.AutoScroll = compact;
            foreach (ColumnStyle style in radioRow.ColumnStyles)
            {
                style.SizeType = compact ? SizeType.Absolute : SizeType.Percent;
                style.Width = compact ? width / visibleChoices : 100F / choices.Length;
            }
        }
        radioRow.SizeChanged += (_, _) => ArrangeAuthenticationChoices();
        UiBindings.BindAction(radioRow, "ArrangeChoices", ArrangeAuthenticationChoices);
        authenticationFields.Controls.Add(radioRow, 0, 0);
        string CurrentAuthentication() => UiText.Get("App.Configuration.CurrentAuthentication", AuthenticationCurrentValueLabel.Text);
        var authenticationCaption = SectionCaption(CurrentAuthentication);
        var authenticationSection = StepSection(3, AppIcon.Shield, () => UiText.Get("App.MainForm_Designer.DefaultAuthenticationLevel"),
            authenticationFields, authenticationCaption);
        AuthenticationCurrentValueLabel.TextChanged += (_, _) => authenticationCaption.Text = CurrentAuthentication();
        CopyableMessage.Attach(authenticationCaption);
        authenticationSection.Name = "AuthenticationSection";
        authenticationSection.Padding = new Padding(16, 42, 16, 8);
        authenticationSection.Margin = new Padding(0, 0, 0, 8);

        ProtocolsGrid = new ProtocolDataGridView
        {
            Name = "ProtocolsGrid",
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeight = 34,
            Cursor = Cursors.Hand,
            Dock = DockStyle.Fill,
            ReadOnly = false,
            RowHeadersVisible = false,
            ScrollBars = ScrollBars.None
        };
        UiTheme.StyleGrid(ProtocolsGrid, fullRowSelection: false);
        ProtocolsGrid.ColumnHeadersHeight = 32;
        ProtocolsGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 4, 2);
        ProtocolsGrid.RowTemplate.MinimumHeight = 32;
        ProtocolsGrid.RowTemplate.Height = 32;
        ProtocolsGrid.DefaultCellStyle.Padding = new Padding(6, 3, 6, 3);
        ProtocolsGrid.Columns.Add(UiBindings.Bind(new ThemedCheckBoxColumn
        {
            Name = "ProtocolSelected",
            HeaderText = UiText.Get("App.MainForm_Designer.Enabled"),
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleLeft },
            FillWeight = 32,
            MinimumWidth = 46,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Enabled")));
        ProtocolsGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "ProtocolName",
            HeaderText = UiText.Get("App.MainForm_Designer.Protocol"),
            FillWeight = 140,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Protocol")));
        ProtocolsGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "ProtocolCode",
            HeaderText = UiText.Get("App.MainForm_Designer.ProtocolID"),
            FillWeight = 96,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.ProtocolID")));
        ProtocolsGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "ProtocolDescription",
            HeaderText = UiText.Get("App.Protocol.Description"),
            FillWeight = 180,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.Protocol.Description")));
        ProtocolsGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "ProtocolCurrent",
            HeaderText = UiText.Get("App.MainForm_Designer.CurrentStatus"),
            FillWeight = 64,
            MinimumWidth = 70,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter
            },
            HeaderCell = new DataGridViewColumnHeaderCell
            {
                Style = new DataGridViewCellStyle
                {
                    Alignment = DataGridViewContentAlignment.MiddleCenter
                }
            },
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.CurrentStatus")));
        ProtocolsGrid.CellPainting += PaintProtocolAvailabilityBadge;
        ProtocolStatusLabel = UiBindings.Bind(new Label
        {
            AutoEllipsis = true,
            Dock = DockStyle.Bottom,
            ForeColor = UiTheme.FaintText,
            Height = 20,
            Text = UiText.Get("App.MainForm_Designer.CheckTheCurrentConfigurationFirst150"),
            TextAlign = ContentAlignment.MiddleLeft
        }, "Text", () => UiText.Get("App.MainForm_Designer.CheckTheCurrentConfigurationFirst150"));
        var protocolContent = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            RowCount = 2
        };
        protocolContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        protocolContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        protocolContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
        protocolContent.Controls.Add(SlimDataGridViewHost.Create(ProtocolsGrid), 0, 0);
        protocolContent.Controls.Add(ProtocolStatusLabel, 0, 1);
        var protocolSection = StepSection(4, AppIcon.Network, () => UiText.Get("App.MainForm_Designer.DefaultProtocols"), protocolContent,
            SectionCaption(() => UiText.Get("App.MainForm_Designer.CheckToEnableDragProtocolNamesTo")));

        protocolSection.Padding = new Padding(16, 44, 16, 8);
        editor.Controls.Add(authenticationSection, 0, 2);

        PermissionsGrid = new EditableDcomPermissionGrid
        {
            Name = "PermissionsGrid",
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            Dock = DockStyle.Fill,
            ReadOnly = false
        };
        UiTheme.StyleDcomPermissionGrid(PermissionsGrid);
        PermissionsGrid.ScrollBars = ScrollBars.None;
        var permissionAreaColumn = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "PermissionArea", HeaderText = UiText.Get("App.MainForm_Designer.PermissionType153"), ReadOnly = true, FillWeight = 120 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.PermissionType153"));
        permissionAreaColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        permissionAreaColumn.DefaultCellStyle.Padding = Padding.Empty;
        PermissionsGrid.Columns.Add(permissionAreaColumn);
        var permissionScopeColumn = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "PermissionScope", HeaderText = UiText.Get("App.MainForm_Designer.Settings154"), ReadOnly = true, FillWeight = 105 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Settings154"));
        permissionScopeColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        permissionScopeColumn.DefaultCellStyle.Padding = Padding.Empty;
        PermissionsGrid.Columns.Add(permissionScopeColumn);
        var permissionPrincipalColumn = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "Principal", HeaderText = UiText.Get("App.MainForm_Designer.UserGroup155"), ReadOnly = true, FillWeight = 110 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.UserGroup155"));
        permissionPrincipalColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        PermissionsGrid.Columns.Add(permissionPrincipalColumn);
        PermissionsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sid", HeaderText = "SID", ReadOnly = true, Visible = false });
        PermissionsGrid.Columns.Add(CheckColumn("LocalAccess", () => UiText.Get("App.MainForm_Designer.LocalAccess156")));
        PermissionsGrid.Columns.Add(CheckColumn("RemoteAccess", () => UiText.Get("App.MainForm_Designer.RemoteAccess157")));
        PermissionsGrid.Columns.Add(CheckColumn("LocalLaunch", () => UiText.Get("App.MainForm_Designer.LocalLaunch158")));
        PermissionsGrid.Columns.Add(CheckColumn("RemoteLaunch", () => UiText.Get("App.MainForm_Designer.RemoteLaunch159")));
        PermissionsGrid.Columns.Add(CheckColumn("LocalActivation", () => UiText.Get("App.MainForm_Designer.LocalActivation160")));
        PermissionsGrid.Columns.Add(CheckColumn("RemoteActivation", () => UiText.Get("App.MainForm_Designer.RemoteActivation161")));
        PermissionsGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "PermissionStatus", HeaderText = UiText.Get("App.MainForm_Designer.CurrentStatus162"), ReadOnly = true, FillWeight = 90 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.CurrentStatus162")));
        ConfigureNonSortableColumns(PermissionsGrid);
        PermissionsGrid.MergeColumn("PermissionArea");
        PermissionsGrid.MergeColumn("PermissionScope");
        PermissionsGrid.AddVerticalSeparatorAfter("PermissionScope");
        var permissionWidth = PermissionsGrid.ClientSize.Width;
        PermissionsGrid.SizeChanged += (_, _) =>
        {
            if (PermissionsGrid.ClientSize.Width == permissionWidth) return;
            permissionWidth = PermissionsGrid.ClientSize.Width;
            FitPermissionColumns();
        };
        FitPermissionColumns();
        var permissionSection = StepSection(5, AppIcon.Users, () => UiText.Get("App.MainForm_Designer.DCOMUserPermissions"),
            SlimDataGridViewHost.Create(PermissionsGrid), SectionCaption(() => UiText.Get("App.MainForm_Designer.ClickAPermissionHeaderToSelectClear")));
        permissionSection.Padding = new Padding(16, 44, 16, 10);
        editor.Controls.Add(StackTables("ConfigurationSplitter", protocolSection, permissionSection,
            minUpper: 146, minLower: 166, defaultHeight: _ => GridSectionHeight(ProtocolsGrid, 76),
            gap: 8, content: ProtocolsGrid), 0, 3);
        void FitEditor()
        {
            var scale = editor.DeviceDpi / 96F;
            var needsWrap = editor.ClientSize.Width < 1000 * scale || UiText.Culture.TwoLetterISOLanguageName != "zh";
            var repairRows = EnvironmentRepairGrid.RowCount;
            var repairHeight = repairRows == 0 ? 56 : GridSectionHeight(EnvironmentRepairGrid, 74);
            var authHeight = needsWrap ? 130 : 112;
            editor.RowStyles[0].Height = ConfigurationPageLayout.CredentialSectionHeight * scale;
            editor.RowStyles[1].Height = repairHeight * scale;
            editor.RowStyles[2].Height = authHeight * scale;
            // Keep both common protocols and at least one permission row reachable when the editor scrolls.
            var tablesHeight = repairRows == 0 ? 320 : 352 + SystemInformation.HorizontalScrollBarHeight / scale;
            editorViewport.AutoScrollMinSize = new Size(0, (int)Math.Ceiling(
                (ConfigurationPageLayout.CredentialSectionHeight + repairHeight + authHeight + tablesHeight) * scale));
        }
        editor.SizeChanged += (_, _) => FitEditor();
        editor.DpiChangedAfterParent += (_, _) => FitEditor();
        UiBindings.BindAction(editor, "FitEditor", FitEditor);
        _fitConfigurationEditor = FitEditor;

        ConfigurationPlanTextBox = new RichTextBox
        {
            Name = "ConfigurationPlanTextBox", Dock = DockStyle.Fill, ReadOnly = true,
            DetectUrls = false, ScrollBars = RichTextBoxScrollBars.None, WordWrap = true,
            Margin = new Padding(4, 8, 0, 4)
        };
        UiTheme.StyleTextBox(ConfigurationPlanTextBox, logOutput: true);
        ConfigurationPlanTextBox.Font = UiTheme.CreateFont(10.5F);
        var confirmation = new TableLayoutPanel
        {
            Name = "ConfigurationConfirmation", BackColor = UiTheme.SurfaceRaised,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(8, 10, 12, 10), RowCount = 1
        };
        confirmation.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        confirmation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        confirmation.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        confirmation.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        confirmation.Controls.Add(new AppIconControl(AppIcon.Clipboard, UiTheme.Accent, 18)
        {
            Name = "ConfigurationConfirmationIcon", Anchor = AnchorStyles.None, Size = new Size(22, 22)
        }, 0, 0);
        _planHeading = new Label
        {
            AutoSize = true, Dock = DockStyle.Fill, Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text,
            Margin = Padding.Empty, Padding = new Padding(8, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };
        confirmation.Controls.Add(_planHeading, 1, 0);
        confirmation.Controls.Add(_planGuide, 2, 0);
        _repairSummaryHeading = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = new Padding(0, 14, 0, 0), Visible = false
        };
        _repairSummaryHeading.Controls.Add(new AppIconControl(AppIcon.Wrench, UiTheme.Accent, 20)
        {
            Size = new Size(24, 26), Margin = new Padding(0, 0, 8, 0)
        });
        _repairSummaryHeading.Controls.Add(UiBindings.Bind(new Label
        {
            AutoSize = true, Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text, Margin = Padding.Empty
        }, "Text", () => UiText.Get("App.Configuration.RepairTitle")));
        UiBindings.BindAction(ConfigurationPlanTextBox, "Text", () => RenderConfigurationSummary());

        var planPanel = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 1, Dock = DockStyle.Fill,
            Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 0), RowCount = 4
        };
        planPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        planPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        planPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        planPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        planPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        planPanel.Controls.Add(_configurationProgress, 0, 0);
        planPanel.Controls.Add(confirmation, 0, 1);
        planPanel.Controls.Add(_repairSummaryHeading, 0, 2);
        planPanel.Controls.Add(SlimRichTextBoxHost.Create(ConfigurationPlanTextBox), 0, 3);
        planPanel.Name = "ConfigurationChangesContent";

        var templateContent = BuildConfigurationTemplateContent();

        var contentHost = new Panel
        {
            Name = "ConfigurationCardContentHost",
            BackColor = UiTheme.Surface,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        contentHost.Controls.Add(templateContent);
        contentHost.Controls.Add(planPanel);

        var planSection = new ThemedPanel
        {
            Name = "ConfigurationPlanSection",
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(16, 44, 16, 16)
        };
        planSection.Controls.Add(contentHost);
        planSection.Controls.Add(ConfigurationChangesTabButton);
        planSection.Controls.Add(ConfigurationTemplateButton);
        void SelectConfigurationCardTab(ConfigurationCardTab selected)
        {
            var visibility = ConfigurationPageLayout.ContentVisibility(selected);
            planPanel.Visible = visibility.ShowChanges;
            templateContent.Visible = visibility.ShowTemplates;
            if (visibility.ShowChanges) planPanel.BringToFront();
            if (visibility.ShowTemplates) templateContent.BringToFront();
            ((ThemedButton)ConfigurationChangesTabButton).Selected = visibility.ShowChanges;
            ((ThemedButton)ConfigurationTemplateButton).Selected = visibility.ShowTemplates;
        }
        void LayoutConfigurationCardTabs()
        {
            var (leftWidth, rightWidth) = ConfigurationPageLayout.SplitHeaderWidths(
                planSection.ClientSize.Width);
            ConfigurationChangesTabButton.Bounds = new Rectangle(0, 0, leftWidth, 44);
            ConfigurationTemplateButton.Bounds = new Rectangle(leftWidth, 0, rightWidth, 44);
        }
        _showConfigurationChanges = () => SelectConfigurationCardTab(ConfigurationCardTab.Changes);
        ConfigurationChangesTabButton.Click += (_, _) => _showConfigurationChanges();
        ConfigurationTemplateButton.Click += (_, _) =>
            SelectConfigurationCardTab(ConfigurationCardTab.Templates);
        planSection.SizeChanged += (_, _) => LayoutConfigurationCardTabs();
        LayoutConfigurationCardTabs();
        _showConfigurationChanges();

        body.Controls.Add(editorViewport, 0, 0);
        body.Controls.Add(planSection, 1, 0);
        page.Controls.Add(body, 0, 1);
        return page;
    }

    private Control BuildConnectionPage()
    {
        ConnectionIdentityLabel = UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.MutedText,
            Text = UiText.Get("App.MainForm_Designer.TestIdentityConfigurationNotCompleted"),
            AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleRight
        }, "Text", () => UiText.Get("App.MainForm_Designer.TestIdentityConfigurationNotCompleted"));
        HostTextBox = InputTextBox();
        PortTextBox = InputTextBox();
        PortTextBox.Text = "135";
        PortTextBox.MaxLength = 5;
        UiBindings.Bind(PortTextBox, "AccessibleName", () => UiText.Get("App.Connection.Port"));
        UiBindings.Bind(PortTextBox, "AccessibleDescription", () => UiText.Get("App.Connection.PortHint"));
        var portTip = new ThemedToolTip(components!);
        UiBindings.BindAction(PortTextBox, "PortToolTip", () =>
            portTip.SetToolTip(PortTextBox, UiText.Get("App.Connection.PortHint")));
        ProgIdTextBox = new DiscoveryComboBox
        {
            Name = "ProgIdTextBox",
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            // The composite owns its editor inset. Let the icon surfaces fill
            // the shell interior so hover never becomes a short center strip.
            Margin = new Padding(9, 0, 0, 0),
            MaxDropDownItems = 12,
            Height = UiTheme.InputHeight - 2,
            Width = 320
        };
        ProgIdTextBox.AttachToolTips(new ThemedToolTip(components!));
        ClsidTextBox = InputTextBox();
        SetExamplePlaceholder(HostTextBox, () => UiText.Get("App.MainForm_Designer.EGOrOPCSERVER"));
        SetTabDefault(PortTextBox, PortTextBox.Text);
        SetTabDefault(ProgIdTextBox.Editor, "Matrikon.OPC.Simulation.1");
        SetExamplePlaceholder(ClsidTextBox, () => UiText.Get("App.MainForm_Designer.EG"));
        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty,
            ColumnCount = 1, RowCount = 3
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        fields.Controls.Add(ToolFieldRow(
            (ToolField(() => UiText.Get("App.MainForm_Designer.Host"), HostTextBox), 50, false),
            (ToolField(() => UiText.Get("App.Connection.Port"), PortTextBox), 50, false)), 0, 0);
        fields.Controls.Add(ToolFieldRow(
            (ToolField(() => "ProgID", ProgIdTextBox), 50, false),
            (ToolField(() => UiText.Get("App.MainForm_Designer.CLSIDOptional"), ClsidTextBox), 50, false)), 0, 2);
        var serverSection = ToolCard(() => UiText.Get("App.MainForm_Designer.RemoteOPCDAServer"),
            () => string.Empty, fields, titleGlyph: AppIcon.Server);
        ConnectionIdentityLabel.BackColor = UiTheme.Surface;
        ConnectionIdentityLabel.Font = UiTheme.BodyFont();
        var serverLayout = serverSection.Controls.OfType<TableLayoutPanel>().Single();
        serverLayout.ColumnCount = 2;
        serverLayout.ColumnStyles[0] = new ColumnStyle(SizeType.Absolute, 200);
        serverLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        serverLayout.Controls.Add(ConnectionIdentityLabel, 1, 0);
        serverLayout.SetColumnSpan(serverLayout.GetControlFromPosition(0, 1)!, 2);
        serverLayout.SetColumnSpan(fields, 2);

        ConnectionLogTextBox = new ConnectionDetailsBox("ConnectionGuidanceTextBox");
        var summary = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Surface };
        _connectionDetails = BuildConnectionSummary();
        summary.Controls.Add(_connectionDetails);
        summary.Controls.Add(_connectionProgress);

        TestConnectionButton.AutoSize = false;
        TestConnectionButton.Size = new Size(136, 36);
        var headerActions = ActionRow(TestConnectionButton);
        headerActions.Margin = new Padding(0, 0, 16, 0);
        headerActions.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        var header = CreateWorkbenchHeader(() => UiText.Get("App.MainForm_Designer.OPCDAConnectionTest"),
            null, headerActions);
        var page = PageLayout(header, 2);
        page.RowStyles[0].Height = ConfigurationPageLayout.HeaderHeight;
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var workspace = new TableLayoutPanel
        {
            BackColor = UiTheme.Window, ColumnCount = 1, RowCount = 2,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 0)
        };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 255F));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var serverRow = new TableLayoutPanel
        {
            BackColor = UiTheme.Window, ColumnCount = 2, RowCount = 1,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty
        };
        serverRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        serverRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 484F));
        serverRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        serverSection.Margin = new Padding(0, 0, 16, 16);
        var summarySection = Section(() => UiText.Get("App.Connection.Summary"), summary);
        summarySection.Margin = new Padding(0, 0, 0, 16);
        serverRow.Controls.Add(serverSection, 0, 0);
        serverRow.Controls.Add(summarySection, 1, 0);
        workspace.Controls.Add(serverRow, 0, 0);
        workspace.Controls.Add(BuildConnectionResults(), 0, 1);
        page.Controls.Add(workspace, 0, 1);
        return page;
    }

    private Control BuildConnectionSummary()
    {
        var status = ConnectionSummaryValue("ConnectionSummaryStatus", UiTheme.MutedText);
        var host = ConnectionSummaryValue("ConnectionSummaryHost");
        var progId = ConnectionSummaryValue("ConnectionSummaryProgId");
        var nodes = ConnectionSummaryValue("ConnectionSummaryNodes");
        var accessible = ConnectionSummaryValue("ConnectionSummaryAccessible");
        var elapsed = ConnectionSummaryValue("ConnectionSummaryElapsed");
        var values = new[] { status, host, progId, nodes, accessible, elapsed };
        var keys = new[]
        {
            "App.Connection.ConnectionStatus", "App.MainForm_Designer.Host", "ProgID",
            "App.Connection.LoadedNodes", "App.Connection.Accessible", "App.Connection.Elapsed"
        };
        var banner = new Label
        {
            Name = "ConnectionSummaryBanner", Dock = DockStyle.Fill, BackColor = UiTheme.SurfaceRaised,
            ForeColor = UiTheme.MutedText, Font = UiTheme.BodyFont(strong: true),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0), Margin = Padding.Empty
        };
        var table = new TableLayoutPanel
        {
            Name = "ConnectionSummary",
            BackColor = UiTheme.Surface, ColumnCount = 2, Dock = DockStyle.Fill,
            Margin = Padding.Empty, RowCount = 7
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        table.Controls.Add(banner, 0, 0);
        table.SetColumnSpan(banner, 2);
        for (var row = 0; row < 6; row++)
        {
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 16.666F));
            var key = keys[row];
            table.Controls.Add(UiBindings.Bind(new Label
            {
                Dock = DockStyle.Fill, ForeColor = UiTheme.MutedText, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft
            }, "Text", () => key == "ProgID" ? "ProgID" : UiText.Get(key)), 0, row + 1);
            table.Controls.Add(values[row], 1, row + 1);
        }
        var details = new ThemedToolTip(components!);
        var statusLabel = table.GetControlFromPosition(0, 1)!;
        void ShowConnectionStatus(bool visible)
        {
            statusLabel.Visible = status.Visible = visible;
            table.RowStyles[1].Height = visible ? table.RowStyles[2].Height : 0;
        }
        void Empty()
        {
            details.SetToolTip(banner, null);
            foreach (var value in values) value.Text = "—";
            status.Text = UiText.Get("App.Connection.NotTested");
            status.ForeColor = UiTheme.MutedText;
            banner.Text = UiText.Get("App.Connection.NotTested");
            banner.BackColor = UiTheme.SurfaceRaised;
            banner.ForeColor = UiTheme.MutedText;
            ShowConnectionStatus(false);
        }
        void Render()
        {
            if (_currentConnection is { CancelledAfter: { } duration } cancelled)
            {
                Empty();
                banner.Text = UiText.Get("App.Progress.Cancelled");
                host.Text = cancelled.Host + ":" + cancelled.Port;
                progId.Text = string.IsNullOrWhiteSpace(cancelled.ProgId) ? "—" : cancelled.ProgId;
                elapsed.Text = UiText.Get("App.Progress.Seconds", duration.TotalSeconds.ToString("F1"));
                return;
            }
            if (_connectionProbe is not { } result) { Empty(); return; }
            var browseError = _opcBrowseErrors.Values.FirstOrDefault();
            var readError = _opcReadErrors.Values.FirstOrDefault();
            var issue = browseError ?? readError;
            var healthy = result.Success && issue is null;
            status.Text = UiText.Get(result.Stage == ProbeStage.Timeout ? "App.Progress.Timeout" :
                result.Success ? "App.Connection.Succeeded" : "App.Connection.Failed");
            status.ForeColor = result.Success ? UiTheme.Success : UiTheme.Red;
            banner.Text = !result.Success || issue is null ? status.Text
                : UiText.Get(browseError is not null ? "App.Connection.BrowseFailed" : "App.Connection.ReadFailed");
            banner.BackColor = healthy ? UiTheme.SuccessSurface : UiTheme.RedSurface;
            banner.ForeColor = healthy ? UiTheme.Success : UiTheme.Red;
            details.SetToolTip(banner, result.Success && issue is not null ? UiText.Render(issue) : null);
            ShowConnectionStatus(result.Success && issue is not null);
            host.Text = HostTextBox.Text.Trim() + ":" + PortTextBox.Text.Trim();
            progId.Text = ProgIdTextBox.Text.Trim().Length == 0 ? "—" : ProgIdTextBox.Text.Trim();
            nodes.Text = result.Success && _opcRootLoaded ? _opcNodes.Count.ToString() : "—";
            accessible.Text = result.Stage == ProbeStage.Timeout ? "—"
                : !result.Success ? UiText.Get("App.Connection.Unavailable")
                : issue is not null ? banner.Text
                : _opcRootLoaded ? UiText.Get("App.Connection.Normal") : "—";
            accessible.ForeColor = healthy ? UiTheme.Success : UiTheme.Red;
            elapsed.Text = result.Elapsed.TotalSeconds < 1 ? $"{result.Elapsed.TotalMilliseconds:F0} ms"
                : UiText.Get("App.Progress.Seconds", result.Elapsed.TotalSeconds.ToString("F1"));
        }
        _connectionSummaryRender = Render;
        UiBindings.BindAction(table, "ConnectionSummaryLanguage", Render);
        Render();
        return table;
    }

    private static TextBox ConnectionSummaryValue(string name, Color? color = null) => new()
    {
        Name = name, BackColor = UiTheme.Surface, BorderStyle = BorderStyle.None,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Font = UiTheme.GridFont(strong: true), ForeColor = color ?? UiTheme.Text,
        Margin = Padding.Empty, ReadOnly = true, TabStop = false
    };

    internal static TableLayoutPanel PageLayout(Control header, int rowCount)
    {
        var layout = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 14, 0, 0),
            RowCount = rowCount
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
        layout.Controls.Add(header, 0, 0);
        return layout;
    }

    private static Control CreateHeader(Control subtitle, Control? actions = null)
    {
        var header = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = actions is null ? 1 : 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 6, actions is null ? 0 : 16, 10),
            RowCount = 1
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        var actionSize = actions?.GetPreferredSize(new Size(int.MaxValue, 80)) ?? Size.Empty;
        var actionRightInset = actions?.Margin.Right ?? 0;
        if (actions is not null)
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,
                Math.Max(actions.MinimumSize.Width, actionSize.Width) + actionRightInset));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        header.Controls.Add(subtitle, 0, 0);
        if (actions is not null)
        {
            actions.Margin = new Padding(actions.Margin.Left, 8, actions.Margin.Right, 0);
            header.Controls.Add(actions, 1, 0);
        }
        return header;
    }

    internal static Control CreateWorkbenchHeader(Func<string> title, Control? subtitle, Control? actions = null)
    {
        var header = new TableLayoutPanel
        {
            BackColor = UiTheme.Window, ColumnCount = actions is null ? 1 : 2,
            RowCount = subtitle is null ? 1 : 2, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(0, subtitle is null ? 20 : 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        var actionSize = actions?.GetPreferredSize(new Size(int.MaxValue, 80)) ?? Size.Empty;
        var actionRightInset = actions?.Margin.Right ?? 0;
        if (actions is not null)
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,
                Math.Max(actions.MinimumSize.Width, actionSize.Width) + actionRightInset));
        if (subtitle is not null) header.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        header.Controls.Add(UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Font = UiTheme.CreateFont(19F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = UiTheme.Text, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft,
            Text = title()
        }, nameof(Label.Text), title), 0, 0);
        if (subtitle is not null)
        {
            subtitle.Dock = DockStyle.Fill;
            subtitle.Margin = Padding.Empty;
            header.Controls.Add(subtitle, 0, 1);
        }
        if (actions is not null)
        {
            var actionHost = new Panel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Window
            };
            actions.Dock = DockStyle.None;
            actions.Anchor = AnchorStyles.None;
            actions.Margin = Padding.Empty;
            var width = Math.Max(actions.MinimumSize.Width, actionSize.Width);
            var height = Math.Max(actions.MinimumSize.Height, actionSize.Height);
            actionHost.Layout += (_, _) => actions.SetBounds(
                Math.Max(0, actionHost.ClientSize.Width - width - actionRightInset),
                ConfigurationPageLayout.ActionTop(actionHost.ClientSize.Height, height), width, height);
            actionHost.Controls.Add(actions);
            header.Controls.Add(actionHost, 1, 0);
            header.SetRowSpan(actionHost, header.RowCount);
        }
        return header;
    }

    private static FlowLayoutPanel ActionRow(params Button[] buttons)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            BackColor = UiTheme.Window,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty,
            WrapContents = false
        };
        panel.Controls.AddRange(buttons);
        return panel;
    }

    internal static ThemedPanel Section(
        Func<string> title,
        Control content,
        Func<string>? caption = null,
        bool showIcon = true,
        AppIcon? icon = null)
    {
        var titleHeight = caption is null ? 44 : 58;
        var section = new ThemedPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(16, titleHeight, 16, 16)
        };
        var titleLabel = new Label
        {
            Name = "SectionTitleLabel",
            AutoSize = true,
            Font = UiTheme.SectionTitleFont(),
            ForeColor = UiTheme.Text,
            Location = new Point(showIcon ? 48 : 16, 12),
            Text = title(),
            TextAlign = ContentAlignment.TopLeft
        };
        section.Controls.Add(content);
        section.Controls.Add(titleLabel);
        AppIconControl? titleIcon = null;
        if (showIcon)
        {
            titleIcon = new AppIconControl(icon ?? SectionGlyph(title()), UiTheme.Accent, 21)
            {
                Location = new Point(16, 10), Size = new Size(24, 26)
            };
            section.Controls.Add(titleIcon);
            titleIcon.BringToFront();
        }
        UiBindings.Bind(titleLabel, "Text", title);
        titleLabel.BringToFront();
        if (caption is not null)
        {
            var captionLabel = SectionCaption(caption);
            section.Controls.Add(captionLabel);
            void FitHeader()
            {
                var width = Math.Max(40, section.ClientSize.Width - section.Padding.Horizontal);
                titleLabel.MaximumSize = new Size(width, 0);
                captionLabel.MaximumSize = new Size(width, 0);
                var captionTop = 12 + titleLabel.Height + 4;
                section.Padding = new Padding(14, captionTop + captionLabel.Height + 8, 14, 14);
                // Updating padding moves anchored controls; reset absolute header positions last.
                titleLabel.Location = new Point(showIcon ? 48 : 16, 12);
                captionLabel.Location = new Point(showIcon ? 48 : 16, captionTop);
            }
            section.SizeChanged += (_, _) => FitHeader();
            titleLabel.TextChanged += (_, _) => FitHeader();
            captionLabel.TextChanged += (_, _) => FitHeader();
            captionLabel.BringToFront();
            titleLabel.BringToFront();
        }
        content.Dock = DockStyle.Fill;
        return section;
    }

    private static Label SectionCaption(Func<string> caption) => UiBindings.Bind(new Label
    {
        AutoSize = true, Font = UiTheme.BodyFont(), ForeColor = UiTheme.FaintText,
        Location = new Point(14, 35), TextAlign = ContentAlignment.TopLeft
    }, "Text", caption);

    private static ThemedPanel StepSection(int step, AppIcon glyph, Func<string> title, Control content, Label captionLabel)
    {
        // Step captions share the title row. Only normal sections need the two-line header layout.
        var section = Section(title, content, showIcon: false);
        section.Padding = new Padding(16, 46, 16, 14);
        var titleLabel = (Label)section.Controls["SectionTitleLabel"]!;
        titleLabel.Location = new Point(84, 12);
        section.Controls.Add(captionLabel);
        void AlignCaption() => captionLabel.Location = new Point(titleLabel.Right + 12, 14);
        titleLabel.SizeChanged += (_, _) => AlignCaption();
        AlignCaption();
        captionLabel.BringToFront();
        var icon = new AppIconControl(glyph, UiTheme.Accent, 17)
        {
            Location = new Point(54, 11), Size = new Size(22, 24)
        };
        var badge = new StepBadge(step) { Location = new Point(16, 8), Size = new Size(32, 32) };
        section.Controls.Add(icon);
        section.Controls.Add(badge);
        icon.BringToFront();
        badge.BringToFront();
        return section;
    }

    private static AppIcon SectionGlyph(string title)
    {
        if (title == UiText.Get("App.Inspection.Conclusion")) return AppIcon.Check;
        if (title == UiText.Get("App.Connection.Summary")) return AppIcon.Check;
        if (title == UiText.Get("App.Connection.Log")) return AppIcon.Document;
        if (title == UiText.Get("App.Network.Connection")) return AppIcon.Link;
        if (title == UiText.Get("App.Network.LocalPortRule")) return AppIcon.Shield;
        if (title == UiText.Get("App.Network.Results")) return AppIcon.Document;
        if (title == UiText.Get("App.MainForm_Designer.RemoteOPCDAServer")) return AppIcon.Server;
        if (title == UiText.Get("App.MainForm_Designer.DCOMRolePermissions")) return AppIcon.Users;
        return AppIcon.Document;
    }

    private static TabPage Page(Func<string> text) => UiBindings.Bind(new TabPage(text())
    {
        BackColor = UiTheme.Window,
        ForeColor = UiTheme.Text,
        Padding = Padding.Empty,
        UseVisualStyleBackColor = false
    }, "Text", text);

    internal static TextBox InputTextBox()
    {
        var textBox = new TextBox
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AutoSize = false,
            Height = 22,
            Margin = new Padding(10, 3, 8, 0)
        };
        UiTheme.StyleTextBox(textBox);
        return textBox;
    }

    internal static TableLayoutPanel InputShell(Control input, Control? trailing = null)
    {
        var shell = new InputShellPanel
        {
            BackColor = UiTheme.Input,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.None,
            ColumnCount = trailing is null ? 1 : 2,
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Height = UiTheme.InputHeight,
            Margin = new Padding(3, 2, 3, 2),
            RowCount = 1
        };
        if (input is DiscoveryComboBox)
            shell.Padding = new Padding(1);
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        if (trailing is not null) shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36F));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        shell.Controls.Add(input, 0, 0);
        if (trailing is not null) shell.Controls.Add(trailing, 1, 0);
        return shell;
    }

    private static TextBox LogTextBox(bool wordWrap = false)
    {
        var textBox = new TextBox
        {
            BackColor = UiTheme.Input,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.MutedText,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = wordWrap
        };
        UiTheme.StyleTextBox(textBox, logOutput: true);
        return textBox;
    }

    private static Label FieldLabel(Func<string> text) => UiBindings.Bind(new Label
    {
        Anchor = AnchorStyles.Left,
        AutoSize = true,
        ForeColor = UiTheme.MutedText,
        Margin = new Padding(6, 8, 4, 6),
        Text = text()
    }, "Text", text);

    private static DataGridViewCheckBoxColumn CheckColumn(string name, Func<string> text) => UiBindings.Bind(UiBindings.Bind(new ThemedCheckBoxColumn
    {
        Name = name,
        HeaderText = text(),
        ToolTipText = UiText.Get("App.MainForm_Designer.ClickToSelectOrClearAllApplicable"),
        FalseValue = false,
        TrueValue = true,
        FillWeight = 55
    }, "HeaderText", text), "ToolTipText", () => UiText.Get("App.MainForm_Designer.ClickToSelectOrClearAllApplicable"));

    private static void PaintProtocolAvailabilityBadge(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (sender is not DataGridView grid
            || e.RowIndex < 0
            || e.ColumnIndex < 0
            || grid.Columns[e.ColumnIndex].Name != "ProtocolCurrent"
            || e.Graphics is null
            || !string.Equals(Convert.ToString(e.FormattedValue), UiText.Get("App.MainForm.Available"), StringComparison.Ordinal))
        {
            return;
        }

        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        using var font = UiTheme.GridFont();
        var text = Convert.ToString(e.FormattedValue) ?? string.Empty;
        var measured = TextRenderer.MeasureText(text, font, Size.Empty,
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var verticalPadding = (int)Math.Ceiling(2 * grid.DeviceDpi / 96d) * 2;
        var badgeHeight = Math.Min(e.CellBounds.Height - 8, Math.Max(18, measured.Height + verticalPadding));
        var badgeWidth = Math.Min(e.CellBounds.Width - 10, measured.Width + 16);
        var badge = new Rectangle(
            e.CellBounds.Left + (e.CellBounds.Width - badgeWidth) / 2,
            e.CellBounds.Top + (e.CellBounds.Height - badgeHeight) / 2,
            badgeWidth, badgeHeight);
        var graphicsState = e.Graphics.Save();
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var background = new SolidBrush(UiTheme.BlueDark);
        using var path = ThemedButton.CreateRoundedPath(badge, 4);
        e.Graphics.FillPath(background, path);
        TextRenderer.DrawText(e.Graphics, text, font, badge, UiTheme.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        e.Graphics.Restore(graphicsState);
        e.Handled = true;
    }

    internal static Button ActionButton(Func<string> text, bool primary = false, bool destructive = false)
    {
        var button = UiBindings.Bind(new ThemedButton { Text = text(), Margin = new Padding(4, 2, 0, 2) }, "Text", text);
        UiTheme.StyleButton(button, primary, destructive);
        return button;
    }

    private Control BuildConfigurationTemplateContent()
    {
        var content = new TableLayoutPanel
        {
            Name = "ConfigurationTemplateContent", Dock = DockStyle.Fill, Visible = false,
            BackColor = UiTheme.Surface, Margin = Padding.Empty, Padding = new Padding(0, 16, 0, 0),
            ColumnCount = 1, RowCount = 4, AutoScroll = true
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var import = TemplateCard(AppIcon.Import, ImportConfigurationButton,
            () => UiText.Get("App.Template.ImportHeading"), () => UiText.Get("App.Template.ImportHint"));
        var export = TemplateCard(AppIcon.Export, ExportConfigurationButton,
            () => UiText.Get("App.Template.ExportHeading"), () => UiText.Get("App.Template.ExportHint"));
        content.Controls.Add(import, 0, 0);
        content.Controls.Add(export, 0, 1);
        _includeTemplatePassword = UiBindings.Bind(new CheckBox
        {
            Name = "IncludeTemplatePassword", AutoSize = true, Dock = DockStyle.Top,
            Font = UiTheme.BodyFont(), ForeColor = UiTheme.Text, Margin = Padding.Empty
        }, "Text", () => UiText.Get("App.Template.IncludePassword"));
        content.Controls.Add(_includeTemplatePassword, 0, 2);

        var note = new Label
        {
            Name = "TemplateCredentialNote", AutoSize = true, Dock = DockStyle.Top,
            Font = UiTheme.CreateFont(UiTheme.BodyFontSize, FontStyle.Regular),
            Margin = new Padding(0, 4, 0, 0)
        };
        void UpdateNote()
        {
            note.ForeColor = _includeTemplatePassword.Checked ? UiTheme.Red : UiTheme.MutedText;
            note.Text = UiText.Get(_includeTemplatePassword.Checked
                ? "App.Template.PasswordWarning" : "App.Template.CredentialNote");
        }
        _includeTemplatePassword.CheckedChanged += (_, _) => UpdateNote();
        UiBindings.BindAction(note, "Text", UpdateNote);
        content.Controls.Add(note, 0, 3);
        return content;
    }

    private static ThemedPanel TemplateCard(AppIcon icon, Button action, Func<string> heading, Func<string> description)
    {
        var card = new ThemedPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            Padding = new Padding(16), Margin = new Padding(0, 0, 0, 14),
            BackColor = UiTheme.NavigationSelected
        };
        var body = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            BackColor = card.BackColor, Margin = Padding.Empty, ColumnCount = 2, RowCount = 3
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        body.Controls.Add(new AppIconControl(icon, UiTheme.Accent, 22)
        {
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), TabStop = false
        }, 0, 0);
        body.Controls.Add(UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.CreateFont(11.5F), ForeColor = UiTheme.Text
        }, "Text", heading), 1, 0);
        var hint = new RichTextBox
        {
            Name = $"Template{icon}Hint", Dock = DockStyle.Top, Margin = new Padding(0, 8, 0, 12),
            ReadOnly = true, DetectUrls = false, TabStop = false, BorderStyle = BorderStyle.None,
            ScrollBars = RichTextBoxScrollBars.None, WordWrap = true,
            BackColor = card.BackColor, ForeColor = UiTheme.MutedText,
            Font = UiTheme.CreateFont(9.75F, FontStyle.Regular)
        };
        hint.ContentsResized += (_, e) => hint.Height = e.NewRectangle.Height;
        UiBindings.Bind(hint, "Text", description);
        UiBindings.Bind(action, "AccessibleDescription", description);
        body.Controls.Add(hint, 0, 1);
        body.SetColumnSpan(hint, 2);
        action.AutoSize = false;
        action.Dock = DockStyle.Fill;
        action.Margin = Padding.Empty;
        body.Controls.Add(action, 0, 2);
        body.SetColumnSpan(action, 2);
        card.Controls.Add(body);
        return card;
    }

    private static Button ConfigurationCardTabButton(
        Func<string> text,
        ThemedButtonIcon icon)
    {
        var button = UiBindings.Bind(new ThemedButton
        {
            AutoSize = false,
            Font = UiTheme.SectionTitleFont(),
            Icon = icon,
            Kind = ThemedButtonKind.Header,
            Margin = Padding.Empty,
            MinimumSize = Size.Empty,
            Padding = Padding.Empty,
            TabStop = true,
            Text = text()
        }, "Text", text);
        return button;
    }

    private static void ConfigureNonSortableColumns(DataGridView grid)
    {
        foreach (DataGridViewColumn column in grid.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }
    }

    private void UpdateNavigationState()
    {
        InspectionNavigationButton.Selected = MainTabs.SelectedIndex == 0;
        ConfigurationNavigationButton.Selected = MainTabs.SelectedIndex == 1;
        ConnectionNavigationButton.Selected = MainTabs.SelectedIndex == 2;
        NetworkNavigationButton.Selected = MainTabs.SelectedIndex == 3;
        MonitoringNavigationButton.Selected = MainTabs.SelectedIndex == 4;
        UpdateLogLayout();
    }
}
