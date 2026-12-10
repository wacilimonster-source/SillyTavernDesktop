using System.Diagnostics;
using System.Drawing.Drawing2D;
using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;
using SillyTavernTray.Ui.Dialogs;

namespace SillyTavernTray;

internal enum SettingsTab { General, Tts, Updates, About }

internal sealed class SettingsForm : ThemedForm
{
    private readonly AppSettings settings;
    private readonly bool serviceRunning;
    private readonly Func<bool>? isServiceRunning;
    private readonly bool originalAutostart;
    private readonly CancellationTokenSource lifetime = new();

    private readonly Panel navRail;
    private readonly Panel contentHost;
    private readonly Panel footer;
    private readonly TableLayoutPanel root;
    private readonly TableLayoutPanel middle;
    private readonly ThemedLabel dirtyHint = new() { Text = "● 有未保存的更改", Tone = LabelTone.Warning, Font = Typography.CaptionBold, Visible = false };
    private readonly ThemedButton saveButton = new();
    private readonly Dictionary<SettingsTab, NavTabButton> navButtons = new();
    private readonly Dictionary<SettingsTab, Panel> tabPages = new();
    private SettingsTab activeTab;
    private bool closeApproved;

    // General fields
    private readonly TextField directory = new();
    private readonly ThemedLabel stValidBadge = new() { Font = Typography.CaptionBold };
    private readonly ThemedLabel stErrorLabel = new() { Tone = LabelTone.Danger, Font = Typography.Caption, AutoSize = false, Visible = false };
    private readonly ToggleSwitch login = new();
    private readonly ToggleSwitch browser = new();
    private readonly ToggleSwitch start = new();
    private readonly ToggleSwitch watchdog = new();
    private Panel browserRowPanel = null!;
    private RoundedPanel generalDirCard = null!;
    private RoundedPanel generalRowsCard = null!;
    private Panel generalPage = null!;

    // TTS fields
    private readonly RoundedPanel ttsHealthBanner = new() { Radius = 10 };
    private readonly ThemedLabel ttsHealthLabel = new() { Font = Typography.CaptionBold, AutoSize = false };
    private readonly TextField ttsProjectDir = new();
    private readonly ThemedLabel ttsProjBadge = new() { Font = Typography.CaptionBold };
    private readonly TextField ttsPythonPath = new();
    private readonly ThemedLabel ttsPyBadge = new() { Font = Typography.CaptionBold };
    private readonly TextField ttsVoicesDir = new();
    private readonly TextField ttsPort = new();
    private readonly TextField ttsApiKey = new();
    private readonly ThemedLabel ttsPortError = new() { Tone = LabelTone.Danger, Font = Typography.Caption, AutoSize = false, Visible = false };
    private readonly ToggleSwitch ttsAllowLan = new();
    private readonly ToggleSwitch ttsUseFp16 = new();
    private readonly ToggleSwitch startTts = new();

    // Updates fields
    private readonly ToggleSwitch autoUpdate = new();
    private readonly ThemedButton checkManagerUpdate = new();
    private readonly ThemedLabel updateStatus = new() { Tone = LabelTone.Secondary, Font = Typography.Caption, AutoSize = false };

