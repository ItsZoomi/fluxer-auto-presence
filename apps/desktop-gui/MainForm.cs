using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace FluxerRpcManager;

internal sealed class MainForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly System.Windows.Forms.Timer _pollTimer;

    // Header badges
    private Label _lblDetBadge = null!;
    private Label _lblRpcBadge = null!;

    // Dashboard controls
    private Label _lblFluxerOpen = null!;
    private Label _lblSavedStatus = null!;
    private ListBox _lstActivities = null!;
    private Label _lblInstallBanner = null!;
    private Button _btnInstallQuick = null!;

    // Account & Setup controls
    private TextBox _txtToken = null!;
    private Label _lblTokenStatus = null!;
    private CheckBox _chkRestoreExit = null!;
    private CheckBox _chkRestoreFluxerClose = null!;
    private CheckBox _chkAutostart = null!;
    private CheckBox _chkDesktopShortcut = null!;
    private ComboBox _cmbIdleStatus = null!;
    private TextBox _txtIdleText = null!;
    private TextBox _txtIdleEmoji = null!;

    // Privacy & Games controls
    private CheckBox _chkHideRobloxGame = null!;
    private CheckBox _chkHideSteamGame = null!;
    private CheckBox _chkShowRobloxUsername = null!;
    private TextBox _txtRobloxUsername = null!;
    private TextBox _txtGameUsername = null!;
    private Label _lblPrivacyPreview = null!;

    // Emoji Bot & Overrides controls
    private TextBox _txtBotUrl = null!;
    private TextBox _txtBotSecret = null!;
    private Label _lblBotStatus = null!;
    private TextBox _txtGuildId = null!;
    private TextBox _txtExtraGames = null!;
    private TextBox _txtIgnoreApps = null!;
    private TextBox _txtSteamRoots = null!;

    // Logs controls
    private TextBox _txtLogView = null!;
    private ComboBox _cmbLogSelect = null!;

    private TabControl _tabs = null!;

    public MainForm()
    {
        Text = "Fluxer Auto Presence — by ItsZoomi";
        Size = new Size(780, 620);
        MinimumSize = new Size(740, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.BodyFont;

        BuildHeader();
        BuildTabs();
        LoadValuesIntoUi();

        // If launched from an extracted release package and not installed yet, start on Setup tab
        if (ConfigStore.HasBundledInstallerPayloads() && !ConfigStore.IsInstalled)
        {
            _tabs.SelectedIndex = 1;
        }

        _pollTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _pollTimer.Tick += (_, _) => RefreshLiveState();
        _pollTimer.Start();
        RefreshLiveState();
    }

    private void BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 68,
            BackColor = Theme.Surface,
            Padding = new Padding(18, 10, 18, 10),
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var title = Theme.CreateLabel("Fluxer Auto Presence", Theme.TitleFont, Theme.TextPrimary);
        title.Location = new Point(18, 10);

        var credit = Theme.CreateLabel("Created by ItsZoomi  •  Windows 10/11 Edition", Theme.SmallFont, Theme.AccentHover);
        credit.Location = new Point(20, 40);

        _lblDetBadge = new Label
        {
            Text = "Detector: ...",
            AutoSize = true,
            Font = Theme.SmallFont,
            ForeColor = Color.White,
            BackColor = Theme.SurfaceAlt,
            Padding = new Padding(8, 4, 8, 4),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(470, 20),
        };

        _lblRpcBadge = new Label
        {
            Text = "RPC: ...",
            AutoSize = true,
            Font = Theme.SmallFont,
            ForeColor = Color.White,
            BackColor = Theme.SurfaceAlt,
            Padding = new Padding(8, 4, 8, 4),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(605, 20),
        };

        header.Controls.AddRange(new Control[] { title, credit, _lblDetBadge, _lblRpcBadge });
        Controls.Add(header);
    }

    private void BuildTabs()
    {
        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyFont,
            Padding = new Point(14, 6),
        };

        var tabDash = new TabPage("Dashboard") { BackColor = Theme.Bg };
        var tabSetup = new TabPage("Setup & Account") { BackColor = Theme.Bg };
        var tabPrivacy = new TabPage("Privacy & Games") { BackColor = Theme.Bg };
        var tabBot = new TabPage("Emoji Bot & Overrides") { BackColor = Theme.Bg };
        var tabLogs = new TabPage("Logs & Uninstall") { BackColor = Theme.Bg };

        BuildDashboardTab(tabDash);
        BuildSetupTab(tabSetup);
        BuildPrivacyTab(tabPrivacy);
        BuildBotTab(tabBot);
        BuildLogsTab(tabLogs);

        _tabs.TabPages.AddRange(new[] { tabDash, tabSetup, tabPrivacy, tabBot, tabLogs });

        var container = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 12), BackColor = Theme.Bg };
        container.Controls.Add(_tabs);
        Controls.Add(container);
        container.BringToFront();
    }

    private void BuildDashboardTab(TabPage page)
    {
        var cardCtrl = Theme.CreateCard(14, 14, 700, 110);
        var lblCtrl = Theme.CreateLabel("Controls", Theme.HeadingFont);
        lblCtrl.Location = new Point(14, 10);

        var btnStart = Theme.CreateButton("Start All", Theme.Success, 125);
        btnStart.Location = new Point(14, 42);
        btnStart.Click += async (_, _) =>
        {
            if (!ConfigStore.IsInstalled)
            {
                MessageBox.Show("Fluxer RPC is not installed yet. Go to 'Setup & Account' and click Install.", "Not Installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            await ConfigStore.StartAllAsync();
            RefreshLiveState();
        };

        var btnStop = Theme.CreateButton("Stop & Restore Status", Theme.Warning, 185);
        btnStop.Location = new Point(150, 42);
        btnStop.Click += async (_, _) =>
        {
            await ConfigStore.StopAllGracefullyAsync();
            RefreshLiveState();
        };

        var btnRestart = Theme.CreateButton("Restart All", Theme.Accent, 130);
        btnRestart.Location = new Point(346, 42);
        btnRestart.Click += async (_, _) =>
        {
            await ConfigStore.StopAllGracefullyAsync();
            await ConfigStore.StartAllAsync();
            RefreshLiveState();
        };

        _btnInstallQuick = Theme.CreateButton("Install / Update", Theme.Accent, 155);
        _btnInstallQuick.Location = new Point(488, 42);
        _btnInstallQuick.Visible = ConfigStore.HasBundledInstallerPayloads();
        _btnInstallQuick.Click += (_, _) => _tabs.SelectedIndex = 1;

        _lblInstallBanner = Theme.CreateLabel("", Theme.SmallFont, Theme.TextMuted);
        _lblInstallBanner.Location = new Point(14, 84);

        cardCtrl.Controls.AddRange(new Control[] { lblCtrl, btnStart, btnStop, btnRestart, _btnInstallQuick, _lblInstallBanner });

        var cardLive = Theme.CreateCard(14, 138, 700, 315);
        var lblLive = Theme.CreateLabel("Live Presence Monitor", Theme.HeadingFont);
        lblLive.Location = new Point(14, 12);

        _lblFluxerOpen = Theme.CreateLabel("Fluxer App / Tab: Checking...", Theme.BodyFont, Theme.TextMuted);
        _lblFluxerOpen.Location = new Point(14, 42);

        _lblSavedStatus = Theme.CreateLabel("Saved Pre-RPC Status: (none)", Theme.BodyFont, Theme.TextMuted);
        _lblSavedStatus.Location = new Point(14, 68);

        var lblAct = Theme.CreateLabel("Currently Detected Activities:", Theme.SmallFont, Theme.TextMuted);
        lblAct.Location = new Point(14, 102);

        _lstActivities = new ListBox
        {
            Location = new Point(14, 124),
            Size = new Size(670, 172),
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.MonoFont,
        };

        cardLive.Controls.AddRange(new Control[] { lblLive, _lblFluxerOpen, _lblSavedStatus, lblAct, _lstActivities });

        var footer = Theme.CreateLabel("Fluxer Auto Presence by ItsZoomi — Open Source on GitHub", Theme.SmallFont, Theme.TextMuted);
        footer.Location = new Point(16, 462);

        page.Controls.AddRange(new Control[] { cardCtrl, cardLive, footer });
    }

    private void BuildSetupTab(TabPage page)
    {
        var cardGuide = Theme.CreateCard(14, 12, 700, 138);
        var lblGuideTitle = Theme.CreateLabel("Step-by-Step: How to Get Your Fluxer Token", Theme.HeadingFont, Theme.AccentHover);
        lblGuideTitle.Location = new Point(14, 10);

        var lblSteps = Theme.CreateLabel(
            "1. Click 'Open fluxer.com' below and make sure you are logged in.\n" +
            "2. Press F12 (or Ctrl + Shift + I) to open Developer Tools.\n" +
            "3. Open Application -> Local Storage -> https://fluxer.com  (Firefox/Zen: Storage tab).\n" +
            "4. Find the 'token' key (starts with flx_...), copy its value, and paste it below.",
            Theme.SmallFont, Theme.TextMuted);
        lblSteps.Location = new Point(14, 36);

        var btnOpenFluxer = Theme.CreateButton("Open fluxer.com", Theme.Accent, 145, 28);
        btnOpenFluxer.Location = new Point(538, 10);
        btnOpenFluxer.Click += (_, _) => Process.Start(new ProcessStartInfo("https://fluxer.com") { UseShellExecute = true });

        cardGuide.Controls.AddRange(new Control[] { lblGuideTitle, lblSteps, btnOpenFluxer });

        var cardAccount = Theme.CreateCard(14, 160, 700, 255);
        var lblToken = Theme.CreateLabel("Fluxer Token (flx_...):", Theme.HeadingFont);
        lblToken.Location = new Point(14, 12);

        _txtToken = Theme.CreateTextBox(410);
        _txtToken.Location = new Point(14, 38);
        _txtToken.UseSystemPasswordChar = true;

        var btnToggleShow = Theme.CreateButton("Show", Theme.SurfaceAlt, 72, 28);
        btnToggleShow.Location = new Point(432, 36);
        btnToggleShow.Click += (_, _) =>
        {
            _txtToken.UseSystemPasswordChar = !_txtToken.UseSystemPasswordChar;
            btnToggleShow.Text = _txtToken.UseSystemPasswordChar ? "Show" : "Hide";
        };

        var btnVerify = Theme.CreateButton("Verify Token", Theme.Success, 130, 28);
        btnVerify.Location = new Point(512, 36);
        btnVerify.Click += async (_, _) => await VerifyTokenAsync();

        _lblTokenStatus = Theme.CreateLabel("", Theme.SmallFont, Theme.TextMuted);
        _lblTokenStatus.Location = new Point(14, 70);

        _chkRestoreExit = new CheckBox
        {
            Text = "Reset status to what it was before when closing RPC or shutting down PC",
            Location = new Point(14, 98),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };

        _chkRestoreFluxerClose = new CheckBox
        {
            Text = "Automatically reset status when Fluxer app / browser tab is closed",
            Location = new Point(14, 124),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };

        _chkAutostart = new CheckBox
        {
            Text = "Start Fluxer Auto Presence automatically with Windows",
            Location = new Point(14, 150),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };

        _chkDesktopShortcut = new CheckBox
        {
            Text = "Create Desktop shortcut for Fluxer RPC Manager",
            Location = new Point(14, 176),
            AutoSize = true,
            Checked = true,
            ForeColor = Theme.TextPrimary,
        };

        var lblIdle = Theme.CreateLabel("Idle Status:", Theme.BodyFont);
        lblIdle.Location = new Point(14, 212);

        _cmbIdleStatus = new ComboBox
        {
            Location = new Point(98, 209),
            Width = 105,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.TextPrimary,
        };
        _cmbIdleStatus.Items.AddRange(new object[] { "idle", "online", "dnd", "invisible" });

        var lblIdleText = Theme.CreateLabel("Idle Text:", Theme.BodyFont);
        lblIdleText.Location = new Point(220, 212);
        _txtIdleText = Theme.CreateTextBox(150);
        _txtIdleText.Location = new Point(290, 209);

        var lblIdleEmoji = Theme.CreateLabel("Emoji:", Theme.BodyFont);
        lblIdleEmoji.Location = new Point(458, 212);
        _txtIdleEmoji = Theme.CreateTextBox(70);
        _txtIdleEmoji.Location = new Point(512, 209);

        cardAccount.Controls.AddRange(new Control[]
        {
            lblToken, _txtToken, btnToggleShow, btnVerify, _lblTokenStatus,
            _chkRestoreExit, _chkRestoreFluxerClose, _chkAutostart, _chkDesktopShortcut,
            lblIdle, _cmbIdleStatus, lblIdleText, _txtIdleText, lblIdleEmoji, _txtIdleEmoji
        });

        var btnSaveInstall = Theme.CreateButton(
            ConfigStore.HasBundledInstallerPayloads() ? "Install / Save & Start" : "Save Settings & Restart",
            Theme.Accent, 230, 38);
        btnSaveInstall.Location = new Point(14, 428);
        btnSaveInstall.Click += async (_, _) => await SaveAndApplyAsync();

        var lblCredit = Theme.CreateLabel("Installer & GUI by ItsZoomi", Theme.SmallFont, Theme.TextMuted);
        lblCredit.Location = new Point(260, 440);

        page.Controls.AddRange(new Control[] { cardGuide, cardAccount, btnSaveInstall, lblCredit });
    }

    private void BuildPrivacyTab(TabPage page)
    {
        var cardHide = Theme.CreateCard(14, 14, 700, 145);
        var lblHideTitle = Theme.CreateLabel("Hide Specific Game Names (Privacy Mode)", Theme.HeadingFont, Theme.AccentHover);
        lblHideTitle.Location = new Point(14, 12);

        _chkHideRobloxGame = new CheckBox
        {
            Text = "Hide Roblox game name & icon — just show 'Playing Roblox'",
            Location = new Point(14, 44),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };
        _chkHideRobloxGame.CheckedChanged += (_, _) => UpdatePrivacyPreview();

        _chkHideSteamGame = new CheckBox
        {
            Text = "Hide Steam game name — just show 'Playing Steam'",
            Location = new Point(14, 74),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };
        _chkHideSteamGame.CheckedChanged += (_, _) => UpdatePrivacyPreview();

        _chkShowRobloxUsername = new CheckBox
        {
            Text = "Show Roblox username ('· as <username>') in Roblox status",
            Location = new Point(14, 104),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };
        _chkShowRobloxUsername.CheckedChanged += (_, _) => UpdatePrivacyPreview();

        cardHide.Controls.AddRange(new Control[] { lblHideTitle, _chkHideRobloxGame, _chkHideSteamGame, _chkShowRobloxUsername });

        var cardUsers = Theme.CreateCard(14, 172, 700, 155);
        var lblUserTitle = Theme.CreateLabel("Custom Game Usernames", Theme.HeadingFont);
        lblUserTitle.Location = new Point(14, 12);

        var lblGameUser = Theme.CreateLabel("Steam / PC Game Username (shown as 'Playing <Game> · as <username>', leave empty to hide):", Theme.SmallFont, Theme.TextMuted);
        lblGameUser.Location = new Point(14, 42);
        _txtGameUsername = Theme.CreateTextBox(340);
        _txtGameUsername.Location = new Point(14, 62);
        _txtGameUsername.TextChanged += (_, _) => UpdatePrivacyPreview();

        var lblRbxUser = Theme.CreateLabel("Roblox Username Override (leave empty to auto-detect your signed-in Roblox account):", Theme.SmallFont, Theme.TextMuted);
        lblRbxUser.Location = new Point(14, 98);
        _txtRobloxUsername = Theme.CreateTextBox(340);
        _txtRobloxUsername.Location = new Point(14, 118);
        _txtRobloxUsername.TextChanged += (_, _) => UpdatePrivacyPreview();

        cardUsers.Controls.AddRange(new Control[] { lblUserTitle, lblGameUser, _txtGameUsername, lblRbxUser, _txtRobloxUsername });

        var cardPreview = Theme.CreateCard(14, 340, 700, 74);
        var lblPrevTitle = Theme.CreateLabel("Status Preview", Theme.SmallFont, Theme.TextMuted);
        lblPrevTitle.Location = new Point(14, 10);
        _lblPrivacyPreview = Theme.CreateLabel("", Theme.MonoFont, Theme.Success);
        _lblPrivacyPreview.Location = new Point(14, 32);
        cardPreview.Controls.AddRange(new Control[] { lblPrevTitle, _lblPrivacyPreview });

        var btnSavePrivacy = Theme.CreateButton("Save Privacy & Username Settings", Theme.Accent, 260, 36);
        btnSavePrivacy.Location = new Point(14, 428);
        btnSavePrivacy.Click += async (_, _) => await SaveAndApplyAsync();

        page.Controls.AddRange(new Control[] { cardHide, cardUsers, cardPreview, btnSavePrivacy });
    }

    private void UpdatePrivacyPreview()
    {
        var rbxUser = string.IsNullOrWhiteSpace(_txtRobloxUsername.Text) ? "YourRobloxName" : _txtRobloxUsername.Text.Trim();
        var gameUser = _txtGameUsername.Text.Trim();

        string rbxLine;
        if (_chkHideRobloxGame.Checked)
        {
            rbxLine = _chkShowRobloxUsername.Checked ? $"Playing Roblox · as {rbxUser}" : "Playing Roblox";
        }
        else
        {
            rbxLine = _chkShowRobloxUsername.Checked
                ? $"Roblox · Skywars · 420 playing · as {rbxUser}"
                : "Roblox · Skywars · 420 playing";
        }

        var steamBase = _chkHideSteamGame.Checked ? "Playing Steam" : "Playing Counter-Strike 2";
        var steamLine = string.IsNullOrWhiteSpace(gameUser) ? steamBase : $"{steamBase} · as {gameUser}";

        _lblPrivacyPreview.Text = $"Roblox: {rbxLine}   |   Steam: {steamLine}";
    }

    private void BuildBotTab(TabPage page)
    {
        var cardBot = Theme.CreateCard(14, 12, 700, 175);
        var lblBotTitle = Theme.CreateLabel("Wispbyte Emoji Uploader Bot (Shared Game Icons)", Theme.HeadingFont, Theme.AccentHover);
        lblBotTitle.Location = new Point(14, 10);

        var lblUrl = Theme.CreateLabel("Emoji Bot URL (e.g. http://your-wispbyte-ip:port):", Theme.SmallFont, Theme.TextMuted);
        lblUrl.Location = new Point(14, 38);
        _txtBotUrl = Theme.CreateTextBox(480);
        _txtBotUrl.Location = new Point(14, 56);

        var btnTestBot = Theme.CreateButton("Test Bot", Theme.Success, 110, 28);
        btnTestBot.Location = new Point(504, 54);
        btnTestBot.Click += async (_, _) => await TestBotAsync();

        var lblSecret = Theme.CreateLabel("Emoji Bot API Key (optional):", Theme.SmallFont, Theme.TextMuted);
        lblSecret.Location = new Point(14, 92);
        _txtBotSecret = Theme.CreateTextBox(260);
        _txtBotSecret.Location = new Point(14, 110);

        var lblGuild = Theme.CreateLabel("Or Personal Fluxer Server ID (if not using Bot):", Theme.SmallFont, Theme.TextMuted);
        lblGuild.Location = new Point(300, 92);
        _txtGuildId = Theme.CreateTextBox(260);
        _txtGuildId.Location = new Point(300, 110);

        _lblBotStatus = Theme.CreateLabel("", Theme.SmallFont, Theme.TextMuted);
        _lblBotStatus.Location = new Point(14, 146);

        cardBot.Controls.AddRange(new Control[]
        {
            lblBotTitle, lblUrl, _txtBotUrl, btnTestBot,
            lblSecret, _txtBotSecret, lblGuild, _txtGuildId, _lblBotStatus
        });

        var cardOver = Theme.CreateCard(14, 198, 700, 215);
        var lblOverTitle = Theme.CreateLabel("Detector Overrides (detector.json)", Theme.HeadingFont);
        lblOverTitle.Location = new Point(14, 10);

        var l1 = Theme.CreateLabel("Extra Games (.exe names, one per line):", Theme.SmallFont, Theme.TextMuted);
        l1.Location = new Point(14, 38);
        _txtExtraGames = Theme.CreateTextBox(205, multiline: true, height: 140);
        _txtExtraGames.Location = new Point(14, 58);

        var l2 = Theme.CreateLabel("Ignored Apps (.exe names, one per line):", Theme.SmallFont, Theme.TextMuted);
        l2.Location = new Point(238, 38);
        _txtIgnoreApps = Theme.CreateTextBox(205, multiline: true, height: 140);
        _txtIgnoreApps.Location = new Point(238, 58);

        var l3 = Theme.CreateLabel("Extra Steam Library Folders:", Theme.SmallFont, Theme.TextMuted);
        l3.Location = new Point(462, 38);
        _txtSteamRoots = Theme.CreateTextBox(220, multiline: true, height: 140);
        _txtSteamRoots.Location = new Point(462, 58);

        cardOver.Controls.AddRange(new Control[] { lblOverTitle, l1, _txtExtraGames, l2, _txtIgnoreApps, l3, _txtSteamRoots });

        var btnSaveDet = Theme.CreateButton("Save Detector Settings & Restart", Theme.Accent, 260, 36);
        btnSaveDet.Location = new Point(14, 426);
        btnSaveDet.Click += async (_, _) => await SaveDetectorAsync();

        page.Controls.AddRange(new Control[] { cardBot, cardOver, btnSaveDet });
    }

    private void BuildLogsTab(TabPage page)
    {
        _cmbLogSelect = new ComboBox
        {
            Location = new Point(14, 14),
            Width = 180,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.TextPrimary,
        };
        _cmbLogSelect.Items.AddRange(new object[] { "fluxer.log", "detector.log" });
        _cmbLogSelect.SelectedIndex = 0;
        _cmbLogSelect.SelectedIndexChanged += (_, _) => RefreshLogViewer();

        var btnRefresh = Theme.CreateButton("Refresh Logs", Theme.SurfaceAlt, 120, 28);
        btnRefresh.Location = new Point(206, 12);
        btnRefresh.Click += (_, _) => RefreshLogViewer();

        var btnOpenFolder = Theme.CreateButton("Open Install Folder", Theme.Accent, 155, 28);
        btnOpenFolder.Location = new Point(338, 12);
        btnOpenFolder.Click += (_, _) =>
        {
            Directory.CreateDirectory(ConfigStore.InstallDir);
            Process.Start(new ProcessStartInfo("explorer.exe", ConfigStore.InstallDir) { UseShellExecute = true });
        };

        var btnUninstall = Theme.CreateButton("Uninstall", Theme.Danger, 110, 28);
        btnUninstall.Location = new Point(604, 12);
        btnUninstall.Click += async (_, _) =>
        {
            var res = MessageBox.Show(
                "Stop Fluxer Auto Presence, restore your previous status, and remove shortcuts/files?\n\nClick Yes to remove everything, or No to cancel.",
                "Uninstall Fluxer Auto Presence",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (res == DialogResult.Yes)
            {
                await ConfigStore.UninstallAsync(deleteConfig: true);
                MessageBox.Show("Fluxer Auto Presence has been uninstalled.", "Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshLiveState();
            }
        };

        _txtLogView = new TextBox
        {
            Location = new Point(14, 52),
            Size = new Size(700, 410),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            BackColor = Theme.Surface,
            ForeColor = Theme.TextPrimary,
            Font = Theme.MonoFont,
            BorderStyle = BorderStyle.FixedSingle,
        };

        page.Controls.AddRange(new Control[] { _cmbLogSelect, btnRefresh, btnOpenFolder, btnUninstall, _txtLogView });
    }

    private void LoadValuesIntoUi()
    {
        var env = ConfigStore.LoadEnv();
        _txtToken.Text = env.Token;
        _chkRestoreExit.Checked = env.RestoreStatusOnExit;
        _chkRestoreFluxerClose.Checked = env.RestoreOnFluxerClose;
        _chkAutostart.Checked = ConfigStore.IsInstalled ? ConfigStore.IsAutostartEnabled() : true;
        _cmbIdleStatus.SelectedItem = _cmbIdleStatus.Items.Contains(env.OfflineActivityStatus) ? env.OfflineActivityStatus : "idle";
        _txtIdleText.Text = env.DefaultStatusText;
        _txtIdleEmoji.Text = env.DefaultStatusEmoji;

        _chkHideRobloxGame.Checked = env.HideRobloxGame;
        _chkHideSteamGame.Checked = env.HideSteamGame;
        _chkShowRobloxUsername.Checked = env.ShowRobloxUsername;
        _txtRobloxUsername.Text = env.RobloxUsername;
        _txtGameUsername.Text = env.GameUsername;
        UpdatePrivacyPreview();

        var det = ConfigStore.LoadDetectorConfig();
        _txtBotUrl.Text = det.EmojiBotUrl;
        _txtBotSecret.Text = det.EmojiBotSecret;
        _txtGuildId.Text = det.FluxerGuildId;
        _txtExtraGames.Text = string.Join(Environment.NewLine, det.ExtraGames);
        _txtIgnoreApps.Text = string.Join(Environment.NewLine, det.Ignore);
        _txtSteamRoots.Text = string.Join(Environment.NewLine, det.ExtraSteamRoots);
    }

    private async Task VerifyTokenAsync()
    {
        var token = _txtToken.Text.Trim().Trim('"', '\'');
        _txtToken.Text = token;
        if (string.IsNullOrWhiteSpace(token))
        {
            _lblTokenStatus.ForeColor = Theme.Danger;
            _lblTokenStatus.Text = "Please paste your Fluxer token first.";
            return;
        }

        _lblTokenStatus.ForeColor = Theme.TextMuted;
        _lblTokenStatus.Text = "Verifying token with Fluxer...";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://web.fluxer.app/api/v1/users/@me");
            req.Headers.TryAddWithoutValidation("Authorization", token);
            req.Headers.TryAddWithoutValidation("Origin", "https://fluxer.com");
            using var resp = await _http.SendAsync(req);

            if (!resp.IsSuccessStatusCode)
            {
                _lblTokenStatus.ForeColor = Theme.Danger;
                _lblTokenStatus.Text = $"Token rejected (HTTP {(int)resp.StatusCode}). Double-check you copied 'token' from Local Storage.";
                return;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var user = doc.RootElement.TryGetProperty("username", out var u) ? u.GetString() : "unknown";
            var prem = doc.RootElement.TryGetProperty("premium_type", out var p) && p.TryGetInt32(out var pv) && pv > 0;
            _lblTokenStatus.ForeColor = Theme.Success;
            _lblTokenStatus.Text = $"Connected as @{user} (Plutonium: {(prem ? "Yes" : "No")})";
        }
        catch (Exception ex)
        {
            _lblTokenStatus.ForeColor = Theme.Danger;
            _lblTokenStatus.Text = $"Connection error: {ex.Message}";
        }
    }

    private async Task TestBotAsync()
    {
        var url = _txtBotUrl.Text.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(url))
        {
            _lblBotStatus.ForeColor = Theme.Warning;
            _lblBotStatus.Text = "Enter your Wispbyte Emoji Bot URL first.";
            return;
        }

        _lblBotStatus.ForeColor = Theme.TextMuted;
        _lblBotStatus.Text = "Connecting to Emoji Bot...";
        try
        {
            using var resp = await _http.GetAsync($"{url}/health");
            if (!resp.IsSuccessStatusCode)
            {
                _lblBotStatus.ForeColor = Theme.Danger;
                _lblBotStatus.Text = $"Bot responded with HTTP {(int)resp.StatusCode}.";
                return;
            }
            var body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var cached = doc.RootElement.TryGetProperty("cachedEmojis", out var c) ? c.GetInt32() : 0;
            var botName = doc.RootElement.TryGetProperty("bot", out var b) ? b.GetString() : "ready";
            _lblBotStatus.ForeColor = Theme.Success;
            _lblBotStatus.Text = $"Bot Online! ({botName}, {cached} cached emojis)";
        }
        catch (Exception ex)
        {
            _lblBotStatus.ForeColor = Theme.Danger;
            _lblBotStatus.Text = $"Could not reach bot: {ex.Message}";
        }
    }

    private async Task SaveAndApplyAsync()
    {
        var token = _txtToken.Text.Trim().Trim('"', '\'');
        if (string.IsNullOrWhiteSpace(token))
        {
            MessageBox.Show("Please enter your Fluxer token first.", "Token Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var env = ConfigStore.LoadEnv();
        env.Token = token;
        env.RestoreStatusOnExit = _chkRestoreExit.Checked;
        env.RestoreOnFluxerClose = _chkRestoreFluxerClose.Checked;
        env.HideRobloxGame = _chkHideRobloxGame.Checked;
        env.HideSteamGame = _chkHideSteamGame.Checked;
        env.ShowRobloxUsername = _chkShowRobloxUsername.Checked;
        env.RobloxUsername = _txtRobloxUsername.Text.Trim();
        env.GameUsername = _txtGameUsername.Text.Trim();
        env.OfflineActivityStatus = _cmbIdleStatus.SelectedItem?.ToString() ?? "idle";
        env.DefaultStatusText = _txtIdleText.Text.Trim();
        env.DefaultStatusEmoji = _txtIdleEmoji.Text.Trim();

        try
        {
            if (ConfigStore.HasBundledInstallerPayloads())
            {
                await ConfigStore.InstallFromBundleAsync(_chkAutostart.Checked, _chkDesktopShortcut.Checked);
            }
            else
            {
                await ConfigStore.StopAllGracefullyAsync();
                ConfigStore.SetAutostart(_chkAutostart.Checked);
            }

            ConfigStore.SaveEnv(env);
            if (!File.Exists(ConfigStore.DetectorConfigPath))
            {
                ConfigStore.SaveDetectorConfig(ConfigStore.LoadDetectorConfig());
            }

            await ConfigStore.StartAllAsync();
            RefreshLiveState();
            _tabs.SelectedIndex = 0;

            MessageBox.Show(
                "Fluxer Auto Presence is saved and running!\nLook for the icon in your Windows system tray.",
                "Fluxer Auto Presence — by ItsZoomi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to save/install: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task SaveDetectorAsync()
    {
        static List<string> SplitLines(string raw) =>
            raw.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)
               .Select(s => s.Trim())
               .Where(s => s.Length > 0)
               .Distinct(StringComparer.OrdinalIgnoreCase)
               .ToList();

        var cfg = ConfigStore.LoadDetectorConfig();
        cfg.EmojiBotUrl = _txtBotUrl.Text.Trim();
        cfg.EmojiBotSecret = _txtBotSecret.Text.Trim();
        cfg.FluxerGuildId = _txtGuildId.Text.Trim();
        cfg.ExtraGames = SplitLines(_txtExtraGames.Text);
        cfg.Ignore = SplitLines(_txtIgnoreApps.Text);
        cfg.ExtraSteamRoots = SplitLines(_txtSteamRoots.Text);

        ConfigStore.SaveDetectorConfig(cfg);
        await ConfigStore.StopAllGracefullyAsync();
        await ConfigStore.StartAllAsync();
        RefreshLiveState();
        MessageBox.Show("Detector settings saved and restarted!", "Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void RefreshLiveState()
    {
        var detRunning = ConfigStore.IsProcessRunning("fluxer-presence-detector");
        var rpcRunning = ConfigStore.IsProcessRunning("fluxer-rpc");

        _lblDetBadge.Text = detRunning ? "Detector: Running" : "Detector: Stopped";
        _lblDetBadge.BackColor = detRunning ? Theme.Success : Theme.Danger;

        _lblRpcBadge.Text = rpcRunning ? "RPC: Running" : "RPC: Stopped";
        _lblRpcBadge.BackColor = rpcRunning ? Theme.Success : Theme.Danger;

        _lblInstallBanner.Text = ConfigStore.IsInstalled
            ? $"Installed at: {ConfigStore.InstallDir}"
            : "Not installed yet — open 'Setup & Account' to install.";

        // Live activities snapshot
        try
        {
            if (File.Exists(ConfigStore.LocalActivitiesPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(ConfigStore.LocalActivitiesPath, Encoding.UTF8));
                var root = doc.RootElement;
                var open = root.TryGetProperty("fluxerOpen", out var fo) && fo.ValueKind == JsonValueKind.True;
                _lblFluxerOpen.Text = open ? "Fluxer App / Tab: Open (live presence active)" : "Fluxer App / Tab: Closed (status will auto-restore)";
                _lblFluxerOpen.ForeColor = open ? Theme.Success : Theme.Warning;

                var lines = new List<string>();
                if (root.TryGetProperty("activities", out var acts) && acts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in acts.EnumerateArray())
                    {
                        var kind = a.TryGetProperty("kind", out var k) ? k.GetString() : "?";
                        var name = a.TryGetProperty("name", out var n) ? n.GetString() : null;
                        var title = a.TryGetProperty("title", out var t) ? t.GetString() : null;
                        var artist = a.TryGetProperty("artist", out var ar) ? ar.GetString() : null;
                        var desc = kind switch
                        {
                            "music" => $"[MUSIC] {(string.IsNullOrWhiteSpace(artist) ? title : $"{artist} - {title}")}",
                            "youtube" => $"[YOUTUBE] {title} ({name})",
                            "roblox" => $"[ROBLOX] {name}",
                            "discord" => $"[DISCORD RPC] {name}: {title}",
                            "coding" => $"[CODING] {name}",
                            "browsing" => $"[BROWSING] {name}",
                            _ => $"[GAME] {name ?? title}",
                        };
                        lines.Add(desc);
                    }
                }
                if (lines.Count == 0) lines.Add("(No active game, music, or editor detected — showing idle status)");

                _lstActivities.BeginUpdate();
                _lstActivities.Items.Clear();
                foreach (var l in lines) _lstActivities.Items.Add(l);
                _lstActivities.EndUpdate();
            }
        }
        catch { }

        // Saved status preview
        try
        {
            if (File.Exists(ConfigStore.SavedStatusPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(ConfigStore.SavedStatusPath, Encoding.UTF8));
                var st = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : "online";
                string? custom = null;
                if (doc.RootElement.TryGetProperty("custom_status", out var cs) && cs.ValueKind == JsonValueKind.Object &&
                    cs.TryGetProperty("text", out var ct))
                {
                    custom = ct.GetString();
                }
                _lblSavedStatus.Text = string.IsNullOrWhiteSpace(custom)
                    ? $"Saved Pre-RPC Status (restored on exit/close): {st}"
                    : $"Saved Pre-RPC Status (restored on exit/close): {st} — \"{custom}\"";
                _lblSavedStatus.ForeColor = Theme.TextPrimary;
            }
            else
            {
                _lblSavedStatus.Text = "Saved Pre-RPC Status: (will be captured automatically when RPC starts)";
                _lblSavedStatus.ForeColor = Theme.TextMuted;
            }
        }
        catch { }

        if (_tabs.SelectedIndex == 4) RefreshLogViewer();
    }

    private void RefreshLogViewer()
    {
        try
        {
            var path = _cmbLogSelect.SelectedIndex == 0 ? ConfigStore.FluxerLogPath : ConfigStore.DetectorLogPath;
            if (!File.Exists(path))
            {
                _txtLogView.Text = $"(Log file not created yet: {path})";
                return;
            }

            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            const int maxBytes = 24 * 1024;
            if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            _txtLogView.Text = sr.ReadToEnd();
            _txtLogView.SelectionStart = _txtLogView.Text.Length;
            _txtLogView.ScrollToCaret();
        }
        catch { }
    }
}
