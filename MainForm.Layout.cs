using System.Drawing.Drawing2D;
using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray;

// UI construction and the tray icon: every control the window is built from lives here,
// so the other partial files can focus on behaviour instead of layout plumbing.
internal sealed partial class MainForm
{
    private readonly NotifyIcon tray;
    private TrayFlyoutForm trayFlyout = null!;
    private readonly System.Windows.Forms.Timer trayClickTimer = new() { Interval = 180 };
    private DateTime lastTrayDoubleClickUtc = DateTime.MinValue;
    private readonly ToolTip toolTip = new() { InitialDelay = 450, ReshowDelay = 100 };
    private Icon? activeTrayIcon;
    private Color lastTrayColor = Color.Empty;
    private bool lastTrayTtsReady;

    private readonly TableLayoutPanel root;
    private readonly Panel content;
    private readonly Panel overviewPanel;
    private readonly TableLayoutPanel layout;
    private readonly TitleBar titleBar;
    private readonly Panel footer;

    private readonly RoundedPanel statusCard;
    private TableLayoutPanel statusGrid = null!;
    private StatusPill statusPill = null!;
    private ThemedLabel statusLabel = null!;
    private ThemedLabel metaLabel = null!;
    private ThemedLabel noteLabel = null!;
    private CardFooterPanel statusFooter = null!;
    private RowStyle statusFooterRow = null!;
    private readonly FlowLayoutPanel statusActions = new();
    private readonly ThemedButton primaryButton = new();
    private readonly FlowLayoutPanel progressFlow = new();
    private readonly ThemedLabel progressLabel = new() { Tone = LabelTone.Warning };
    private readonly Spinner spinner = new();

    private readonly RoundedPanel banner;
    private readonly ThemedLabel bannerLabel;
    private readonly ThemedButton bannerAction;
    private readonly ThemedIconButton bannerClose;
    private RowStyle? bannerRow;

    private readonly AddressPicker addressPicker = new();
    private ThemedButton copyAddressButton = null!;
    private ThemedLabel addressPlaceholder = null!;

    private RoundedPanel maintenanceCard = null!;
    private ThemedLabel maintenanceSubLabel = null!;
    private ThemedButton checkUpdateButton = null!;
    private ThemedButton updateButton = null!;
    private ThemedButton repairButton = null!;

    private RoundedPanel miniLogCard = null!;
    private TableLayoutPanel miniLogHeader = null!;
    private Panel miniLogBody = null!;
    private readonly LogPreviewRow[] miniLogRows = new LogPreviewRow[3];

    private readonly Panel logSection;
    private PillBadge logCount = null!;
    private readonly SegmentedControl logSources = new();
    private readonly SearchBox logSearch = new();
    private ThemedIconButton pauseButton = null!;
    private ThemedIconButton copyLogButton = null!;
    private ThemedIconButton copyDiagButton = null!;
    private ThemedIconButton searchToggleButton = null!;
    private ThemedIconButton openLogButton = null!;
    private readonly LogRichTextBox logView = new();
    private ThemedButton backToBottom = null!;
    private RoundedPanel logSurface = null!;
    private Panel logEmptyPanel = null!;
    private ThemedLabel logEmptyLabel = null!;
    private ThemedButton clearLogFilterButton = null!;

    private readonly StepProgress stepProgress = new();
    private readonly FlowLayoutPanel cancelFlow = new();
    private readonly ThemedButton cancelMaintenanceButton = new();
    private readonly ThemedLabel cancelHintLabel = new() { Tone = LabelTone.Tertiary, AutoSize = true };
    private readonly ThemedLabel elapsedLabel = new() { Tone = LabelTone.Tertiary, AutoSize = true };
    private readonly ThemedLabel watchdogBadge = new() { Tone = LabelTone.Success, Font = Typography.Caption, AutoSize = true, Visible = false, BackColor = Color.Transparent };

    private readonly RoundedPanel onboarding;
    private int activeViewIndex; // 0 = 概览, 1 = 日志

