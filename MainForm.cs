using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;
using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;
using SillyTavernTray.Ui.Dialogs;

namespace SillyTavernTray;

// Core window: services, the constructor that assembles the v3 dual-view workbench
// (概览 | 日志) and TrayFlyoutForm, exclusive-busy orchestration, and lifecycle.
internal sealed partial class MainForm : ThemedForm
{
    private readonly bool autoStarted;
    private readonly EventWaitHandle showSignal;
    private readonly AppSettings settings;
    private readonly AppLog log = new();
    private readonly ServerController server;
    private readonly TtsController tts;
    private readonly MaintenanceService maintenance;
    private readonly ToastHost toast = new();

    private BusyOperation busyOperation;
    private DateTime busySinceUtc = DateTime.MinValue;
    private List<StepState> currentSteps = [];
    private int currentStepIndex;
    private CancellationTokenSource? maintenanceCancel;
    private string branch = "未知";
    private PrimaryActionKind primaryKind;
    private bool configReadFailed;
    private bool reallyClosing, bannerDismissed;
    private volatile bool stopSignalThread;
    private readonly ManualResetEvent stopSignalEvent = new(false);
    private bool hiddenToTray;
    private bool firstTrayHide = true;

    public MainForm(bool autoStarted, EventWaitHandle showSignal)
    {
        this.autoStarted = autoStarted;
        this.showSignal = showSignal;
        settings = AppSettings.Load();
        if (AppSettings.RecoveryNotice is { } recovery) log.Write("管理器", recovery);
        server = new ServerController(settings, log);
        tts = new TtsController(settings, log);
        maintenance = new MaintenanceService(settings, log, server);

        Text = "SillyTavern 管理器";
        Font = Typography.Body;
        StartPosition = FormStartPosition.Manual;
        MaximizeBox = false;
        ShowInTaskbar = false;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
        _ = Handle;
        var scale = DeviceDpi / 96f;
        var area = (Screen.PrimaryScreen ?? Screen.FromControl(this)).WorkingArea;
        var maxWidth = Math.Max(S(320), area.Width - S(24));
        var maxHeight = Math.Max(S(300), area.Height - S(24));
        MinimumSize = new Size(
            Math.Min((int)Math.Round(620 * scale), maxWidth),
            Math.Min((int)Math.Round(480 * scale), maxHeight));
        ClientSize = new Size(
            Math.Min((int)Math.Round(760 * scale), maxWidth),
            Math.Min((int)Math.Round(588 * scale), maxHeight));
        PositionAtBottomRight();
        if (autoStarted) Opacity = 0;

        titleBar = new TitleBar { AppIcon = Icon, Title = "SillyTavern 管理器", Version = "v" + ManagerVersion.Current, ShowViewTabs = true, Height = S(46), Margin = Fill };
        titleBar.SettingsClicked += (_, _) => ShowSettings();
        titleBar.MinimizeClicked += (_, _) => HideToTray();
        titleBar.CloseClicked += (_, _) => HideToTray();
        titleBar.ViewChanged += (_, idx) => SwitchView(idx);

        root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Current.Background };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(36)));
        Controls.Add(root);
        root.Controls.Add(titleBar, 0, 0);

        content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Padding = new Padding(S(18), S(4), S(18), S(12)), Margin = Fill };
        root.Controls.Add(content, 0, 1);

        overviewPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background };
        content.Controls.Add(overviewPanel);

        layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Theme.Current.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));         // 0: Manager update banner
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(124)));    // 1: Hero ST card
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(104)));    // 2: TTS secondary card
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(64)));     // 3: Maintenance compact card
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));        // 4: Mini-log preview
        bannerRow = layout.RowStyles[0];
        overviewPanel.Controls.Add(layout);

        banner = new RoundedPanel { Dock = DockStyle.Fill, Radius = S(10), FillColor = Theme.Current.AccentSoft, BorderColor = Draw.Blend(Theme.Current.Accent, Theme.Current.Border, 0.65f), Padding = new Padding(S(14), S(6), S(8), S(6)), Margin = new Padding(0, 0, 0, S(10)), Visible = false };
        bannerLabel = new ThemedLabel { Tone = LabelTone.Primary, Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
        bannerAction = new ThemedButton { Text = "立即重启并更新", Variant = ButtonVariant.Accent, PreferredHeight = 26, Font = Typography.Caption, IconGlyph = Icons.Power, Backdrop = Theme.Current.AccentSoft, Margin = new Padding(0, S(1), S(4), 0) };
        bannerAction.Click += async (_, _) => await ExitAsync(restartAfterInstall: true);
        bannerClose = new ThemedIconButton { Glyph = Icons.Close, GlyphSize = 12, Size = new Size(S(26), S(26)), Backdrop = Theme.Current.AccentSoft, Text = "忽略管理器更新提示" };
        bannerClose.AccessibleName = "忽略管理器更新提示";
        bannerClose.Click += (_, _) => { bannerDismissed = true; UpdateDisplay(); };
        var bannerGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        bannerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bannerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bannerGrid.Controls.Add(bannerLabel, 0, 0);
        bannerGrid.Controls.Add(bannerAction, 1, 0);
        bannerGrid.Controls.Add(bannerClose, 2, 0);
        banner.Controls.Add(bannerGrid);
        layout.Controls.Add(banner, 0, 0);

        statusCard = BuildStatusCard();
        layout.Controls.Add(statusCard, 0, 1);

        ttsCard = BuildTtsCard();
        layout.Controls.Add(ttsCard, 0, 2);

        layout.Controls.Add(BuildMaintenanceSection(), 0, 3);
        layout.Controls.Add(BuildMiniLogCard(), 0, 4);

        onboarding = BuildOnboarding();
        overviewPanel.Controls.Add(onboarding);
        onboarding.BringToFront();

        logSection = BuildLogSection();
        content.Controls.Add(logSection);

        footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Margin = Fill };
        footer.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        var footerGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(S(14), 0, S(14), 0), Margin = Fill };
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var footerLinks = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, S(4), 0, 0) };
        footerLinks.Controls.Add(FooterLink("日志目录", (_, _) => OpenPath(log.DirectoryPath, create: true)));
        footerLinks.Controls.Add(FooterLink("打开配置", (_, _) => OpenPath(Path.Combine(settings.InstallDirectory, "config.yaml"))));
        footerLinks.Controls.Add(FooterLink("数据目录", (_, _) => OpenPath(server.Config?.DataRoot ?? Path.Combine(settings.InstallDirectory, "data"))));
        var footerRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, S(4), 0, 0) };
        var diagLink = FooterLink("复制诊断", (_, _) => CopyDiagnostics());
        var quitButton = new ThemedButton { Text = "退出程序", Variant = ButtonVariant.Quiet, PreferredHeight = 26, Font = Typography.Caption, DangerHover = true, Margin = new Padding(0) };
        quitButton.Click += async (_, _) => await ExitAsync();
        footerRight.Controls.AddRange([diagLink, quitButton]);
        footerGrid.Controls.Add(footerLinks, 0, 0);
        footerGrid.Controls.Add(footerRight, 1, 0);
        footer.Controls.Add(footerGrid);
        root.Controls.Add(footer, 0, 2);

        toast.Parent = this;
        Controls.Add(toast);
        toast.BringToFront();

        // v3 True Rounded Tray Flyout
        CreateTrayFlyout();
        trayClickTimer.Tick += (_, _) =>
        {
            trayClickTimer.Stop();
            ToggleTrayFlyout();
        };

        tray = new NotifyIcon { Visible = true, Text = "SillyTavern 管理器" };
        tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                trayClickTimer.Stop();
                ToggleTrayFlyout();
            }
            else if (e.Button == MouseButtons.Left)
            {
                // NotifyIcon may raise DoubleClick before the second MouseUp. Suppress
                // that trailing MouseUp so a double-click never flashes the flyout.
                if (DateTime.UtcNow - lastTrayDoubleClickUtc < TimeSpan.FromMilliseconds(400)) return;
                trayClickTimer.Stop();
                trayClickTimer.Start();
            }
        };
        tray.DoubleClick += (_, _) =>
        {
            lastTrayDoubleClickUtc = DateTime.UtcNow;
            trayClickTimer.Stop();
            trayFlyout.HideFlyout();
            RestoreWindow();
        };
        SetTrayIcon(TrayStatus.ColorFor(StatusTone.Stopped), ttsReady: false, force: true);

        logLines.AddRange(log.ReadRecent(2000));
        log.LineWritten += OnLogLine;
        server.Changed += OnServerChanged;
        tts.Changed += OnTtsChanged;
        server.Notice += message => TryUi(() => Notify("SillyTavern 启动缓慢", message));
        PendingManagerUpdateStore.Changed += OnPendingUpdateStoreChanged;
        maintenance.StepChanged += (index, status, _) => TryUi(() => OnStepChanged(index, status));
        logTimer.Tick += (_, _) => FlushLogQueue();
        logTimer.Start();
        busyTimer.Tick += (_, _) => UpdateBusyElapsed();
        busyTimer.Start();
        watchdogTimer.Tick += (_, _) => CheckWatchdog();
        watchdogTimer.Start();
        managerUpdateTimer.Tick += async (_, _) => await CheckManagerUpdateAsync(manual: false);
        RebuildLog();
        UpdateDisplay();
        UpdateTtsDisplay();
        statusLabel.LiveSetting = AutomationLiveSetting.Polite;
        progressLabel.LiveSetting = AutomationLiveSetting.Polite;

        Shown += async (_, _) =>
        {
            PositionAtBottomRight();
            PositionToast();
            if (autoStarted) { HideToTray(); Opacity = 1; }
            await InitializeAsync();
            if (settings.AutoUpdateManager)
            {
                managerUpdateTimer.Start();
                try { await Task.Delay(TimeSpan.FromSeconds(5), managerUpdateLifetime.Token); await CheckManagerUpdateAsync(manual: false); }
                catch (OperationCanceledException) { }
            }
        };
        Resize += (_, _) => { PositionToast(); UpdateCompactMode(); if (WindowState == FormWindowState.Minimized) HideToTray(); };
        _ = Task.Run(() =>
        {
            WaitHandle[] handles = [showSignal, stopSignalEvent];
            while (!stopSignalThread)
            {
                try
                {
                    if (WaitHandle.WaitAny(handles) != 0) break;
                    if (stopSignalThread) break;
                    TryUi(RestoreWindow);
                }
                catch (ObjectDisposedException) { break; }
            }
        });
    }

    private void CreateTrayFlyout()
    {
        var previous = trayFlyout;
        trayFlyout = new TrayFlyoutForm(Icon);
        WireTrayFlyout();
        if (previous is { IsDisposed: false }) previous.Dispose();
    }

    private void WireTrayFlyout()
    {
        trayFlyout.OpenMainRequested += RestoreWindow;
        trayFlyout.OpenSettingsRequested += () => { RestoreWindow(); ShowSettings(); };
        trayFlyout.StPrimaryRequested += async () =>
        {
            if (CurrentConfiguration() == ConfigurationState.Unconfigured)
            {
                trayFlyout.HideFlyout();
                RestoreWindow();
                ShowSettings(SettingsTab.General);
                return;
            }
            await RunPrimaryAsync();
        };
        trayFlyout.StStopRequested += async () => { if (server.HasOwnedProcess) await StartOrStopAsync(); };
        trayFlyout.StRestartRequested += async () => await RestartAsync();
        trayFlyout.CopyStAddressRequested += TryCopyAddress;
        trayFlyout.TtsToggleRequested += async () =>
        {
            if (!tts.HasOwnedProcess && TtsController.ValidateConfiguration(settings) is not null)
            {
                trayFlyout.HideFlyout();
                RestoreWindow();
            }
            await ToggleTtsAsync();
        };
        trayFlyout.TtsRestartRequested += async () => await RestartTtsAsync();
        trayFlyout.CopyTtsEndpointRequested += () => TryCopyTtsEndpoint(showToast: false);
        trayFlyout.OpenTtsVoicesRequested += () => { trayFlyout.HideFlyout(); OpenTtsVoicesDirectory(); };
        trayFlyout.CheckUpdatesRequested += async () => { RestoreWindow(); await CheckUpdatesAsync(); };
        trayFlyout.RepairRequested += async () => { RestoreWindow(); await RepairAsync(); };
        trayFlyout.CopyDiagnosticsRequested += () => TryCopyDiagnostics(showToast: false);
        trayFlyout.CheckManagerUpdateRequested += async () => { RestoreWindow(); await CheckManagerUpdateAsync(manual: true); };
        trayFlyout.RestartAndUpdateRequested += async () => await ExitAsync(restartAfterInstall: true);
        trayFlyout.ExitRequested += async () => await ExitAsync();
    }

    private void ToggleTrayFlyout()
    {
        if (trayFlyout.Visible || trayFlyout.WasJustHidden)
        {
            trayFlyout.HideFlyout();
            return;
        }
        if (trayFlyout.NeedsDpiRebuild)
        {
            trayFlyout.HideFlyout();
            CreateTrayFlyout();
        }
        SyncTrayFlyout();
        trayFlyout.ShowNearTray();
        // The target monitor can report a different DPI only after the first Show.
        if (trayFlyout.NeedsDpiRebuild)
        {
            trayFlyout.HideFlyout();
            CreateTrayFlyout();
            SyncTrayFlyout();
            trayFlyout.ShowNearTray();
        }
    }

    private void SwitchView(int index)
    {
        activeViewIndex = Math.Clamp(index, 0, 1);
        titleBar.SelectedViewIndex = activeViewIndex;
        overviewPanel.Visible = activeViewIndex == 0;
        logSection.Visible = activeViewIndex == 1;
        if (activeViewIndex == 1)
        {
            titleBar.LogUnread = false;
            RebuildLog();
        }
    }

    private int S(int logical) => Draw.Scale(this, logical);
    private static readonly Padding Fill = new(0);

    private async Task InitializeAsync()
    {
        var pending = ReadPendingUpdate();
        if (pending is { Failed: true })
        {
            log.Write("管理器更新", "上次自动安装失败，可从托盘手动检查管理器更新后重试。");
            Notify("管理器更新未安装", "请查看日志，或从托盘手动检查管理器更新。");
        }
        if (settings.StartTtsOnLaunch) _ = StartTtsOnLaunchAsync();
        if (CurrentConfiguration() == ConfigurationState.Unconfigured)
        {
            configReadFailed = false;
            UpdateDisplay();
            return;
        }
        await RunExclusiveAsync(BusyOperation.ReadingConfig, async () =>
        {
            var branchTask = maintenance.GetBranchAsync();
            if (settings.StartServerOnLaunch) await server.StartAsync(autoStarted);
            else await server.RefreshConfigAsync();
            branch = await branchTask;
        }, showErrors: !autoStarted);
        UpdateDisplay();
    }

    private async Task RunExclusiveAsync(BusyOperation operation, Func<Task> action, bool showErrors = true)
    {
        if (busyOperation != BusyOperation.None || reallyClosing) return;
        busyOperation = operation;
        busySinceUtc = DateTime.UtcNow;
        if (operation is BusyOperation.Updating or BusyOperation.Repairing) maintenanceCancel = new CancellationTokenSource();
        UpdateDisplay();
        try
        {
            await action();
            if (operation == BusyOperation.ReadingConfig) configReadFailed = false;
            if (operation is BusyOperation.Updating or BusyOperation.Repairing)
                lastMaintenance = (operation == BusyOperation.Updating ? "更新完成" : "依赖修复完成", DateTime.Now);
        }
        catch (OperationCanceledException ex)
        {
            var userCancelled = maintenanceCancel is { IsCancellationRequested: true };
            var message = userCancelled
                ? operation == BusyOperation.Updating ? "已取消更新" : operation == BusyOperation.Repairing ? "已取消修复" : "操作已取消"
                : ex.Message;
            log.Write("管理器", message);
            if (showErrors) ShowToast(message, ToastKind.Info);
        }
        catch (Exception ex)
        {
            log.Write("管理器", ex.Message);
            if (operation == BusyOperation.ReadingConfig && server.Config is null) configReadFailed = true;
            if (showErrors) ShowToast(ex.Message, ToastKind.Warning);
            else Notify("SillyTavern 启动失败", ex.Message);
        }
        finally
        {
            busyOperation = BusyOperation.None;
            currentSteps = [];
            currentStepIndex = 0;
            maintenanceCancel?.Dispose();
            maintenanceCancel = null;
            if (!IsDisposed) UpdateDisplay();
        }
    }

    private async Task ExitAsync(bool restartAfterInstall = false)
    {
        if (busyOperation != BusyOperation.None)
        {
            var cancellable = busyOperation is BusyOperation.Updating or BusyOperation.Repairing
                && currentStepIndex == 0
                && maintenanceCancel is { IsCancellationRequested: false };
            if (!cancellable)
            {
                ShowToast("请等待当前操作结束后再退出。", ToastKind.Info);
                return;
            }
            if (!ConfirmDialog.AskConfirm(this, "退出程序",
                "将取消当前的维护操作并退出。\n若服务正在运行，退出前会先停止服务。", "取消并退出", danger: true)) return;
            maintenanceCancel?.Cancel();
            for (var i = 0; i < 300 && busyOperation != BusyOperation.None; i++) await Task.Delay(100);
            if (busyOperation != BusyOperation.None)
            {
                ShowToast("当前操作尚未结束，请稍后再退出。", ToastKind.Warning);
                return;
            }
        }
        var canClose = false;
        await RunExclusiveAsync(BusyOperation.Exiting, async () =>
        {
            if (tts.HasOwnedProcess) await tts.StopAsync();
            canClose = !server.HasOwnedProcess || await server.StopAsync(AskStopDecisionAsync);
        });
        if (!canClose) return;
        managerUpdateLifetime.Cancel();
        var updateReady = managerUpdates is null || await managerUpdates.PrepareForExitAsync();
        if (updateReady) ManagerUpdateInstaller.TryLaunch(restart: restartAfterInstall, autostart: false);
        reallyClosing = true;
        Close();
    }

    private void ShowSettings(SettingsTab initialTab = SettingsTab.General)
    {
        if (busyOperation != BusyOperation.None) return;
        using var dialog = new SettingsForm(settings, server.HasOwnedProcess, () => server.HasOwnedProcess, initialTab);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        ShowToast("设置已保存", ToastKind.Success);
        if (settings.AutoUpdateManager) { managerUpdateTimer.Start(); _ = CheckManagerUpdateAsync(manual: false); }
        else
        {
            managerUpdateTimer.Stop();
            autoUpdateCheck.Cancel();
            autoUpdateCheck = new CancellationTokenSource();
        }
        _ = RefreshEnvironmentAsync();
        UpdateTtsDisplay();
    }

    private ConfigurationState CurrentConfiguration()
    {
        if (server.Config is not null) return ConfigurationState.Configured;
        var directory = settings.InstallDirectory;
        if (string.IsNullOrWhiteSpace(directory) || !File.Exists(Path.Combine(directory, "server.js")))
            return ConfigurationState.Unconfigured;
        if (configReadFailed) return ConfigurationState.Error;
        return ConfigurationState.Pending;
    }

    private void PositionAtBottomRight()
    {
        var area = (Screen.PrimaryScreen ?? Screen.FromControl(this)).WorkingArea;
        Location = new Point(Math.Max(area.Left, area.Right - Width - S(12)), Math.Max(area.Top, area.Bottom - Height - S(12)));
    }

    private void HideToTray()
    {
        hiddenToTray = true;
        logTimer.Interval = TrayFlushInterval;
        Hide();
        WindowState = FormWindowState.Normal;
        if (firstTrayHide && !autoStarted)
        {
            firstTrayHide = false;
            tray.BalloonTipTitle = "SillyTavern 管理器仍在后台运行";
            tray.BalloonTipText = "窗口已收起到系统托盘，单击可快速控制，双击打开主窗口；服务不受影响。";
            tray.ShowBalloonTip(3000);
        }
    }

    private void RestoreWindow()
    {
        if (IsDisposed) return;
        trayFlyout.HideFlyout();
        var wasHidden = hiddenToTray;
        hiddenToTray = false;
        logTimer.Interval = ActiveFlushInterval;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        PositionToast();
        if (wasHidden) RebuildLog();
    }

    private void TryUi(Action action)
    {
        if (!IsDisposed && IsHandleCreated) try { BeginInvoke(action); } catch (InvalidOperationException) { }
    }

    private void ShowToast(string text, ToastKind kind)
    {
        if (IsDisposed) return;
        if (Visible)
        {
            toast.Show(text, kind);
            PositionToast();
        }
        else Notify("SillyTavern 管理器", text);
    }

    private void Notify(string title, string text)
    {
        tray.BalloonTipTitle = title;
        tray.BalloonTipText = text;
        tray.ShowBalloonTip(5000);
    }

    private void PositionToast()
    {
        if (toast is null || toast.Width <= 0) return;
        toast.Location = new Point(
            Math.Max(S(8), ClientSize.Width - toast.Width - S(16)),
            titleBar.Bottom + S(8));
    }

    private void OpenPath(string path, bool create = false)
    {
        try
        {
            if (create) Directory.CreateDirectory(path);
            if (!path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !File.Exists(path) && !Directory.Exists(path))
                throw new FileNotFoundException("路径不存在。", path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { ShowToast("无法打开：" + ex.Message, ToastKind.Warning); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (activeViewIndex == 1 && logSearch.ContainsFocus) { logSearch.Clear(); return true; }
            HideToTray();
            return true;
        }
        if (keyData == (Keys.Control | Keys.D1)) { SwitchView(0); return true; }
        if (keyData == (Keys.Control | Keys.D2) || keyData == (Keys.Control | Keys.L)) { SwitchView(1); return true; }
        if (keyData == (Keys.Control | Keys.F))
        {
            SwitchView(1);
            if (compactMode) OpenSearchPopup();
            else logSearch.FocusInput();
            return true;
        }
        if (keyData == (Keys.Control | Keys.End) && activeViewIndex == 1) { ResumeScroll(); return true; }
        if (keyData == Keys.F5) { _ = RefreshEnvironmentAsync(); return true; }
        if (keyData == (Keys.Control | Keys.Oemcomma)) { ShowSettings(); return true; }
        if (keyData == Keys.Enter)
        {
            var focused = Control.FromHandle(GetFocus());
            if (focused is not null && focused != this) return base.ProcessCmdKey(ref msg, keyData);
            if (activeViewIndex == 0 && primaryButton.Visible && primaryButton.Enabled)
            {
                primaryButton.PerformClick();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, ref Point position);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!reallyClosing && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); return; }
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing or CloseReason.ApplicationExitCall)
        {
            tts.EmergencyStopSync();
            server.EmergencyStopSync();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stopSignalThread = true;
            try { stopSignalEvent.Set(); } catch (ObjectDisposedException) { }
            logTimer.Stop(); logTimer.Dispose();
            logSearchTimer.Stop(); logSearchTimer.Dispose();
            watchdogTimer.Stop(); watchdogTimer.Dispose();
            managerUpdateTimer.Stop(); managerUpdateTimer.Dispose();
            busyTimer.Stop(); busyTimer.Dispose();
            trayClickTimer.Stop(); trayClickTimer.Dispose();
            if (searchPopup is { IsDisposed: false }) searchPopup.Dispose();
            if (!trayFlyout.IsDisposed) trayFlyout.Dispose();
            maintenanceCancel?.Dispose();
            managerUpdateLifetime.Cancel(); autoUpdateCheck.Cancel(); managerUpdates?.Dispose();
            log.LineWritten -= OnLogLine; server.Changed -= OnServerChanged; tts.Changed -= OnTtsChanged; PendingManagerUpdateStore.Changed -= OnPendingUpdateStoreChanged;
            tray.Visible = false; tray.Dispose(); activeTrayIcon?.Dispose(); toolTip.Dispose();
            stopSignalEvent.Dispose();
        }
        base.Dispose(disposing);
    }
}
