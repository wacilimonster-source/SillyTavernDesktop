using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray;

// Status card rendering: UpdateDisplay maps app state onto the v3 Hero card,
// compact maintenance card, onboarding card, tray flyout, and dual-dot tray icon.
internal sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer busyTimer = new() { Interval = 1000 };
    private bool compactMode;
    private (int ProcessId, string Name)? occupierInfo;
    private DateTime occupierQueriedUtc = DateTime.MinValue;
    private IReadOnlyList<ViewAction>? lastActionSet;
    private StatusTone? lastActionTone;
    private string? lastTrayText;
    private StatusTone lastMainTone = StatusTone.Stopped;
    private string lastMainTitle = "已停止";
    private string lastMainMeta = "";

    private (int ProcessId, string Name)? QueryOccupier(int port)
    {
        if (DateTime.UtcNow - occupierQueriedUtc > TimeSpan.FromSeconds(5))
        {
            occupierQueriedUtc = DateTime.UtcNow;
            occupierInfo = ServerController.FindPortOwner(port);
        }
        return occupierInfo;
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
        if (duration < TimeSpan.FromMinutes(1)) return "刚刚启动";
        if (duration < TimeSpan.FromHours(1)) return $"{(int)duration.TotalMinutes} 分钟";
        if (duration < TimeSpan.FromDays(1)) return $"{(int)duration.TotalHours} 小时 {duration.Minutes} 分";
        return $"{(int)duration.TotalDays} 天 {(int)duration.Hours} 小时";
    }

    /// <summary>Compact uptime for the tray flyout, matching the prototype's 2h14m form.</summary>
    private static string FormatCompactDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
        if (duration < TimeSpan.FromMinutes(1)) return "刚刚";
        if (duration < TimeSpan.FromHours(1)) return $"{(int)duration.TotalMinutes}m";
        if (duration < TimeSpan.FromDays(1)) return $"{(int)duration.TotalHours}h{duration.Minutes}m";
        return $"{(int)duration.TotalDays}d{duration.Hours}h";
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        var seconds = Math.Max(0, (int)elapsed.TotalSeconds);
        return seconds < 60 ? $"已等待 {seconds} 秒" : $"已等待 {seconds / 60} 分 {seconds % 60} 秒";
    }

    private void UpdateDisplay()
    {
        if (IsDisposed) return;
        var p = Theme.Current;
        var configuration = CurrentConfiguration();
        var config = server.Config;
        var securityWord = config is null ? "" : config.BasicAuth || config.UserAccounts ? "认证开" : config.Whitelist ? "认证未开" : "无访问限制";
        string metadata;
        if (config is not null)
        {
            metadata = $"ST {config.Version} · {branch} · 端口 {config.Port} · {securityWord}";
            if (server.State == ServerState.Running && runningSinceUtc is { } since)
                metadata += " · 已运行 " + FormatDuration(DateTime.UtcNow - since);
            if (server.State == ServerState.Failed)
            {
                if (server.LastExitCode is { } code) metadata += $" · 退出码 {code}";
                if (lastRunDuration is { } duration) metadata += " · 已运行 " + FormatDuration(duration);
            }
            if (server.State == ServerState.Occupied && QueryOccupier(config.Port) is { } owner)
                metadata += $" · 占用进程 {owner.Name} (PID {owner.ProcessId})";
        }
        else metadata = $"管理器 {ManagerVersion.Current} · 等待读取 ST 配置";

        var stateDetail = server.State == ServerState.Occupied
            ? "若为上次异常退出留下的服务，可结束该进程后点「重新检测」。管理器不会结束或接管其他进程。"
            : server.Detail;
        var canCancel = maintenanceCancel is { IsCancellationRequested: false } && currentStepIndex == 0;
        var state = AppStateFactory.Compute(server.State, server.HasOwnedProcess, busyOperation, configuration, stateDetail, metadata,
            currentSteps, canCancel);

        lastMainTone = state.Tone;
        lastMainTitle = state.Title;
        lastMainMeta = metadata;

        // v3 Fluent Hero Card: pure Surface fill + 3px left semantic accent bar + StatusPill
        statusCard.FillColor = p.Surface;
        statusCard.BorderColor = p.Border;
        statusCard.AccentBarColor = p.ToneColor(state.Tone);
        statusCard.Invalidate();
        statusPill.ApplyTone(state.Tone, state.Title);
        metaLabel.Text = state.Metadata;

        var hasNote = !string.IsNullOrWhiteSpace(state.Note);
        noteLabel.Visible = hasNote;
        if (hasNote)
        {
            noteLabel.Text = state.Note;
            noteLabel.Tone = state.Tone == StatusTone.Error ? LabelTone.Danger : LabelTone.Warning;
        }

        // Watchdog badge
        var showBadge = !state.OnboardingVisible && WatchdogBadgeActive &&
                        server.State is ServerState.Running or ServerState.Failed && busyOperation == BusyOperation.None;
        watchdogBadge.Visible = showBadge;
        if (showBadge)
        {
            watchdogBadge.Text = "· 看门狗 " + lastWatchdogRestartAt!.Value.ToString("HH:mm") + " 自动重启";
            var paused = watchdogPausedUntilUtc > DateTime.UtcNow;
            toolTip.SetToolTip(watchdogBadge,
                $"本次会话第 {watchdogRestartCount} 次自动重启；最近 {lastWatchdogRestartAt.Value:HH:mm:ss}。" +
                (paused ? "连续超限，自动重启已暂停 10 分钟。" : ""));
        }

        // Dynamic Hero Card row heights
        var showSteps = state.ShowProgress && state.Steps is { Count: > 0 };
        var showCancel = state.ShowProgress && busyOperation is BusyOperation.Updating or BusyOperation.Repairing;
        statusGrid.RowStyles[2].Height = hasNote ? S(20) : 0;
        statusGrid.RowStyles[3].Height = state.ShowProgress ? S(26) : 0;
        statusGrid.RowStyles[4].Height = showSteps ? S(30) : 0;
        statusGrid.RowStyles[5].Height = showCancel ? S(26) : 0;

        statusFooter.Visible = !state.ShowProgress;
        statusFooterRow.Height = state.ShowProgress ? 0 : S(44);
        var cardHeight = (state.ShowProgress ? S(80) : S(124))
            + (hasNote ? S(20) : 0)
            + (state.ShowProgress ? S(26) : 0)
            + (showSteps ? S(30) : 0)
            + (showCancel ? S(26) : 0);
        layout.RowStyles[1].Height = cardHeight;

        progressFlow.Visible = state.ShowProgress;
        progressLabel.Text = state.ProgressLabel.TrimEnd('…');
        UpdateBusyElapsed();
        if (showSteps && state.Steps is { } steps) stepProgress.SetSteps(steps);
        stepProgress.Visible = showSteps;
        cancelFlow.Visible = showCancel;
        if (showCancel)
        {
            cancelMaintenanceButton.Enabled = canCancel;
            cancelHintLabel.Text = canCancel ? "预检阶段可取消" : "此阶段无法安全取消（npm 半安装会损坏 node_modules）";
            toolTip.SetToolTip(cancelMaintenanceButton, canCancel ? "取消本次维护" : "此阶段无法安全取消（npm 半安装会损坏 node_modules）");
        }

        primaryKind = state.PrimaryKind;
        primaryButton.Backdrop = p.Surface;
        primaryButton.Visible = !state.ShowProgress && state.PrimaryKind != PrimaryActionKind.None;
        if (primaryButton.Visible)
        {
            primaryButton.Text = state.PrimaryLabel;
            primaryButton.IconGlyph = state.PrimaryIcon;
            primaryButton.AccessibleName = state.PrimaryLabel;
            primaryButton.Size = primaryButton.GetPreferredSize(Size.Empty);
        }

        // CardFooter address + actions
        statusFooter.BackColor = p.SurfaceFooter;
        var addressEnabled = state.AddressEnabled;
        addressPicker.Visible = addressEnabled;
        copyAddressButton.Visible = addressEnabled;
        addressPlaceholder.Visible = !addressEnabled;
        addressPicker.Enabled = addressEnabled;
        copyAddressButton.Enabled = addressEnabled;
        UpdateAddressText();
        if (addressEnabled) PopulateAddresses();
        RebuildStatusActions(state, p);

        // Maintenance card
        var maintenanceEnabled = busyOperation == BusyOperation.None && configuration is ConfigurationState.Configured or ConfigurationState.Pending;
        checkUpdateButton.Enabled = updateButton.Enabled = repairButton.Enabled = maintenanceEnabled;
        if (lastMaintenance is { } lm)
            maintenanceSubLabel.Text = $"上次维护：{lm.Kind}（{lm.Time:MM-dd HH:mm}）";

        // Onboarding vs normal overview
        var showOnboarding = state.OnboardingVisible;
        onboarding.Visible = showOnboarding;
        layout.Visible = !showOnboarding;

        // Pending manager update banner
        var pending = ReadPendingUpdate();
        var showBanner = pending is { Failed: false } && !bannerDismissed && busyOperation == BusyOperation.None;
        if (bannerRow is not null)
        {
            bannerRow.Height = showBanner ? S(50) : 0;
            banner.Visible = showBanner;
            if (showBanner)
            {
                bannerLabel.Text = $"管理器 {pending!.Version} 已就绪，退出时自动安装";
                bannerAction.Enabled = busyOperation == BusyOperation.None;
            }
            layout.PerformLayout();
        }

        var ttsHint = tts.State == TtsState.Ready ? $" · TTS 就绪(:{tts.ActivePort})" : "";
        var trayText = $"SillyTavern {state.Title}" + (config?.Port is int port ? $"(:{port})" : "") + ttsHint;
        if (trayText.Length > 63) trayText = trayText[..63];
        if (trayText != lastTrayText) { tray.Text = trayText; lastTrayText = trayText; }
        SetTrayIcon(TrayStatus.ColorFor(state.Tone), tts.State == TtsState.Ready);
        pauseButton.Glyph = pausedScroll ? Icons.Play : Icons.Pause;
        UpdateCompactMode();
        PositionBackToBottom();
        SyncTrayFlyout();
    }

    private void RebuildStatusActions(AppViewState state, Palette p)
    {
        if (lastActionTone == state.Tone && lastActionSet is not null && lastActionSet.SequenceEqual(state.Actions)) return;
        lastActionTone = state.Tone;
        lastActionSet = state.Actions;
        foreach (Control control in statusActions.Controls) control.Dispose();
        statusActions.Controls.Clear();
        foreach (var action in state.Actions)
        {
            if (action.Kind == ViewActionKind.OpenServer && !action.Enabled) continue;
            var button = new ThemedButton
            {
                Text = action.Label,
                IconGlyph = action.Icon,
                Variant = ButtonVariant.Quiet,
                PreferredHeight = 28,
                Font = Typography.Caption,
                DangerHover = action.Danger,
                Enabled = action.Enabled,
                Margin = new Padding(S(2), 0, 0, 0)
            };
            button.Click += async (_, _) => await HandleActionAsync(action.Kind);
            button.AccessibleName = action.Label;
            statusActions.Controls.Add(button);
        }
    }

    private void SyncTrayFlyout()
    {
        if (trayFlyout is null || trayFlyout.IsDisposed) return;
        var config = server.Config;
        var configuration = CurrentConfiguration();
        var stRunning = server.HasOwnedProcess || server.State == ServerState.Running;
        var stBusy = busyOperation != BusyOperation.None || server.State is ServerState.Starting or ServerState.Stopping;
        var stPrimary = configuration == ConfigurationState.Unconfigured
            ? "去配置"
            : configuration == ConfigurationState.Error
                ? "重新读取"
                : server.State == ServerState.Occupied
                    ? "重新检测"
                    : server.State == ServerState.Failed
                        ? "启动服务"
                        : stRunning ? "打开网页" : "启动";
        var addrDisplay = addressItems.Count > 0 && selectedAddress < addressItems.Count
            ? addressItems[selectedAddress].Url.Replace("http://", "").Replace("https://", "").TrimEnd('/')
            : config?.LocalUrl.Replace("http://", "").Replace("https://", "").TrimEnd('/') ?? "127.0.0.1:8000";

        var ttsTone = tts.State switch
        {
            TtsState.Ready => StatusTone.Running,
            TtsState.Starting or TtsState.Loading or TtsState.Stopping => StatusTone.Busy,
            TtsState.Failed or TtsState.Occupied => StatusTone.Error,
            _ => StatusTone.Stopped
        };
        var ttsConfigured = TtsController.ValidateConfiguration(settings) is null;
        var ttsLabel = tts.State switch
        {
            TtsState.Ready => "已就绪",
            TtsState.Loading => "加载中",
            TtsState.Starting => "启动中",
            TtsState.Stopping => "停止中",
            TtsState.Occupied => "端口占用",
            TtsState.Failed => "异常",
            _ => ttsConfigured ? "已停止" : "未配置"
        };
        var ttsSub = tts.State == TtsState.Ready && tts.Health is { } h
            ? $"{h.Device} · {(h.Fp16 ? "FP16" : "FP32")} · {h.VoicesCount} 音色"
            : tts.State == TtsState.Stopped
                ? (ttsConfigured ? "已停止 · 显存已释放" : "尚未配置目录或 Python")
                : tts.Detail;

        var pending = ReadPendingUpdate();
        var pendingVer = pending is { Failed: false } ? pending.Version : null;
        var canMaintain = busyOperation == BusyOperation.None && CurrentConfiguration() is ConfigurationState.Configured or ConfigurationState.Pending;
        var canCheckManagerUpdate = busyOperation != BusyOperation.Exiting && !reallyClosing;
        var ttsCanToggle = !ttsBusy && tts.State != TtsState.Stopping && !reallyClosing;

        trayFlyout.UpdateState(new TrayFlyoutSnapshot(
            StTone: lastMainTone,
            StStatusLabel: lastMainTitle,
            StPortText: config is not null ? $":{config.Port}" : "",
            StSubtext: stRunning && runningSinceUtc is { } since ? $"ST {config?.Version} · 已运行 {FormatCompactDuration(DateTime.UtcNow - since)}" : lastMainMeta,
            StRunning: stRunning,
            StBusy: stBusy,
            StPrimaryLabel: stPrimary,
            StAddressDisplay: addrDisplay,
            TtsTone: ttsTone,
            TtsStatusLabel: ttsLabel,
            TtsSubtext: ttsSub,
            TtsReady: tts.State == TtsState.Ready,
            TtsHasProcess: tts.HasOwnedProcess,
            TtsConfigured: ttsConfigured,
            TtsCanToggle: ttsCanToggle,
            TtsEndpointDisplay: tts.EndpointUrl.Replace("http://", "").Replace("https://", ""),
            CanMaintain: canMaintain,
            CanCheckManagerUpdate: canCheckManagerUpdate,
            PendingManagerVersion: pendingVer));
    }

    private void UpdateBusyElapsed()
    {
        if (busyOperation == BusyOperation.None || !progressFlow.Visible || hiddenToTray)
        {
            elapsedLabel.Text = "";
            return;
        }
        var elapsed = DateTime.UtcNow - busySinceUtc;
        elapsedLabel.Text = elapsed < TimeSpan.FromSeconds(1) ? "" : "· " + FormatElapsed(elapsed);
    }

    private void UpdateCompactMode()
    {
        var compact = Width < S(680);
        if (compact == compactMode) return;
        compactMode = compact;
        logSearch.Visible = !compact;
        searchToggleButton.Visible = compact;
        checkUpdateButton.Text = compact ? "检查" : "检查更新";
        updateButton.Text = compact ? "更新" : "更新 ST";
        repairButton.Text = compact ? "修复" : "依赖修复";
    }
}