    public SettingsForm(AppSettings settings, bool serviceRunning, Func<bool>? isServiceRunning = null, SettingsTab initialTab = SettingsTab.General)
        : base(resizable: false)
    {
        this.settings = settings;
        this.serviceRunning = serviceRunning;
        this.isServiceRunning = isServiceRunning;
        originalAutostart = ReadAutoStart();
        activeTab = initialTab;

        Text = "设置";
        Font = Typography.Body;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        _ = Handle;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var maxWidth = Math.Max(S(360), area.Width - S(16));
        var maxHeight = Math.Max(S(320), area.Height - S(16));
        ClientSize = new Size(Math.Min(S(680), maxWidth), Math.Min(S(528), maxHeight));
        FormClosed += (_, _) => lifetime.Cancel();

        root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52)));
        Controls.Add(root);

        var titleBar = new TitleBar { Title = "设置", Version = "", AppIcon = null, ShowBottomBorder = true, Height = S(44), Margin = Padding.Empty };
        titleBar.ShowSettingsButton = false;
        titleBar.ShowMinimizeButton = false;
        titleBar.CloseClicked += (_, _) => RequestClose();
        root.Controls.Add(titleBar, 0, 0);

        middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(164)));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(middle, 0, 1);

        navRail = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.NavRail, Padding = new Padding(S(8), S(10), S(8), S(10)), Margin = Padding.Empty };
        navRail.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, navRail.Width - 1, 0, navRail.Width - 1, navRail.Height); };
        middle.Controls.Add(navRail, 0, 0);

        contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        middle.Controls.Add(contentHost, 1, 0);

        footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.NavRail, Margin = Padding.Empty };
        footer.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        dirtyHint.Location = new Point(S(18), S(18));
        footer.Controls.Add(dirtyHint);

        var footerActions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, S(9), S(18), 0) };
        saveButton.Text = "保存";
        saveButton.Variant = ButtonVariant.Accent;
        saveButton.PreferredHeight = 34;
        saveButton.Margin = new Padding(S(8), 0, 0, 0);
        saveButton.Click += (_, _) => SaveSettings();
        var cancel = new ThemedButton { Text = "取消", Variant = ButtonVariant.Quiet, PreferredHeight = 34 };
        cancel.Click += (_, _) => RequestClose();
        footerActions.Controls.Add(saveButton);
        footerActions.Controls.Add(cancel);
        footer.Controls.Add(footerActions);
        root.Controls.Add(footer, 0, 2);

        BuildNavigation();
        BuildPages();
        SelectTab(activeTab);
        ValidateLive();
        UpdateDirtyState();
        ApplyStaticPalette();
    }

    private int S(int logical) => Draw.Scale(this, logical);

    private void BuildNavigation()
    {
        var items = new (SettingsTab Tab, string Icon, string Label)[]
        {
            (SettingsTab.General, Icons.Settings, "常规与启动"),
            (SettingsTab.Tts, Icons.Microphone, "IndexTTS-2 语音"),
            (SettingsTab.Updates, Icons.Restart, "更新与维护"),
            (SettingsTab.About, Icons.Info, "诊断与关于")
        };
        var y = S(10);
        foreach (var (tab, icon, label) in items)
        {
            var btn = new NavTabButton(icon, label)
            {
                Location = new Point(S(8), y),
                Size = new Size(S(148), S(36))
            };
            btn.Click += (_, _) => SelectTab(tab);
            navButtons[tab] = btn;
            navRail.Controls.Add(btn);
            y += S(40);
        }
    }

    private void BuildPages()
    {
        var contentWidth = Math.Max(S(320), ClientSize.Width - S(164) - S(46));
        tabPages[SettingsTab.General] = BuildGeneralPage(contentWidth);
        tabPages[SettingsTab.Tts] = BuildTtsPage(contentWidth);
        tabPages[SettingsTab.Updates] = BuildUpdatesPage(contentWidth);
        tabPages[SettingsTab.About] = BuildAboutPage(contentWidth);
        foreach (var page in tabPages.Values)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            contentHost.Controls.Add(page);
        }
    }

    private Panel NewPage() => new() { BackColor = Theme.Current.Background, AutoScroll = true, Padding = new Padding(S(20), S(16), S(20), S(16)) };

    private Panel BuildGeneralPage(int w)
    {
        var page = NewPage();
        generalPage = page;
        var y = S(14);
        var x = S(20);

        page.Controls.Add(PageHeading("常规与启动", x, y, w));
        y += S(32);

        // Card 1: Install dir
        var dirCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(96)) };
        generalDirCard = dirCard;
        var innerW = w - S(28);
        var dirCaption = new ThemedLabel { Text = "SillyTavern 安装目录", Font = Typography.Section, Location = new Point(S(14), S(12)) };
        stValidBadge.AutoSize = false;
        stValidBadge.TextAlign = ContentAlignment.MiddleRight;
        stValidBadge.SetBounds(w - S(164), S(12), S(150), S(18));

        directory.FillColor = Theme.Current.Background;
        directory.RefreshColors();
        directory.SetBounds(S(14), S(38), innerW - S(86), S(34));
        directory.PlaceholderText = "例如 G:\\st\\SillyTavern";
        directory.Text = settings.InstallDirectory;
        directory.AccessibleName = "SillyTavern 安装目录";
        directory.InnerBox.AccessibleName = "SillyTavern 安装目录";
        directory.TextChanged += (_, _) => { ValidateLive(); UpdateDirtyState(); };

        var browse = new ThemedButton { Text = "浏览…", IconGlyph = Icons.Folder, IconColorOverride = Theme.Current.Warning, Variant = ButtonVariant.Secondary, PreferredHeight = 34, AutoSize = false, Location = new Point(S(14) + innerW - S(78), S(38)), Size = new Size(S(78), S(34)) };
        browse.Click += (_, _) => BrowseFolder(browse, directory, "选择包含 server.js 的 SillyTavern 目录");

        var hint = new ThemedLabel { Text = "目录中需包含 server.js；更换目录前需先停止服务。", Tone = LabelTone.Tertiary, Font = Typography.Caption, Location = new Point(S(14), S(78)) };
        stErrorLabel.SetBounds(S(14), S(96), innerW, S(18));
        dirCard.Controls.AddRange([dirCaption, stValidBadge, directory, browse, hint, stErrorLabel]);
        page.Controls.Add(dirCard);
        y += dirCard.Height + S(12);

        // Card 2: Startup toggles
        var rowsCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(224)) };
        generalRowsCard = rowsCard;
        login.Checked = originalAutostart;
        browser.Checked = settings.OpenBrowserOnAutostart;
        start.Checked = settings.StartServerOnLaunch;
        watchdog.Checked = settings.AutoRestartServer;

        var r1 = ToggleRow("登录 Windows 后启动管理器", "仅写入当前用户启动项，默认静默收起到托盘", w, 0, login, first: true);
        browserRowPanel = ToggleRow("└ 登录自启时自动打开浏览器", "依赖「登录 Windows 后启动管理器」开启", w, S(56), browser, indent: S(20));
        var r3 = ToggleRow("启动管理器后自动启动 SillyTavern", "打开管理器时自动拉起本地 ST 服务", w, S(112), start);
        var r4 = ToggleRow("看门狗：崩溃或心跳超时自动重启", "10 分钟内最多重启 3 次；心跳监测需 ST 1.16+", w, S(168), watchdog);

        login.CheckedChanged += (_, _) => { ApplyDependentState(); UpdateDirtyState(); };
        browser.CheckedChanged += (_, _) => UpdateDirtyState();
        start.CheckedChanged += (_, _) => UpdateDirtyState();
        watchdog.CheckedChanged += (_, _) => UpdateDirtyState();
        ApplyDependentState();

        rowsCard.Controls.AddRange([r1, browserRowPanel, r3, r4]);
        page.Controls.Add(rowsCard);
        page.AutoScrollMinSize = new Size(0, rowsCard.Bottom + S(20));
        return page;
    }

    private Panel BuildTtsPage(int w)
    {
        var page = NewPage();
        var x = S(20);
        var y = S(14);
        var innerW = w - S(28);

        page.Controls.Add(PageHeading("IndexTTS-2 语音服务", x, y, w));
        y += S(32);

        // Health banner + Auto detect
        ttsHealthBanner.SetBounds(x, y, w, S(44));
        ttsHealthLabel.SetBounds(S(12), S(12), w - S(144), S(20));
        var autoDetectBtn = new ThemedButton { Text = "自动检测环境", IconGlyph = Icons.Sparkle, Variant = ButtonVariant.Secondary, PreferredHeight = 28, Font = Typography.Caption, AutoSize = false, Location = new Point(w - S(124), S(8)), Size = new Size(S(112), S(28)) };
        autoDetectBtn.Click += (_, _) => AutoDetectTts();
        ttsHealthBanner.Controls.AddRange([ttsHealthLabel, autoDetectBtn]);
        page.Controls.Add(ttsHealthBanner);
        y += S(54);

        // Paths card
        var pathCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(222)) };
        var py = S(12);
        pathCard.Controls.Add(new ThemedLabel { Text = "IndexTTS-2 项目目录（含 checkpoints\\config.yaml）", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Location = new Point(S(14), py) });
        ttsProjBadge.AutoSize = false;
        ttsProjBadge.TextAlign = ContentAlignment.MiddleRight;
        ttsProjBadge.SetBounds(w - S(134), py, S(120), S(18));
        pathCard.Controls.Add(ttsProjBadge);
        py += S(20);
        ttsProjectDir.FillColor = Theme.Current.Background;
        ttsProjectDir.RefreshColors();
        ttsProjectDir.SetBounds(S(14), py, innerW - S(84), S(32));
        ttsProjectDir.Text = settings.TtsProjectDirectory;
        ttsProjectDir.TextChanged += (_, _) => { ValidateLive(); UpdateDirtyState(); };
        var brProj = new ThemedButton { Text = "浏览…", IconGlyph = Icons.Folder, IconColorOverride = Theme.Current.Warning, Variant = ButtonVariant.Secondary, PreferredHeight = 32, AutoSize = false, Location = new Point(S(14) + innerW - S(76), py), Size = new Size(S(76), S(32)) };
        brProj.Click += (_, _) => BrowseFolder(brProj, ttsProjectDir, "选择 IndexTTS-2 项目目录");
        pathCard.Controls.AddRange([ttsProjectDir, brProj]);
        py += S(44);

        pathCard.Controls.Add(new ThemedLabel { Text = "Python 可执行文件（venv / conda / uv 的 python.exe）", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Location = new Point(S(14), py) });
        ttsPyBadge.AutoSize = false;
        ttsPyBadge.TextAlign = ContentAlignment.MiddleRight;
        ttsPyBadge.SetBounds(w - S(134), py, S(120), S(18));
        pathCard.Controls.Add(ttsPyBadge);
        py += S(20);
        ttsPythonPath.FillColor = Theme.Current.Background;
        ttsPythonPath.RefreshColors();
        ttsPythonPath.SetBounds(S(14), py, innerW - S(84), S(32));
        ttsPythonPath.Text = settings.TtsPythonPath;
        ttsPythonPath.TextChanged += (_, _) => { ValidateLive(); UpdateDirtyState(); };
        var brPy = new ThemedButton { Text = "浏览…", IconGlyph = Icons.Folder, IconColorOverride = Theme.Current.Warning, Variant = ButtonVariant.Secondary, PreferredHeight = 32, AutoSize = false, Location = new Point(S(14) + innerW - S(76), py), Size = new Size(S(76), S(32)) };
        brPy.Click += (_, _) => BrowsePython(brPy);
        pathCard.Controls.AddRange([ttsPythonPath, brPy]);
        py += S(44);

        pathCard.Controls.Add(new ThemedLabel { Text = "音色参考目录（.wav / .mp3 / .flac / .ogg）", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Location = new Point(S(14), py) });
        py += S(20);
        ttsVoicesDir.FillColor = Theme.Current.Background;
        ttsVoicesDir.RefreshColors();
        ttsVoicesDir.SetBounds(S(14), py, innerW - S(148), S(32));
        ttsVoicesDir.Text = string.IsNullOrWhiteSpace(settings.TtsVoicesDirectory) ? AppSettings.DefaultTtsVoicesDirectory : settings.TtsVoicesDirectory;
        ttsVoicesDir.TextChanged += (_, _) => UpdateDirtyState();
        var brVoices = new ThemedButton { Text = "浏览…", Variant = ButtonVariant.Secondary, PreferredHeight = 32, AutoSize = false, Location = new Point(S(14) + innerW - S(140), py), Size = new Size(S(68), S(32)) };
        brVoices.Click += (_, _) => BrowseFolder(brVoices, ttsVoicesDir, "选择音色参考目录");
        var openVoices = new ThemedButton { Text = "打开", IconGlyph = Icons.OpenExternal, Variant = ButtonVariant.Secondary, PreferredHeight = 32, AutoSize = false, Location = new Point(S(14) + innerW - S(66), py), Size = new Size(S(66), S(32)) };
        openVoices.Click += (_, _) => OpenVoicesDirectory();
        pathCard.Controls.AddRange([ttsVoicesDir, brVoices, openVoices]);
        page.Controls.Add(pathCard);
        y += pathCard.Height + S(12);

        // Network & toggles card
        var netCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(254)) };
        var portCap = new ThemedLabel { Text = "监听端口", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Location = new Point(S(14), S(12)) };
        var keyCap = new ThemedLabel { Text = "访问密钥（可选，留空放行 /v1/*）", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Location = new Point(S(126), S(12)) };
        ttsPort.FillColor = Theme.Current.Background;
        ttsPort.RefreshColors();
        ttsPort.SetBounds(S(14), S(32), S(100), S(32));
        ttsPort.Text = settings.TtsPort.ToString();
        ttsPort.TextChanged += (_, _) => { ValidateLive(); UpdateDirtyState(); };
        ttsApiKey.FillColor = Theme.Current.Background;
        ttsApiKey.RefreshColors();
        ttsApiKey.SetBounds(S(126), S(32), innerW - S(112), S(32));
        ttsApiKey.Text = settings.TtsApiKey;
        ttsApiKey.InnerBox.PlaceholderText = "Bearer Token";
        ttsApiKey.ShowPasswordToggle = true;
        ttsApiKey.TextChanged += (_, _) => UpdateDirtyState();
        ttsPortError.SetBounds(S(14), S(68), innerW, S(16));
        netCard.Controls.AddRange([portCap, keyCap, ttsPort, ttsApiKey, ttsPortError]);

        ttsAllowLan.Checked = settings.TtsAllowLan;
        ttsUseFp16.Checked = settings.TtsUseFp16;
        startTts.Checked = settings.StartTtsOnLaunch;
        ttsAllowLan.CheckedChanged += (_, _) => UpdateDirtyState();
        ttsUseFp16.CheckedChanged += (_, _) => UpdateDirtyState();
        startTts.CheckedChanged += (_, _) => UpdateDirtyState();

        var tr1 = ToggleRow("允许局域网访问", "监听 0.0.0.0，供手机端 PocketTavern 连接", w, S(86), ttsAllowLan);
        var tr2 = ToggleRow("启用 FP16 半精度推理", "推荐开启，显著降低 GPU 显存占用", w, S(142), ttsUseFp16);
        var tr3 = ToggleRow("启动管理器后自动启动 TTS 语音服务", "默认关闭；按需启停可在游戏时释放显存", w, S(198), startTts);
        netCard.Controls.AddRange([tr1, tr2, tr3]);
        page.Controls.Add(netCard);

        page.AutoScrollMinSize = new Size(0, netCard.Bottom + S(20));
        return page;
    }

    private Panel BuildUpdatesPage(int w)
    {
        var page = NewPage();
        var x = S(20);
        var y = S(14);
        page.Controls.Add(PageHeading("更新与维护", x, y, w));
        y += S(32);

        var card = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(128)) };
        autoUpdate.Checked = settings.AutoUpdateManager;
        autoUpdate.CheckedChanged += (_, _) => UpdateDirtyState();
        var r1 = ToggleRow("自动检查并下载管理器更新", "启动 5 秒后及每 6 小时静默检查 Release，校验 SHA-256，退出时安装", w, 0, autoUpdate, first: true);

        var r2 = new Panel { Location = new Point(1, S(58)), Size = new Size(w - 2, S(68)), BackColor = Theme.Current.Surface };
        RoundRow(r2);
        r2.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, S(14), 0, r2.Width - S(14), 0); };
        var ver = new ThemedLabel { Text = $"当前版本 v{ManagerVersion.Current}", Font = Typography.Body, Location = new Point(S(14), S(12)) };
        updateStatus.Text = "点击右侧按钮可立即检查新版本";
        updateStatus.SetBounds(S(14), S(36), w - S(180), S(20));
        checkManagerUpdate.Text = "检查管理器更新";
        checkManagerUpdate.IconGlyph = Icons.Restart;
        checkManagerUpdate.Variant = ButtonVariant.Secondary;
        checkManagerUpdate.PreferredHeight = 30;
        checkManagerUpdate.AutoSize = false;
        checkManagerUpdate.Size = new Size(S(146), S(30));
        checkManagerUpdate.Location = new Point(r2.Width - S(160), S(18));
        checkManagerUpdate.Click += async (_, _) => await CheckManagerUpdateAsync();
        r2.Controls.AddRange([ver, updateStatus, checkManagerUpdate]);

        card.Controls.AddRange([r1, r2]);
        page.Controls.Add(card);
        return page;
    }

    private Panel BuildAboutPage(int w)
    {
        var page = NewPage();
        var x = S(20);
        var y = S(14);
        page.Controls.Add(PageHeading("诊断与关于", x, y, w));
        y += S(32);

        var dataCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(114)) };
        var row1 = ActionRow("本地数据与日志目录", AppSettings.DataDirectory, "打开目录", Icons.Folder, w, 0, true, () => OpenPath(AppSettings.DataDirectory));
        var crashText = Diagnostics.CrashReportCount > 0 ? $"发现 {Diagnostics.CrashReportCount} 份崩溃报告（最多保留 10 份）" : "无崩溃记录";
        var row2 = ActionRow("崩溃报告", crashText, "打开目录", Icons.OpenExternal, w, S(56), false, () => OpenPath(AppSettings.DataDirectory));
        dataCard.Controls.AddRange([row1, row2]);
        page.Controls.Add(dataCard);
        y += dataCard.Height + S(12);

        var aboutCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(x, y), Size = new Size(w, S(116)) };
        aboutCard.Controls.Add(new ThemedLabel { Text = $"SillyTavern 托盘管理器 · v{ManagerVersion.Current}", Font = Typography.Section, Location = new Point(S(14), S(14)) });
        var projectLink = new ThemedButton
        {
            Text = "项目主页",
            IconGlyph = Icons.OpenExternal,
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 26,
            Font = Typography.Caption,
            AutoSize = false,
            Size = new Size(S(96), S(26)),
            Location = new Point(w - S(110), S(8))
        };
        projectLink.Click += (_, _) => OpenPath(ManagerDistribution.ProjectUrl);
        aboutCard.Controls.Add(projectLink);
        var desc = new ThemedLabel
        {
            Text = "基于 .NET 10 Windows 桌面自包含单文件构建（MIT License）。\n安全承诺：不修改 SillyTavern 配置 · 不接管外部进程 · 不上传任何聊天与日志数据 · 不强制覆盖本地 Git 修改。",
            Tone = LabelTone.Secondary,
            Font = Typography.Caption,
            AutoSize = false,
            Location = new Point(S(14), S(40)),
            Size = new Size(w - S(28), S(62))
        };
        aboutCard.Controls.Add(desc);
        page.Controls.Add(aboutCard);
        return page;
    }

    private ThemedLabel PageHeading(string text, int x, int y, int w) => new()
    {
        Text = text, Font = Typography.PageTitle, Tone = LabelTone.Primary,
        AutoSize = false, Location = new Point(x, y), Size = new Size(w, S(24))
    };

    private Panel ToggleRow(string title, string desc, int cardW, int y, ToggleSwitch toggle, bool first = false, int indent = 0)
    {
        var row = new Panel { Location = new Point(1, y + 1), Size = new Size(cardW - 2, S(54)), BackColor = Theme.Current.Surface, Cursor = Cursors.Hand };
        RoundRow(row);
        if (!first)
            row.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, S(14), 0, row.Width - S(14), 0); };
        var lbl = new ThemedLabel { Text = title, Font = Typography.Body, Tone = LabelTone.Primary, Location = new Point(S(14) + indent, S(9)), Cursor = Cursors.Hand };
        var sub = new ThemedLabel { Text = desc, Font = Typography.Caption, Tone = LabelTone.Tertiary, AutoSize = false, Location = new Point(S(14) + indent, S(30)), Size = new Size(cardW - S(90) - indent, S(18)), AutoEllipsis = true, Cursor = Cursors.Hand };
        toggle.AccessibleName = title;
        toggle.Location = new Point(row.Width - S(54), S(16));
        void Flip(object? _, EventArgs __) { if (toggle.Enabled) toggle.Checked = !toggle.Checked; }
        row.Click += Flip; lbl.Click += Flip; sub.Click += Flip;
        row.Controls.AddRange([lbl, sub, toggle]);
        return row;
    }

    private Panel ActionRow(string title, string desc, string btnText, string glyph, int cardW, int y, bool first, Action onClick)
    {
        var row = new Panel { Location = new Point(1, y + 1), Size = new Size(cardW - 2, S(54)), BackColor = Theme.Current.Surface };
        RoundRow(row);
        if (!first)
            row.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, S(14), 0, row.Width - S(14), 0); };
        var lbl = new ThemedLabel { Text = title, Font = Typography.Body, Tone = LabelTone.Primary, Location = new Point(S(14), S(9)) };
        var sub = new ThemedLabel { Text = desc, Font = Typography.Caption, Tone = LabelTone.Tertiary, AutoSize = false, Location = new Point(S(14), S(30)), Size = new Size(cardW - S(130), S(18)), AutoEllipsis = true };
        var btn = new ThemedButton { Text = btnText, IconGlyph = glyph, Variant = ButtonVariant.Secondary, PreferredHeight = 28, Font = Typography.Caption, AutoSize = false, Size = new Size(S(92), S(28)), Location = new Point(row.Width - S(106), S(13)) };
        btn.Click += (_, _) => onClick();
        row.Controls.AddRange([lbl, sub, btn]);
        return row;
    }

    private void RoundRow(Panel row)
    {
        void Apply()
        {
            if (row.Width <= 0 || row.Height <= 0) return;
            using var path = Draw.RoundedRect(new Rectangle(0, 0, row.Width, row.Height), S(9));
            var old = row.Region;
            row.Region = new Region(path);
            old?.Dispose();
        }
        row.Resize += (_, _) => Apply();
        Apply();
    }

    private void SelectTab(SettingsTab tab)
    {
        activeTab = tab;
        foreach (var (t, btn) in navButtons) btn.Selected = t == tab;
        foreach (var (t, page) in tabPages) page.Visible = t == tab;
    }

    private void FocusField(SettingsTab tab, Control field)
    {
        SelectTab(tab);
        if (tabPages.TryGetValue(tab, out var page)) page.ScrollControlIntoView(field);
        field.Focus();
    }

    private void ValidateLive()
    {
        var p = Theme.Current;
        var stDir = directory.Text.Trim();
        var stOk = !string.IsNullOrWhiteSpace(stDir) && File.Exists(Path.Combine(stDir, "server.js"));
        var runningConflict = (isServiceRunning?.Invoke() ?? serviceRunning) &&
            !string.Equals(stDir.TrimEnd(Path.DirectorySeparatorChar), settings.InstallDirectory.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        directory.HasError = !stOk || runningConflict;
        stValidBadge.Text = runningConflict ? "⚠ 需先停止服务" : stOk ? "✓ 已检测到 server.js" : "✗ 缺 server.js";
        stValidBadge.Tone = runningConflict ? LabelTone.Warning : stOk ? LabelTone.Success : LabelTone.Danger;
        stErrorLabel.Visible = !stOk || runningConflict;
        stErrorLabel.Text = runningConflict ? "请先停止当前服务，再更换安装目录。" : "该目录中没有 server.js，请选择已有的 SillyTavern 目录。";

        if (generalDirCard is not null)
        {
            var height = stErrorLabel.Visible ? S(116) : S(96);
            if (generalDirCard.Height != height)
            {
                generalDirCard.Height = height;
                if (generalRowsCard is not null)
                {
                    generalRowsCard.Top = generalDirCard.Bottom + S(12);
                    if (generalPage is not null)
                        generalPage.AutoScrollMinSize = new Size(0, generalRowsCard.Bottom + S(20));
                }
            }
        }

        var projDir = ttsProjectDir.Text.Trim();
        var projOk = !string.IsNullOrWhiteSpace(projDir) && File.Exists(Path.Combine(projDir, "checkpoints", "config.yaml"));
        ttsProjectDir.HasError = !string.IsNullOrWhiteSpace(projDir) && !projOk;
        ttsProjBadge.Text = projOk ? "✓ config.yaml" : "✗ 未找到配置";
        ttsProjBadge.Tone = projOk ? LabelTone.Success : LabelTone.Danger;

        var pyPath = ttsPythonPath.Text.Trim();
        var pyOk = !string.IsNullOrWhiteSpace(pyPath) && File.Exists(pyPath);
        ttsPythonPath.HasError = !string.IsNullOrWhiteSpace(pyPath) && !pyOk;
        ttsPyBadge.Text = pyOk ? "✓ python 有效" : "✗ 路径无效";
        ttsPyBadge.Tone = pyOk ? LabelTone.Success : LabelTone.Danger;

        var portOk = int.TryParse(ttsPort.Text.Trim(), out var parsedPort) && parsedPort is >= 1 and <= 65535;
        ttsPort.HasError = !portOk;
        ttsPortError.Visible = !portOk;
        ttsPortError.Text = "TTS 监听端口必须为 1–65535 之间的整数。";

        var allTtsOk = projOk && pyOk && portOk;
        ttsHealthBanner.FillColor = allTtsOk ? p.SuccessSoft : p.WarningSoft;
        ttsHealthBanner.BorderColor = p.Border;
        ttsHealthLabel.Tone = allTtsOk ? LabelTone.Success : LabelTone.Warning;
        ttsHealthLabel.Text = allTtsOk ? "✓ 环境配置完整，可随时在主窗口或托盘按需启停" : "⚠ 请配置有效的项目目录、Python 路径与端口";
        ttsHealthBanner.Invalidate();
    }

    private void AutoDetectTts()
    {
        var proj = AppSettings.FindDefaultTtsProjectDirectory();
        if (!string.IsNullOrWhiteSpace(proj)) ttsProjectDir.Text = proj;
        var py = AppSettings.FindDefaultTtsPythonPath(ttsProjectDir.Text.Trim());
        if (!string.IsNullOrWhiteSpace(py)) ttsPythonPath.Text = py;
        var voices = AppSettings.FindDefaultTtsVoicesDirectory(ttsProjectDir.Text.Trim());
        if (!string.IsNullOrWhiteSpace(voices)) ttsVoicesDir.Text = voices;
        ValidateLive();
        UpdateDirtyState();
    }

    private bool IsDirty()
    {
        var voices = NormalizeVoices(ttsVoicesDir.Text);
        var savedVoices = NormalizeVoices(settings.TtsVoicesDirectory);
        return !string.Equals(directory.Text.Trim(), settings.InstallDirectory, StringComparison.OrdinalIgnoreCase)
            || login.Checked != originalAutostart
            || browser.Checked != settings.OpenBrowserOnAutostart
            || start.Checked != settings.StartServerOnLaunch
            || watchdog.Checked != settings.AutoRestartServer
            || !string.Equals(ttsProjectDir.Text.Trim(), settings.TtsProjectDirectory, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(ttsPythonPath.Text.Trim(), settings.TtsPythonPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(voices, savedVoices, StringComparison.OrdinalIgnoreCase)
            || ttsPort.Text.Trim() != settings.TtsPort.ToString()
            || ttsApiKey.Text.Trim() != settings.TtsApiKey
            || ttsAllowLan.Checked != settings.TtsAllowLan
            || ttsUseFp16.Checked != settings.TtsUseFp16
            || startTts.Checked != settings.StartTtsOnLaunch
            || autoUpdate.Checked != settings.AutoUpdateManager;
    }

    private static string NormalizeVoices(string value) =>
        string.IsNullOrWhiteSpace(value) ? AppSettings.DefaultTtsVoicesDirectory : value.Trim();

    private void UpdateDirtyState() => dirtyHint.Visible = IsDirty();

    private void RequestClose()
    {
        if (closeApproved) return;
        if (!ConfirmDiscardChangesIfDirty()) return;
        closeApproved = true;
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private bool ConfirmDiscardChangesIfDirty() =>
        !IsDirty() || ConfirmDialog.AskDiscardChanges(this);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 / system close must go through the same unsaved-changes guard
        // as the title-bar close button and Esc.
        if (!closeApproved && DialogResult != DialogResult.OK)
        {
            if (!ConfirmDiscardChangesIfDirty())
            {
                e.Cancel = true;
                return;
            }
            closeApproved = true;
            DialogResult = DialogResult.Cancel;
        }
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { RequestClose(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ApplyDependentState()
    {
        var enabled = login.Checked && login.Enabled;
        browser.Enabled = enabled;
        if (browserRowPanel is not null)
        {
            browserRowPanel.Enabled = enabled;
            foreach (Control c in browserRowPanel.Controls)
                if (c is ThemedLabel tl)
                    tl.Tone = enabled ? (tl.Font == Typography.Body ? LabelTone.Primary : LabelTone.Tertiary) : LabelTone.Disabled;
            browserRowPanel.Invalidate(true);
        }
    }

    private bool ReadAutoStart() { try { return AutoStart.IsEnabled(); } catch { return false; } }

    private void BrowseFolder(Control anchor, TextField target, string description)
    {
        using var dialog = new FolderBrowserDialog { Description = description, SelectedPath = Directory.Exists(target.Text) ? target.Text : "" };
        anchor.Enabled = false;
        try { if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.SelectedPath; }
        finally { anchor.Enabled = true; }
    }

    private void BrowsePython(Control anchor)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 IndexTTS-2 环境的 python.exe",
            Filter = "Python 可执行文件 (python.exe)|python.exe|所有可执行文件 (*.exe)|*.exe",
            FileName = File.Exists(ttsPythonPath.Text) ? ttsPythonPath.Text : ""
        };
        if (File.Exists(ttsPythonPath.Text)) dialog.InitialDirectory = Path.GetDirectoryName(ttsPythonPath.Text);
        anchor.Enabled = false;
        try { if (dialog.ShowDialog(this) == DialogResult.OK) ttsPythonPath.Text = dialog.FileName; }
        finally { anchor.Enabled = true; }
    }

    private void OpenVoicesDirectory()
    {
        var path = string.IsNullOrWhiteSpace(ttsVoicesDir.Text) ? AppSettings.DefaultTtsVoicesDirectory : ttsVoicesDir.Text.Trim();
        try { TtsController.EnsurePresetVoices(path); OpenPath(path); } catch { }
    }

    private void OpenPath(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    private async Task CheckManagerUpdateAsync()
    {
        checkManagerUpdate.Enabled = false;
        checkManagerUpdate.Text = "正在检查…";
        updateStatus.Tone = LabelTone.Secondary;
        updateStatus.Text = "正在检查管理器更新…";
        try
        {
            using var service = new ManagerUpdateService(new AppLog());
            var result = await service.CheckAsync(manual: true, lifetime.Token);
            if (IsDisposed) return;
            updateStatus.Text = result;
            updateStatus.Tone = result.Contains("失败", StringComparison.Ordinal) ? LabelTone.Danger : LabelTone.Secondary;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            updateStatus.Text = "检查失败：" + ex.Message;
            updateStatus.Tone = LabelTone.Danger;
        }
        finally
        {
            if (!IsDisposed) { checkManagerUpdate.Enabled = true; checkManagerUpdate.Text = "检查管理器更新"; }
        }
    }

    private void SaveSettings()
    {
        ValidateLive();
        var rawDir = directory.Text.Trim();
        string path;
        try { path = Path.GetFullPath(rawDir); }
        catch { FocusField(SettingsTab.General, directory.InnerBox); return; }

        if (!File.Exists(Path.Combine(path, "server.js")))
        {
            FocusField(SettingsTab.General, directory.InnerBox);
            return;
        }
        if ((isServiceRunning?.Invoke() ?? serviceRunning) &&
            !string.Equals(path.TrimEnd(Path.DirectorySeparatorChar), settings.InstallDirectory.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            FocusField(SettingsTab.General, directory.InnerBox);
            return;
        }
        var ttsProject = ttsProjectDir.Text.Trim();
        if (ttsProject.Length > 0 && !File.Exists(Path.Combine(ttsProject, "checkpoints", "config.yaml")))
        {
            FocusField(SettingsTab.Tts, ttsProjectDir.InnerBox);
            return;
        }
        var ttsPython = ttsPythonPath.Text.Trim();
        if (ttsPython.Length > 0 && !File.Exists(ttsPython))
        {
            FocusField(SettingsTab.Tts, ttsPythonPath.InnerBox);
            return;
        }
        if (!int.TryParse(ttsPort.Text.Trim(), out var parsedTtsPort) || parsedTtsPort is < 1 or > 65535)
        {
            FocusField(SettingsTab.Tts, ttsPort.InnerBox);
            return;
        }

        try
        {
            var voicesPath = string.IsNullOrWhiteSpace(ttsVoicesDir.Text) ? AppSettings.DefaultTtsVoicesDirectory : ttsVoicesDir.Text.Trim();
            var candidate = new AppSettings
            {
                InstallDirectory = path,
                StartServerOnLaunch = start.Checked,
                OpenBrowserOnAutostart = browser.Checked,
                AutoUpdateManager = autoUpdate.Checked,
                AutoRestartServer = watchdog.Checked,
                TtsProjectDirectory = ttsProjectDir.Text.Trim(),
                TtsPythonPath = ttsPythonPath.Text.Trim(),
                TtsVoicesDirectory = voicesPath,
                TtsPort = parsedTtsPort,
                TtsAllowLan = ttsAllowLan.Checked,
                TtsApiKey = ttsApiKey.Text.Trim(),
                TtsUseFp16 = ttsUseFp16.Checked,
                StartTtsOnLaunch = startTts.Checked
            };
            candidate.Save();
            try { AutoStart.SetEnabled(login.Checked); }
            catch
            {
                settings.Save();
                try { AutoStart.SetEnabled(originalAutostart); } catch { }
                throw;
            }
            settings.InstallDirectory = candidate.InstallDirectory;
            settings.StartServerOnLaunch = candidate.StartServerOnLaunch;
            settings.OpenBrowserOnAutostart = candidate.OpenBrowserOnAutostart;
            settings.AutoUpdateManager = candidate.AutoUpdateManager;
            settings.AutoRestartServer = candidate.AutoRestartServer;
            settings.TtsProjectDirectory = candidate.TtsProjectDirectory;
            settings.TtsPythonPath = candidate.TtsPythonPath;
            settings.TtsVoicesDirectory = candidate.TtsVoicesDirectory;
            settings.TtsPort = candidate.TtsPort;
            settings.TtsAllowLan = candidate.TtsAllowLan;
            settings.TtsApiKey = candidate.TtsApiKey;
            settings.TtsUseFp16 = candidate.TtsUseFp16;
            settings.StartTtsOnLaunch = candidate.StartTtsOnLaunch;
            DialogResult = DialogResult.OK;
            closeApproved = true;
            Close();
        }
        catch (Exception ex)
        {
            SelectTab(SettingsTab.General);
            stErrorLabel.Text = "无法保存设置：" + ex.Message;
            stErrorLabel.Visible = true;
        }
    }

    private void ApplyStaticPalette()
    {
        if (navRail is null) return;
        var p = Theme.Current;
        BackColor = p.BorderStrong;
        root.BackColor = p.Background;
        middle.BackColor = p.Background;
        navRail.BackColor = p.NavRail;
        contentHost.BackColor = p.Background;
        footer.BackColor = p.NavRail;
        foreach (var page in tabPages.Values)
        {
            page.BackColor = p.Background;
            foreach (Control c in page.Controls)
                if (c is RoundedPanel rp)
                    foreach (Control child in rp.Controls)
                        if (child is Panel row && row is not RoundedPanel) row.BackColor = p.Surface;
        }
        directory.FillColor = p.Background;
        ttsProjectDir.FillColor = p.Background;
        ttsPythonPath.FillColor = p.Background;
        ttsVoicesDir.FillColor = p.Background;
        ttsPort.FillColor = p.Background;
        ttsApiKey.FillColor = p.Background;
        directory.RefreshColors();
        ttsProjectDir.RefreshColors();
        ttsPythonPath.RefreshColors();
        ttsVoicesDir.RefreshColors();
        ttsPort.RefreshColors();
        ttsApiKey.RefreshColors();
        ValidateLive();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { lifetime.Cancel(); lifetime.Dispose(); }
        base.Dispose(disposing);
    }

    private sealed class NavTabButton : Control
    {
        private readonly string icon;
        private readonly string label;
        private bool hover, selected;

        public bool Selected { get => selected; set { if (selected != value) { selected = value; Invalidate(); } } }

        public NavTabButton(string icon, string label)
        {
            this.icon = icon;
            this.label = label;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTab;
            AccessibleName = label;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            e.Graphics.Clear(p.NavRail);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var radius = Draw.Scale(this, 8);
            if (selected)
            {
                Draw.FillRounded(e.Graphics, bounds, radius, p.Surface);
                Draw.StrokeRounded(e.Graphics, bounds, radius, p.Border);
                var barH = Draw.Scale(this, 18);
                Draw.FillRounded(e.Graphics, new Rectangle(1, (Height - barH) / 2, Draw.Scale(this, 3), barH), 2, p.Accent);
            }
            else if (hover)
            {
                Draw.FillRounded(e.Graphics, bounds, radius, p.SurfaceHover);
            }

            var iconPx = Draw.Scale(this, 15);
            var ix = Draw.Scale(this, 12);
            var col = selected ? p.TextPrimary : hover ? p.TextPrimary : p.TextSecondary;
            Icons.Draw(e.Graphics, icon, new Rectangle(ix, (Height - iconPx) / 2, iconPx, iconPx), selected ? p.Accent : col, iconPx);
            TextRenderer.DrawText(e.Graphics, label, selected ? Typography.ButtonBold : Typography.Body,
                new Rectangle(ix + iconPx + Draw.Scale(this, 9), 0, Width - ix - iconPx - Draw.Scale(this, 12), Height),
                col, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) Draw.FocusRing(e.Graphics, bounds, radius, p.FocusRing);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }
}
