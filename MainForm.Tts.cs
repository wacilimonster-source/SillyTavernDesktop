using System.Runtime.InteropServices;
using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray;

// Local IndexTTS-2 voice service card (v3 unified Fluent card style) and independent start/stop actions.
internal sealed partial class MainForm
{
    private RoundedPanel ttsCard = null!;
    private CardFooterPanel ttsFooter = null!;
    private StatusPill ttsPill = null!;
    private ThemedLabel ttsMetaLabel = null!;
    private ThemedLabel ttsEndpointLabel = null!;
    private ThemedButton ttsCopyButton = null!;
    private ThemedButton ttsDocsButton = null!;
    private ThemedButton ttsVoicesButton = null!;
    private ThemedButton ttsStartStopButton = null!;
    private ThemedIconButton ttsRestartButton = null!;
    private bool ttsBusy;

    private RoundedPanel BuildTtsCard()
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
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));

        var top = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(S(18), S(11), S(16), S(8)), Margin = Fill };
        var topGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Color.Transparent, Margin = Fill };
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
        topGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        var title = new ThemedLabel { Font = Typography.CardSubtitle, Tone = LabelTone.Primary, Text = "IndexTTS-2 语音", AutoSize = true, Margin = new Padding(0, S(2), S(8), 0) };
        ttsPill = new StatusPill { Margin = new Padding(0, S(1), 0, 0) };
        headFlow.Controls.AddRange([title, ttsPill]);

        ttsMetaLabel = new ThemedLabel { Font = Typography.Meta, Tone = LabelTone.Secondary, Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Margin = Fill };

        var rightActions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(S(8), S(4), 0, 0) };
        ttsStartStopButton = new ThemedButton
        {
            Text = "启动 TTS",
            IconGlyph = Icons.Play,
            Variant = ButtonVariant.Secondary,
            PreferredHeight = 28,
            Font = Typography.Caption,
            Margin = new Padding(S(6), 0, 0, 0),
            AccessibleName = "启动或停止 TTS 语音服务"
        };
        ttsStartStopButton.Click += async (_, _) => await ToggleTtsAsync();
        ttsRestartButton = new ThemedIconButton
        {
            Glyph = Icons.Restart,
            GlyphSize = 14,
            Size = new Size(S(30), S(30)),
            Visible = false,
            Margin = new Padding(0, 0, S(2), 0),
            AccessibleName = "重启 TTS 语音服务"
        };
        ttsRestartButton.Click += async (_, _) => await RestartTtsAsync();
        toolTip.SetToolTip(ttsRestartButton, "重启 TTS 语音服务");
        rightActions.Controls.AddRange([ttsStartStopButton, ttsRestartButton]);

        topGrid.Controls.Add(headFlow, 0, 0);
        topGrid.Controls.Add(ttsMetaLabel, 0, 1);
        topGrid.Controls.Add(rightActions, 1, 0);
        topGrid.SetRowSpan(rightActions, 2);
        top.Controls.Add(topGrid);

        // CardFooter
        ttsFooter = new CardFooterPanel { Dock = DockStyle.Fill, BackColor = Theme.Current.SurfaceFooter, Padding = new Padding(S(16), S(6), S(12), S(6)), Margin = Fill, Radius = 11 };
        ttsFooter.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, ttsFooter.Width, 0); };

        var footGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        footGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var footLeft = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        footLeft.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footLeft.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        ttsEndpointLabel = new ThemedLabel { Dock = DockStyle.Fill, AutoSize = false, Font = Typography.Mono, Tone = LabelTone.Secondary, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Fill };
        ttsCopyButton = new ThemedButton { Text = "复制", IconGlyph = Icons.Copy, Variant = ButtonVariant.Secondary, PreferredHeight = 28, Font = Typography.Caption, Visible = false, Margin = new Padding(S(6), 0, S(6), 0), AccessibleName = "复制 TTS 接入地址" };
        ttsCopyButton.Click += (_, _) => CopyTtsEndpoint();
        footLeft.Controls.Add(ttsEndpointLabel, 0, 0);
        footLeft.Controls.Add(ttsCopyButton, 1, 0);

        var footRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        ttsVoicesButton = new ThemedButton { Text = "音色目录", IconGlyph = Icons.Folder, IconColorOverride = Theme.Current.Warning, Variant = ButtonVariant.Quiet, PreferredHeight = 28, Font = Typography.Caption, Margin = Fill, AccessibleName = "打开音色参考目录" };
        ttsVoicesButton.Click += (_, _) => OpenTtsVoicesDirectory();
        ttsDocsButton = new ThemedButton { Text = "接口文档", IconGlyph = Icons.OpenExternal, Variant = ButtonVariant.Quiet, PreferredHeight = 28, Font = Typography.Caption, Visible = false, Margin = new Padding(0, 0, S(4), 0), AccessibleName = "打开 TTS Swagger 接口文档" };
        ttsDocsButton.Click += (_, _) => OpenPath(tts.LocalDocsUrl);
        footRight.Controls.AddRange([ttsVoicesButton, ttsDocsButton]);

        footGrid.Controls.Add(footLeft, 0, 0);
        footGrid.Controls.Add(footRight, 1, 0);
        ttsFooter.Controls.Add(footGrid);

        shell.Controls.Add(top, 0, 0);
        shell.Controls.Add(ttsFooter, 0, 1);
        card.Controls.Add(shell);
        return card;
    }

    private void OnTtsChanged() => TryUi(UpdateTtsDisplay);

    private void UpdateTtsDisplay()
    {
        if (IsDisposed || ttsCard is null) return;
        var p = Theme.Current;
        var state = tts.State;
        var tone = state switch
        {
            TtsState.Ready => StatusTone.Running,
            TtsState.Starting or TtsState.Loading or TtsState.Stopping => StatusTone.Busy,
            TtsState.Failed or TtsState.Occupied => StatusTone.Error,
            _ => StatusTone.Stopped
        };

        var configured = TtsController.ValidateConfiguration(settings) is null;
        var statusWord = state switch
        {
            TtsState.Starting => "正在启动",
            TtsState.Loading => "模型加载中",
            TtsState.Ready => "已就绪",
            TtsState.Stopping => "正在停止",
            TtsState.Occupied => "端口被占用",
            TtsState.Failed => "异常",
            _ => configured ? "已停止" : "未配置"
        };

        ttsCard.FillColor = p.Surface;
        ttsCard.BorderColor = p.Border;
        ttsCard.AccentBarColor = tone == StatusTone.Running ? p.Teal : p.ToneColor(tone);
        ttsCard.Invalidate();
        ttsFooter.BackColor = p.SurfaceFooter;
        ttsPill.ApplyTone(tone, statusWord, useTealForRunning: true);

        var health = tts.Health;
        if (state == TtsState.Ready && health is not null)
        {
            var fp16Text = health.Fp16 ? "FP16" : "FP32";
            ttsMetaLabel.Text = $"端口 {tts.ActivePort} · {health.Device} · {fp16Text} · {health.VoicesCount} 个音色";
        }
        else if (state is TtsState.Starting or TtsState.Loading)
        {
            ttsMetaLabel.Text = $"端口 {tts.ActivePort} · {(settings.TtsUseFp16 ? "FP16" : "FP32")} · 正在加载权重…";
        }
        else
        {
            ttsMetaLabel.Text = configured
                ? $"端口 {settings.TtsPort} · 按需启停释放显存（打游戏时保持关闭）"
                : "尚未配置 IndexTTS-2 项目目录或 Python 路径";
        }

        var isReady = state == TtsState.Ready;
        var hasProcess = tts.HasOwnedProcess;

        if (isReady)
        {
            var endpoint = tts.EndpointUrl;
            var scope = tts.ActiveAllowLan ? "局域网" : "本机";
            ttsEndpointLabel.Text = $"{scope}：{endpoint}";
            ttsEndpointLabel.Tone = LabelTone.Primary;
        }
        else if (state is TtsState.Failed or TtsState.Occupied)
        {
            ttsEndpointLabel.Text = tts.Detail;
            ttsEndpointLabel.Tone = LabelTone.Danger;
        }
        else if (state is TtsState.Starting or TtsState.Loading or TtsState.Stopping)
        {
            ttsEndpointLabel.Text = tts.Detail;
            ttsEndpointLabel.Tone = LabelTone.Warning;
        }
        else
        {
            ttsEndpointLabel.Text = configured
                ? "未运行 · 显存已完全释放"
                : "尚未配置 IndexTTS-2 目录或 Python 路径";
            ttsEndpointLabel.Tone = LabelTone.Tertiary;
        }

        ttsCopyButton.Visible = isReady;
        ttsDocsButton.Visible = isReady;
        ttsCopyButton.Backdrop = p.SurfaceFooter;
        ttsDocsButton.Backdrop = p.SurfaceFooter;
        ttsVoicesButton.Backdrop = p.SurfaceFooter;

        ttsStartStopButton.Enabled = !ttsBusy && state != TtsState.Stopping && !reallyClosing;
        ttsStartStopButton.Text = hasProcess ? "停止 TTS"
            : state is TtsState.Failed or TtsState.Occupied ? "重试启动"
            : !configured ? "前往配置" : "启动 TTS";
        ttsStartStopButton.IconGlyph = hasProcess ? Icons.Stop
            : state is TtsState.Failed or TtsState.Occupied ? Icons.Restart
            : !configured ? Icons.Settings : Icons.Play;
        ttsStartStopButton.DangerHover = hasProcess;
        ttsStartStopButton.Backdrop = p.Surface;
        ttsStartStopButton.Size = ttsStartStopButton.GetPreferredSize(Size.Empty);

        ttsRestartButton.Visible = hasProcess && state != TtsState.Stopping;
        ttsRestartButton.Enabled = !ttsBusy && hasProcess && !reallyClosing;
        ttsRestartButton.Backdrop = p.Surface;

        SetTrayIcon(TrayStatus.ColorFor(lastMainTone), isReady);
        SyncTrayFlyout();
    }

    private async Task ToggleTtsAsync()
    {
        if (ttsBusy || reallyClosing) return;
        if (!tts.HasOwnedProcess && TtsController.ValidateConfiguration(settings) is { } configError)
        {
            ShowToast(configError, ToastKind.Warning);
            ShowSettings(SettingsTab.Tts);
            return;
        }
        ttsBusy = true;
        UpdateTtsDisplay();
        try
        {
            if (tts.HasOwnedProcess) await tts.StopAsync();
            else await tts.StartAsync();
        }
        catch (Exception ex)
        {
            log.Write("TTS", ex.Message);
            ShowToast("TTS 操作失败：" + ex.Message, ToastKind.Warning);
        }
        finally
        {
            ttsBusy = false;
            if (!IsDisposed) UpdateTtsDisplay();
        }
    }

    private async Task RestartTtsAsync()
    {
        if (ttsBusy || reallyClosing) return;
        ttsBusy = true;
        UpdateTtsDisplay();
        try { await tts.RestartAsync(); }
        catch (Exception ex)
        {
            log.Write("TTS", ex.Message);
            ShowToast("重启 TTS 失败：" + ex.Message, ToastKind.Warning);
        }
        finally
        {
            ttsBusy = false;
            if (!IsDisposed) UpdateTtsDisplay();
        }
    }

    private async Task StartTtsOnLaunchAsync()
    {
        if (TtsController.ValidateConfiguration(settings) is not null) return;
        try { await tts.StartAsync(); }
        catch (Exception ex) { log.Write("TTS", "随托盘启动失败：" + ex.Message); }
    }

    private bool TryCopyTtsEndpoint(bool showToast)
    {
        if (tts.State != TtsState.Ready) return false;
        var url = tts.EndpointUrl;
        try { Clipboard.SetText(url); }
        catch (ExternalException)
        {
            if (showToast) ShowToast("复制失败，剪贴板被其他程序占用。", ToastKind.Warning);
            return false;
        }
        if (showToast) ShowToast($"已复制 TTS 地址：{url}", ToastKind.Success);
        return true;
    }

    private async void CopyTtsEndpoint()
    {
        if (!TryCopyTtsEndpoint(showToast: true)) return;
        var original = ttsCopyButton.IconGlyph;
        ttsCopyButton.IconGlyph = Icons.Check;
        ttsCopyButton.IconColorOverride = Theme.Current.SuccessText;
        ttsCopyButton.Invalidate();
        await Task.Delay(1500);
        if (IsDisposed || ttsCopyButton.IsDisposed) return;
        ttsCopyButton.IconGlyph = original;
        ttsCopyButton.IconColorOverride = null;
        ttsCopyButton.Invalidate();
    }

    private void OpenTtsVoicesDirectory()
    {
        var path = string.IsNullOrWhiteSpace(settings.TtsVoicesDirectory)
            ? AppSettings.DefaultTtsVoicesDirectory
            : settings.TtsVoicesDirectory.Trim();
        try { TtsController.EnsurePresetVoices(path); } catch { }
        OpenPath(path, create: true);
    }
}
