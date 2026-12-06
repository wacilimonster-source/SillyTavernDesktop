using System.Runtime.InteropServices;
using SillyTavernTray.Ui;
using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray;

// Local IndexTTS-2 voice service card, tray menu sync, and independent start/stop actions.
internal sealed partial class MainForm
{
    private readonly ToolStripMenuItem trayTtsStartStop = new("启动 TTS 服务");
    private RoundedPanel ttsCard = null!;
    private StatusDot ttsDot = null!;
    private ThemedLabel ttsTitleLabel = null!;
    private ThemedLabel ttsMetaLabel = null!;
    private ThemedLabel ttsEndpointLabel = null!;
    private ThemedButton ttsCopyButton = null!;
    private ThemedButton ttsDocsButton = null!;
    private ThemedButton ttsVoicesButton = null!;
    private ThemedButton ttsStartStopButton = null!;
    private ThemedButton ttsRestartButton = null!;
    private bool ttsBusy;

    private RoundedPanel BuildTtsCard()
    {
        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Radius = S(10),
            Padding = new Padding(S(14), S(10), S(14), S(10)),
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, S(12))
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Color.Transparent };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(30)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(30)));

        var headerFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        ttsDot = new StatusDot { Margin = new Padding(0, S(7), S(8), 0), BackColor = Color.Transparent };
        ttsTitleLabel = new ThemedLabel { Font = Typography.Section, Tone = LabelTone.Primary, Text = "IndexTTS-2 语音 · 已停止", AutoSize = true, Margin = new Padding(0, S(5), S(8), 0) };
        ttsMetaLabel = new ThemedLabel { Font = Typography.Caption, Tone = LabelTone.Secondary, Text = "", AutoSize = true, Margin = new Padding(0, S(6), 0, 0) };
        headerFlow.Controls.Add(ttsDot);
        headerFlow.Controls.Add(ttsTitleLabel);
        headerFlow.Controls.Add(ttsMetaLabel);

        var rightActions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        ttsStartStopButton = new ThemedButton
        {
            Text = "启动 TTS",
            IconGlyph = Icons.Play,
            Variant = ButtonVariant.Secondary,
            PreferredHeight = 28,
            Margin = new Padding(S(6), 0, 0, 0),
            AccessibleName = "启动或停止 TTS 语音服务"
        };
        ttsStartStopButton.Click += async (_, _) => await ToggleTtsAsync();
        ttsRestartButton = new ThemedButton
        {
            Text = "重启",
            IconGlyph = Icons.Restart,
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 28,
            Visible = false,
            Margin = Fill,
            AccessibleName = "重启 TTS 语音服务"
        };
        ttsRestartButton.Click += async (_, _) => await RestartTtsAsync();
        rightActions.Controls.Add(ttsStartStopButton);
        rightActions.Controls.Add(ttsRestartButton);

        var bottomLeft = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Color.Transparent, Margin = Fill };
        ttsEndpointLabel = new ThemedLabel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Font = Typography.Caption,
            Tone = LabelTone.Secondary,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = Fill
        };
        bottomLeft.Controls.Add(ttsEndpointLabel, 0, 0);

        var bottomRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Fill };
        ttsCopyButton = new ThemedButton
        {
            Text = "复制地址",
            IconGlyph = Icons.Copy,
            Variant = ButtonVariant.Secondary,
            PreferredHeight = 26,
            Font = Typography.Caption,
            Visible = false,
            Margin = new Padding(S(6), S(2), 0, 0),
            AccessibleName = "复制 TTS 接入地址"
        };
        ttsCopyButton.Click += (_, _) => CopyTtsEndpoint();
        ttsDocsButton = new ThemedButton
        {
            Text = "接口文档",
            IconGlyph = Icons.OpenExternal,
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 26,
            Font = Typography.Caption,
            Visible = false,
            Margin = new Padding(S(4), S(2), 0, 0),
            AccessibleName = "打开 TTS Swagger 接口文档"
        };
        ttsDocsButton.Click += (_, _) => OpenPath(tts.LocalDocsUrl);
        ttsVoicesButton = new ThemedButton
        {
            Text = "音色目录",
            IconGlyph = Icons.Folder,
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 26,
            Font = Typography.Caption,
            Margin = new Padding(0, S(2), 0, 0),
            AccessibleName = "打开音色参考目录"
        };
        ttsVoicesButton.Click += (_, _) => OpenTtsVoicesDirectory();
        bottomRight.Controls.Add(ttsCopyButton);
        bottomRight.Controls.Add(ttsDocsButton);
        bottomRight.Controls.Add(ttsVoicesButton);

        grid.Controls.Add(headerFlow, 0, 0);
        grid.Controls.Add(rightActions, 1, 0);
        grid.Controls.Add(bottomLeft, 0, 1);
        grid.Controls.Add(bottomRight, 1, 1);
        card.Controls.Add(grid);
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

        var surface = tone == StatusTone.Stopped ? p.Surface : p.ToneSurface(tone);
        ttsCard.FillColor = surface;
        ttsCard.BorderColor = tone == StatusTone.Stopped ? p.Border : Draw.Blend(p.ToneColor(tone), p.Border, 0.72);
        ttsCard.Invalidate();
        ttsDot.DotColor = p.ToneColor(tone);

        var statusWord = state switch
        {
            TtsState.Starting => "正在启动…",
            TtsState.Loading => "模型加载中…",
            TtsState.Ready => "已就绪",
            TtsState.Stopping => "正在停止…",
            TtsState.Occupied => "端口被占用",
            TtsState.Failed => "异常",
            _ => "已停止"
        };
        ttsTitleLabel.Text = $"IndexTTS-2 语音 · {statusWord}";

        var health = tts.Health;
        if (state == TtsState.Ready && health is not null)
        {
            var fp16Text = health.Fp16 ? "FP16" : "FP32";
            ttsMetaLabel.Text = $"端口 {tts.ActivePort} · {health.Device} · {fp16Text} · {health.VoicesCount} 个音色";
        }
        else if (state is TtsState.Starting or TtsState.Loading)
        {
            ttsMetaLabel.Text = $"端口 {tts.ActivePort} · {(settings.TtsUseFp16 ? "FP16" : "FP32")}";
        }
        else
        {
            ttsMetaLabel.Text = $"端口 {settings.TtsPort} · 按需启停释放显存";
        }

        var isReady = state == TtsState.Ready;
        var hasProcess = tts.HasOwnedProcess;
        var configured = TtsController.ValidateConfiguration(settings) is null;

        if (isReady)
        {
            var endpoint = tts.EndpointUrl;
            var scope = tts.ActiveAllowLan ? "局域网接入" : "本机接入";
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
                ? "未运行（打游戏时保持关闭可完全释放显存）"
                : "尚未配置 IndexTTS-2 目录或 Python 路径，请点右上角「设置」";
            ttsEndpointLabel.Tone = LabelTone.Tertiary;
        }

        ttsCopyButton.Visible = isReady;
        ttsDocsButton.Visible = isReady;
        ttsCopyButton.Backdrop = surface;
        ttsDocsButton.Backdrop = surface;
        ttsVoicesButton.Backdrop = surface;

        ttsStartStopButton.Enabled = !ttsBusy && state != TtsState.Stopping && !reallyClosing;
        ttsStartStopButton.Text = hasProcess ? "停止 TTS" : "启动 TTS";
        ttsStartStopButton.IconGlyph = hasProcess ? Icons.Stop : Icons.Play;
        ttsStartStopButton.DangerHover = hasProcess;
        ttsStartStopButton.Backdrop = surface;
        ttsStartStopButton.Size = ttsStartStopButton.GetPreferredSize(Size.Empty);

        ttsRestartButton.Visible = hasProcess && state != TtsState.Stopping;
        ttsRestartButton.Enabled = !ttsBusy && hasProcess && !reallyClosing;
        ttsRestartButton.Backdrop = surface;

        trayTtsStartStop.Text = hasProcess ? "停止 TTS 服务" : "启动 TTS 服务";
        trayTtsStartStop.Enabled = !ttsBusy && state != TtsState.Stopping && !reallyClosing;
        var trayGlyph = hasProcess ? Icons.Stop : Icons.Play;
        if (trayGlyphs.TryGetValue(trayTtsStartStop, out var oldGlyph) && oldGlyph != trayGlyph)
        {
            trayGlyphs[trayTtsStartStop] = trayGlyph;
            var oldImg = trayTtsStartStop.Image;
            trayTtsStartStop.Image = Icons.ToBitmap(trayGlyph, S(16), p.TextSecondary);
            oldImg?.Dispose();
        }
    }

    private async Task ToggleTtsAsync()
    {
        if (ttsBusy || reallyClosing) return;
        if (!tts.HasOwnedProcess && TtsController.ValidateConfiguration(settings) is { } configError)
        {
            ShowToast(configError, ToastKind.Warning);
            ShowSettings();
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

    private async void CopyTtsEndpoint()
    {
        if (tts.State != TtsState.Ready) return;
        var url = tts.EndpointUrl;
        try { Clipboard.SetText(url); } catch (ExternalException) { return; }
        ShowToast($"已复制 TTS 地址：{url}", ToastKind.Success);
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