    private RoundedPanel BuildStatusCard()
    {
        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(12),
            TopHighlight = true,
            FillColor = Theme.Current.Surface,
            BorderColor = Theme.Current.Border,
            Padding = new Padding(1),
            Margin = new Padding(0, 0, 0, S(12))
        };

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent, Margin = Fill };
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        statusFooterRow = new RowStyle(SizeType.Absolute, S(44));
        shell.RowStyles.Add(statusFooterRow);

        var topPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(S(18), S(12), S(14), S(8)), Margin = Fill };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, BackColor = Color.Transparent };
        statusGrid = grid;
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(28)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));

        var head = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        statusLabel = new ThemedLabel { Font = Typography.CardTitle, Tone = LabelTone.Primary, Text = "SillyTavern", AutoSize = true, Margin = new Padding(0, S(3), S(8), 0) };
        statusPill = new StatusPill { Margin = new Padding(0, S(2), S(8), 0) };
        watchdogBadge.Margin = new Padding(0, S(4), 0, 0);
        head.Controls.AddRange([statusLabel, statusPill, watchdogBadge]);

        metaLabel = new ThemedLabel
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Tone = LabelTone.Secondary,
            Font = Typography.Meta,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = Fill
        };

        noteLabel = new ThemedLabel
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Tone = LabelTone.Danger,
            Font = Typography.Caption,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Visible = false,
            Margin = Fill
        };

        primaryButton.Variant = ButtonVariant.Accent;
        primaryButton.PreferredHeight = 34;
        primaryButton.AutoSize = true;
        primaryButton.Margin = new Padding(S(10), S(2), 0, 0);
        primaryButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        primaryButton.Click += async (_, _) => await RunPrimaryAsync();

        progressFlow.AutoSize = true;
        progressFlow.WrapContents = false;
        progressFlow.BackColor = Color.Transparent;
        progressFlow.Margin = Fill;
        progressFlow.Anchor = AnchorStyles.Left;
        progressFlow.Visible = false;
        spinner.Margin = new Padding(0, S(5), S(8), 0);
        progressLabel.AutoSize = true;
        progressLabel.Margin = new Padding(0, S(4), S(6), 0);
        elapsedLabel.AutoSize = true;
        elapsedLabel.Margin = new Padding(0, S(4), 0, 0);
        progressFlow.Controls.AddRange([spinner, progressLabel, elapsedLabel]);

        stepProgress.Margin = Fill;
        cancelFlow.AutoSize = true;
        cancelFlow.WrapContents = false;
        cancelFlow.BackColor = Color.Transparent;
        cancelFlow.Margin = Fill;
        cancelFlow.Visible = false;
        cancelMaintenanceButton.Text = "取消";
        cancelMaintenanceButton.Variant = ButtonVariant.Quiet;
        cancelMaintenanceButton.PreferredHeight = 24;
        cancelMaintenanceButton.Font = Typography.Caption;
        cancelMaintenanceButton.Margin = new Padding(0, 0, S(8), 0);
        cancelMaintenanceButton.Click += (_, _) => CancelMaintenance();
        cancelHintLabel.Margin = new Padding(0, S(5), 0, 0);
        cancelFlow.Controls.AddRange([cancelMaintenanceButton, cancelHintLabel]);

        grid.Controls.Add(head, 0, 0);
        grid.Controls.Add(metaLabel, 0, 1);
        grid.Controls.Add(noteLabel, 0, 2);
        grid.Controls.Add(progressFlow, 0, 3);
        grid.Controls.Add(stepProgress, 0, 4);
        grid.Controls.Add(cancelFlow, 0, 5);
        grid.Controls.Add(primaryButton, 1, 0);
        grid.SetRowSpan(primaryButton, 2);
        topPanel.Controls.Add(grid);

        // CardFooter: integrated address picker + copy + contextual secondary actions
        statusFooter = new CardFooterPanel { Dock = DockStyle.Fill, BackColor = Theme.Current.SurfaceFooter, Padding = new Padding(S(16), S(7), S(12), S(7)), Margin = Fill, Radius = 11 };
        statusFooter.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, statusFooter.Width, 0); };

        var footGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        footGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var addrFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Fill,
            Padding = new Padding(0, S(1), 0, 0)
        };
        addressPicker.Dock = DockStyle.None;
        addressPicker.Margin = new Padding(0, 0, S(6), 0);
        addressPicker.Click += (_, _) => ShowAddressMenu();
        copyAddressButton = new ThemedButton
        {
            Variant = ButtonVariant.Secondary,
            IconGlyph = Icons.Copy,
            Text = "复制",
            PreferredHeight = 28,
            Font = Typography.Caption,
            Margin = new Padding(0, 0, S(8), 0),
            AccessibleName = "复制地址"
        };
        copyAddressButton.Click += (_, _) => CopyAddress();
        toolTip.SetToolTip(copyAddressButton, "复制访问地址");
        addressPlaceholder = new ThemedLabel
        {
            Text = "启动服务后自动生成本机与局域网访问地址",
            Font = Typography.Caption,
            Tone = LabelTone.Tertiary,
            Dock = DockStyle.None,
            AutoSize = false,
            Size = new Size(S(280), S(28)),
            TextAlign = ContentAlignment.MiddleLeft,
            Visible = false,
            Margin = Fill
        };
        void LayoutAddressPicker()
        {
            var textWidth = TextRenderer.MeasureText(addressPicker.SelectedText, addressPicker.Font,
                new Size(4000, 100), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            // Match the prototype: the picker hugs its text (up to 340px) and the copy
            // button follows immediately, instead of pinning copy to the far right.
            var chrome = S(10) + S(14) + S(8) + S(10) + S(2);
            var desired = Math.Min(S(340), Math.Max(S(120), textWidth + chrome));
            var available = Math.Max(S(120), addrFlow.ClientSize.Width - copyAddressButton.Width - S(14));
            addressPicker.Size = new Size(Math.Min(desired, available), S(28));
        }
        addressPicker.SelectedTextChanged += (_, _) => LayoutAddressPicker();
        addrFlow.Resize += (_, _) => LayoutAddressPicker();
        addrFlow.Controls.AddRange([addressPicker, copyAddressButton, addressPlaceholder]);
        LayoutAddressPicker();

        statusActions.AutoSize = true;
        statusActions.FlowDirection = FlowDirection.LeftToRight;
        statusActions.WrapContents = false;
        statusActions.BackColor = Color.Transparent;
        statusActions.Margin = Fill;

        footGrid.Controls.Add(addrFlow, 0, 0);
        footGrid.Controls.Add(statusActions, 1, 0);
        statusFooter.Controls.Add(footGrid);

        shell.Controls.Add(topPanel, 0, 0);
        shell.Controls.Add(statusFooter, 0, 1);
        card.Controls.Add(shell);
        return card;
    }

    private RoundedPanel BuildMaintenanceSection()
    {
        maintenanceCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(12),
            TopHighlight = true,
            FillColor = Theme.Current.Surface,
            BorderColor = Theme.Current.Border,
            Padding = new Padding(S(16), S(10), S(14), S(10)),
            Margin = new Padding(0, 0, 0, S(12))
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var info = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent, Margin = Fill };
        info.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));
        info.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new ThemedLabel { Text = "更新与维护", Font = Typography.Section, Tone = LabelTone.Primary, Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Margin = Fill };
        maintenanceSubLabel = new ThemedLabel { Text = "尚未执行过更新", Font = Typography.Caption, Tone = LabelTone.Tertiary, Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Fill };
        info.Controls.Add(title, 0, 0);
        info.Controls.Add(maintenanceSubLabel, 0, 1);

        var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(S(8), S(4), 0, 0) };
        checkUpdateButton = MaintenanceButton("检查更新", Icons.Restart, async (_, _) => await CheckUpdatesAsync());
        updateButton = MaintenanceButton("更新 ST", Icons.Download, async (_, _) => await UpdateAsync());
        repairButton = MaintenanceButton("依赖修复", Icons.Repair, async (_, _) => await RepairAsync());
        updateButton.DangerHover = true;
        repairButton.DangerHover = true;
        toolTip.SetToolTip(updateButton, "更新会停止服务并中断正在进行的聊天");
        toolTip.SetToolTip(repairButton, "依赖修复会停止服务并重新安装生产依赖");
        row.Controls.AddRange([checkUpdateButton, updateButton, repairButton]);

        grid.Controls.Add(info, 0, 0);
        grid.Controls.Add(row, 1, 0);
        maintenanceCard.Controls.Add(grid);
        return maintenanceCard;
    }

    private RoundedPanel BuildMiniLogCard()
    {
        miniLogCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(12),
            TopHighlight = true,
            FillColor = Theme.Current.Surface,
            BorderColor = Theme.Current.Border,
            Padding = new Padding(1),
            Margin = Fill
        };

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent, Margin = Fill };
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        miniLogHeader = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(S(14), 0, S(10), 0), Margin = Fill, ColumnCount = 2, RowCount = 1 };
        miniLogHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        miniLogHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        miniLogHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        miniLogHeader.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, miniLogHeader.Height - 1, miniLogHeader.Width, miniLogHeader.Height - 1); };
        var lbl = new ThemedLabel { Text = "最近日志", Font = Typography.CaptionBold, Tone = LabelTone.Secondary, Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Margin = Fill };
        var expandBtn = new ThemedButton { Text = "展开完整日志 →", Variant = ButtonVariant.Quiet, PreferredHeight = 24, Font = Typography.CaptionBold, Anchor = AnchorStyles.Right, Margin = Fill, TextColorOverride = Theme.Current.Accent };
        expandBtn.Click += (_, _) => SwitchView(1);
        miniLogHeader.Controls.Add(lbl, 0, 0);
        miniLogHeader.Controls.Add(expandBtn, 1, 0);

        miniLogBody = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(S(14), S(6), S(14), S(6)), Cursor = Cursors.Hand, Margin = Fill };
        miniLogBody.Click += (_, _) => SwitchView(1);
        var rowsGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Color.Transparent, Cursor = Cursors.Hand };
        rowsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        for (var i = 0; i < 3; i++)
        {
            rowsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
            var r = new LogPreviewRow
            {
                Dock = DockStyle.Fill,
                Cursor = Cursors.Hand,
                Margin = Fill
            };
            r.Click += (_, _) => SwitchView(1);
            miniLogRows[i] = r;
            rowsGrid.Controls.Add(r, 0, i + 1);
        }
        rowsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        miniLogBody.Controls.Add(rowsGrid);

        shell.Controls.Add(miniLogHeader, 0, 0);
        shell.Controls.Add(miniLogBody, 0, 1);
        miniLogCard.Controls.Add(shell);
        return miniLogCard;
    }

    private ThemedButton MaintenanceButton(string text, string glyph, EventHandler handler)
    {
        var button = new ThemedButton { Text = text, Variant = ButtonVariant.Secondary, IconGlyph = glyph, PreferredHeight = 28, Font = Typography.Caption, Margin = new Padding(0, 0, S(6), 0) };
        button.Click += handler;
        button.AccessibleName = text;
        return button;
    }

    private Panel BuildLogSection()
    {
        var section = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent, Margin = Fill, Visible = false };
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, S(8)));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        logSources.AccessibleName = "日志来源";
        logSources.Items = ["全部", "服务", "TTS", "维护", "管理器"];
        logSources.SelectedIndex = 0;
        logSources.Width = logSources.MeasureWidth();
        logSources.Margin = new Padding(0, S(3), S(8), 0);
        logSources.SelectedIndexChanged += (_, _) => RebuildLog();
        logCount = new PillBadge { Font = Typography.Caption, Visible = false, Margin = new Padding(0, S(8), 0, 0) };
        leftFlow.Controls.AddRange([logSources, logCount]);

        var tools = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        openLogButton = LogIcon(Icons.Folder, "打开日志目录", (_, _) => OpenPath(log.DirectoryPath, create: true), Theme.Current.Warning);
        copyLogButton = LogIcon(Icons.Copy, "复制日志（含完整时间戳）", (_, _) => CopyLog());
        copyDiagButton = LogIcon(Icons.History, "复制诊断信息（版本、状态、最近日志）", (_, _) => CopyDiagnostics());
        pauseButton = LogIcon(Icons.Pause, "暂停滚动", (_, _) => TogglePause());
        searchToggleButton = LogIcon(Icons.Search, "搜索日志", (_, _) => OpenSearchPopup());
        searchToggleButton.Visible = false;
        logSearch.Width = S(186);
        logSearch.Margin = new Padding(0, S(3), S(4), 0);
        logSearch.TextChanged += (_, _) => { logSearchTimer.Stop(); logSearchTimer.Start(); };
        logSearchTimer.Tick += (_, _) => { logSearchTimer.Stop(); RebuildLog(); };
        logSearch.NavigateRequested += forward => NavigateSearch(forward ? 1 : -1);
        tools.Controls.AddRange([openLogButton, copyLogButton, copyDiagButton, pauseButton, searchToggleButton, logSearch]);
        header.Controls.Add(leftFlow, 0, 0);
        header.Controls.Add(tools, 1, 0);

        logSurface = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(12),
            TopHighlight = true,
            Padding = new Padding(S(10), S(10), S(10), S(10)),
            FillColor = Theme.Current.Surface,
            BorderColor = Theme.Current.Border,
            Margin = Fill
        };
        logView.Dock = DockStyle.Fill;
        logView.ScrolledUp += PauseScroll;
        logSurface.Controls.Add(logView);

        logEmptyPanel = new Panel { Size = new Size(S(260), S(92)), BackColor = Color.Transparent, Visible = false };
        logEmptyLabel = new ThemedLabel
        {
            Text = "暂无匹配日志",
            Font = Typography.Body,
            Tone = LabelTone.Tertiary,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Top,
            Height = S(34)
        };
        clearLogFilterButton = new ThemedButton
        {
            Text = "清除筛选",
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 28,
            Font = Typography.Caption,
            Anchor = AnchorStyles.None,
            Size = new Size(S(92), S(28)),
            Location = new Point((logEmptyPanel.Width - S(92)) / 2, S(42))
        };
        clearLogFilterButton.Click += (_, _) =>
        {
            logSources.SelectedIndex = 0;
            logSearch.Clear();
            RebuildLog();
        };
        logEmptyPanel.Controls.AddRange([logEmptyLabel, clearLogFilterButton]);
        logSurface.Controls.Add(logEmptyPanel);

        backToBottom = new ThemedButton
        {
            Text = "回到底部",
            Variant = ButtonVariant.Secondary,
            IconGlyph = Icons.Down,
            PreferredHeight = 28,
            Font = Typography.Caption,
            Visible = false,
            Backdrop = Theme.Current.Surface
        };
        backToBottom.Click += (_, _) => ResumeScroll();
        logSurface.Controls.Add(backToBottom);
        backToBottom.BringToFront();
        logSurface.Resize += (_, _) => { PositionBackToBottom(); PositionLogEmpty(); };

        section.Controls.Add(header, 0, 0);
        section.Controls.Add(logSurface, 0, 2);
        return section;
    }

    private ThemedIconButton LogIcon(string glyph, string tooltip, EventHandler handler, Color? glyphColor = null)
    {
        var button = new ThemedIconButton { Glyph = glyph, GlyphSize = 15, GlyphColorOverride = glyphColor, Margin = new Padding(0, S(2), S(2), 0), Text = tooltip };
        button.AccessibleName = tooltip;
        button.Click += handler;
        toolTip.SetToolTip(button, tooltip);
        return button;
    }

    private RoundedPanel BuildOnboarding()
    {
        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(12),
            TopHighlight = true,
            FillColor = Theme.Current.Surface,
            BorderColor = Theme.Current.Border,
            Padding = new Padding(0),
            Visible = false,
            Margin = Fill
        };

        var content = new Panel { BackColor = Color.Transparent, Size = new Size(S(560), S(252)) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, BackColor = Color.Transparent, Margin = Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(10)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(30)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(8)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(10)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(14)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));

        var badge = new BrandBadge { Anchor = AnchorStyles.None, Size = new Size(S(48), S(48)) };
        var heading = new ThemedLabel
        {
            Text = "欢迎使用 SillyTavern 管理器",
            Font = Typography.Status,
            Tone = LabelTone.Primary,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = Fill
        };
        var description = new ThemedLabel
        {
            Text = "选择已有的 SillyTavern 目录（需包含 server.js）。管理器不会修改你的现有配置，也不会接管外部进程。",
            Font = Typography.Body,
            Tone = LabelTone.Secondary,
            AutoSize = true,
            MaximumSize = new Size(S(440), 0),
            Dock = DockStyle.None,
            Anchor = AnchorStyles.None,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = Fill
        };

        var tags = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent,
            Anchor = AnchorStyles.None,
            Margin = Fill
        };
        tags.Controls.AddRange([
            new TagChip { Text = "托盘后台常驻" },
            new TagChip { Text = "一键更新与看门狗" },
            new TagChip { Text = "独立 IndexTTS-2 语音" }
        ]);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent,
            Anchor = AnchorStyles.None,
            Margin = Fill
        };
        var browse = new ThemedButton { Text = "选择 SillyTavern 目录", Variant = ButtonVariant.Accent, IconGlyph = Icons.Folder, IconColorOverride = Theme.Current.Warning, PreferredHeight = 34, Margin = new Padding(0, 0, S(8), 0) };
        browse.Click += async (_, _) => await ChooseInstallDirectoryAsync();
        var openSettings = new ThemedButton { Text = "打开设置", Variant = ButtonVariant.Secondary, IconGlyph = Icons.Settings, PreferredHeight = 34, Margin = new Padding(0, 0, S(8), 0) };
        openSettings.Click += (_, _) => ShowSettings();
        var viewLog = new ThemedButton { Text = "查看日志", Variant = ButtonVariant.Quiet, PreferredHeight = 34, Margin = new Padding(0, 0, S(8), 0) };
        viewLog.Click += (_, _) => SwitchView(1);
        var learnMore = new ThemedButton { Text = "了解管理器能做什么", Variant = ButtonVariant.Quiet, PreferredHeight = 34, Margin = Fill };
        learnMore.Click += (_, _) => OpenReadme();
        actions.Controls.AddRange([browse, openSettings, viewLog, learnMore]);

        grid.Controls.Add(badge, 0, 0);
        grid.Controls.Add(heading, 0, 2);
        grid.Controls.Add(description, 0, 4);
        grid.Controls.Add(tags, 0, 6);
        grid.Controls.Add(actions, 0, 8);
        content.Controls.Add(grid);
        card.Controls.Add(content);

        void CenterContent()
        {
            var width = Math.Min(S(560), Math.Max(S(360), card.ClientSize.Width - S(48)));
            if (content.Width != width) content.Width = width;
            content.Location = new Point(
                Math.Max(0, (card.ClientSize.Width - content.Width) / 2),
                Math.Max(0, (card.ClientSize.Height - content.Height) / 2));
        }
        card.Resize += (_, _) => CenterContent();
        CenterContent();
        return card;
    }

    private ThemedButton FooterLink(string text, EventHandler handler)
    {
        var button = new ThemedButton { Text = text, Variant = ButtonVariant.Quiet, PreferredHeight = 26, Font = Typography.Caption, Margin = new Padding(0, 0, S(4), 0) };
        button.Click += handler;
        return button;
    }

    private void SetTrayIcon(Color color, bool ttsReady, bool force = false)
    {
        if (!force && color == lastTrayColor && ttsReady == lastTrayTtsReady && activeTrayIcon is not null) return;
        lastTrayColor = color;
        lastTrayTtsReady = ttsReady;
        var size = SystemInformation.SmallIconSize;
        var width = Math.Max(16, size.Width);
        var height = Math.Max(16, size.Height);
        using var bitmap = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using var baseIcon = new Icon(Icon ?? SystemIcons.Application, width, height);
            graphics.DrawIcon(baseIcon, new Rectangle(0, 0, width, height));
        }
        catch { graphics.DrawIcon(SystemIcons.Application, new Rectangle(0, 0, width, height)); }

        // Bottom-right: SillyTavern main service dot
        var dot = Math.Max(5, (int)(width * 0.40f));
        var ring = Math.Max(1, width / 12);
        var x = width - dot - ring * 2 - 1;
        var y = height - dot - ring * 2 - 1;
        using (var outline = new SolidBrush(Color.White))
            graphics.FillEllipse(outline, x, y, dot + ring * 2, dot + ring * 2);
        using (var brush = new SolidBrush(color))
            graphics.FillEllipse(brush, x + ring, y + ring, dot, dot);

        // Top-right: Teal indicator when IndexTTS-2 is ready (GPU VRAM active)
        if (ttsReady)
        {
            var tdot = Math.Max(4, (int)(width * 0.28f));
            var tx = width - tdot - ring * 2 - 1;
            var ty = 1;
            using (var outline = new SolidBrush(Color.White))
                graphics.FillEllipse(outline, tx, ty, tdot + ring * 2, tdot + ring * 2);
            using (var tbrush = new SolidBrush(Color.FromArgb(45, 212, 191)))
                graphics.FillEllipse(tbrush, tx + ring, ty + ring, tdot, tdot);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var transient = Icon.FromHandle(handle);
            var next = (Icon)transient.Clone();
            tray.Icon = next;
            activeTrayIcon?.Dispose();
            activeTrayIcon = next;
        }
        finally { DestroyIcon(handle); }
    }
}
