using System.Drawing.Drawing2D;
using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray.Ui;

internal sealed record TrayFlyoutSnapshot(
    StatusTone StTone,
    string StStatusLabel,
    string StPortText,
    string StSubtext,
    bool StRunning,
    bool StBusy,
    string StPrimaryLabel,
    string StAddressDisplay,
    StatusTone TtsTone,
    string TtsStatusLabel,
    string TtsSubtext,
    bool TtsReady,
    bool TtsHasProcess,
    bool TtsConfigured,
    bool TtsCanToggle,
    string TtsEndpointDisplay,
    bool CanMaintain,
    bool CanCheckManagerUpdate,
    string? PendingManagerVersion);

/// <summary>
/// Windows 11-style true rounded tray control flyout (312px wide, DWM rounded corners).
/// Replaces the legacy square-cornered WinForms ContextMenuStrip.
/// </summary>
internal sealed class TrayFlyoutForm : ThemedForm
{
    public event Action? OpenMainRequested;
    public event Action? OpenSettingsRequested;
    public event Action? StPrimaryRequested;
    public event Action? StStopRequested;
    public event Action? StRestartRequested;
    public event Func<bool>? CopyStAddressRequested;
    public event Action? TtsToggleRequested;
    public event Action? TtsRestartRequested;
    public event Func<bool>? CopyTtsEndpointRequested;
    public event Action? OpenTtsVoicesRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? RepairRequested;
    public event Func<bool>? CopyDiagnosticsRequested;
    public event Action? CheckManagerUpdateRequested;
    public event Action? RestartAndUpdateRequested;
    public event Action? ExitRequested;

    private readonly Panel header;
    private readonly Panel body;
    private readonly Panel footer;
    private readonly RoundedPanel stCard;
    private readonly StatusPill stPill = new();
    private readonly ThemedLabel stPortLabel = new() { Font = Typography.Mono, Tone = LabelTone.Tertiary };
    private readonly ThemedLabel stSubLabel = new() { Font = Typography.Caption, Tone = LabelTone.Secondary, AutoSize = false, AutoEllipsis = true };
    private readonly ThemedButton stPrimaryBtn = new() { Variant = ButtonVariant.Accent, PreferredHeight = 28 };
    private readonly Spinner stSpinner = new() { Visible = false };
    private readonly Panel stAddrRow;
    private readonly ThemedButton stCopyBtn = new() { Variant = ButtonVariant.Secondary, PreferredHeight = 26, Font = Typography.Mono, IconGlyph = Icons.Copy };
    private readonly ThemedIconButton stStopBtn = new() { Glyph = Icons.Stop, GlyphSize = 13, Size = new Size(26, 26), DangerHover = true, AccessibleName = "停止 SillyTavern" };
    private readonly ThemedIconButton stRestartBtn = new() { Glyph = Icons.Restart, GlyphSize = 13, Size = new Size(26, 26), AccessibleName = "重启 SillyTavern" };

    private readonly RoundedPanel ttsCard;
    private readonly StatusPill ttsPill = new();
    private readonly ThemedLabel ttsSubLabel = new() { Font = Typography.Caption, Tone = LabelTone.Secondary, AutoSize = false, AutoEllipsis = true };
    private readonly ThemedButton ttsToggleBtn = new() { Variant = ButtonVariant.Secondary, PreferredHeight = 26, Font = Typography.Caption };
    private readonly Panel ttsAddrRow;
    private readonly ThemedButton ttsCopyBtn = new() { Variant = ButtonVariant.Secondary, PreferredHeight = 26, Font = Typography.Mono, IconGlyph = Icons.Copy };
    private readonly ThemedIconButton ttsVoicesBtn = new() { Glyph = Icons.Folder, GlyphSize = 13, Size = new Size(26, 26), AccessibleName = "打开音色目录" };
    private readonly ThemedIconButton ttsRestartBtn = new() { Glyph = Icons.Restart, GlyphSize = 13, Size = new Size(26, 26), AccessibleName = "重启 TTS" };

    private readonly ThemedButton tileCheckUpd;
    private readonly ThemedButton tileRepair;
    private readonly ThemedButton tileDiag;
    private readonly ThemedButton tileMgrUpd;
    private readonly ThemedLabel versionLabel = new() { Font = Typography.Mono, Tone = LabelTone.Tertiary, AutoSize = true };
    private readonly ThemedButton pendingUpdBtn = new() { Variant = ButtonVariant.Quiet, PreferredHeight = 24, Font = Typography.CaptionBold, Visible = false };
    private readonly ThemedButton quitBtn;
    private readonly Icon? appIcon;
    private DateTime lastHiddenUtc = DateTime.MinValue;

    public bool WasJustHidden => DateTime.UtcNow - lastHiddenUtc < TimeSpan.FromMilliseconds(220);

    /// <summary>
    /// The form is created hidden before Windows has associated it with the tray monitor.
    /// If the monitor DPI differs from that initial value, its manual layout is stale;
    /// callers should rebuild the flyout before showing it.
    /// </summary>
    public bool NeedsDpiRebuild => ClientSize.Width != S(312);

    public TrayFlyoutForm(Icon? icon) : base(resizable: false)
    {
        appIcon = icon;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AccessibleName = "SillyTavern 托盘快捷面板";
        _ = Handle;

        var width = S(312);
        ClientSize = new Size(width, S(340));

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38)));
        Controls.Add(root);

        // Header
        header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Current.Border);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            var ix = S(14);
            var isz = S(18);
            if (appIcon is not null)
            {
                try { e.Graphics.DrawIcon(appIcon, new Rectangle(ix, (header.Height - isz) / 2, isz, isz)); }
                catch { }
            }
            TextRenderer.DrawText(e.Graphics, "SillyTavern", Typography.CardTitle,
                new Rectangle(ix + isz + S(8), 0, S(130), header.Height), Theme.Current.TextPrimary,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        };
        var headRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, S(6), S(8), 0) };
        var openMainBtn = new ThemedButton { Text = "主窗", IconGlyph = Icons.OpenExternal, Variant = ButtonVariant.Secondary, PreferredHeight = 26, Font = Typography.Caption, Margin = new Padding(S(4), S(1), 0, 0) };
        openMainBtn.Click += (_, _) => { HideFlyout(); OpenMainRequested?.Invoke(); };
        var settingsBtn = new ThemedIconButton { Glyph = Icons.Settings, GlyphSize = 14, Size = new Size(S(28), S(28)), AccessibleName = "设置", Margin = new Padding(0) };
        settingsBtn.Click += (_, _) => { HideFlyout(); OpenSettingsRequested?.Invoke(); };
        headRight.Controls.Add(openMainBtn);
        headRight.Controls.Add(settingsBtn);
        header.Controls.Add(headRight);
        root.Controls.Add(header, 0, 0);

        // Body
        body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Padding = new Padding(S(10), S(10), S(10), S(8)), Margin = Padding.Empty };
        root.Controls.Add(body, 0, 1);

        var innerW = width - S(22);

        // ST Card
        stCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(S(10), S(10)), Size = new Size(innerW, S(94)) };
        stPill.Location = new Point(S(12), S(10));
        stPortLabel.Location = new Point(S(86), S(13));
        stSubLabel.SetBounds(S(12), S(38), innerW - S(24), S(18));
        stPrimaryBtn.AutoSize = false;
        stPrimaryBtn.Size = new Size(S(100), S(26));
        stPrimaryBtn.Location = new Point(innerW - S(108), S(11));
        stPrimaryBtn.Click += (_, _) => StPrimaryRequested?.Invoke();
        stSpinner.Location = new Point(innerW - S(30), S(18));

        stAddrRow = new Panel { Location = new Point(S(10), S(58)), Size = new Size(innerW - S(20), S(32)), BackColor = Theme.Current.Surface };
        stAddrRow.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, stAddrRow.Width, 0); };
        stCopyBtn.AutoSize = false;
        stCopyBtn.SetBounds(0, S(5), innerW - S(84), S(24));
        stCopyBtn.Click += async (_, _) =>
        {
            if (CopyStAddressRequested?.Invoke() == true) await FlashCopiedAsync(stCopyBtn);
        };
        stRestartBtn.Location = new Point(stAddrRow.Width - S(26), S(4));
        stRestartBtn.Click += (_, _) => StRestartRequested?.Invoke();
        stStopBtn.Location = new Point(stAddrRow.Width - S(55), S(4));
        stStopBtn.Click += (_, _) => StStopRequested?.Invoke();
        stAddrRow.Controls.AddRange([stCopyBtn, stStopBtn, stRestartBtn]);
        stCard.Controls.AddRange([stPill, stPortLabel, stSubLabel, stPrimaryBtn, stSpinner, stAddrRow]);
        body.Controls.Add(stCard);

        // TTS Card
        ttsCard = new RoundedPanel { Radius = S(10), TopHighlight = true, Location = new Point(S(10), S(112)), Size = new Size(innerW, S(92)) };
        var ttsTitle = new ThemedLabel { Text = "IndexTTS-2", Font = Typography.Section, Tone = LabelTone.Primary, Location = new Point(S(12), S(11)) };
        ttsPill.Location = new Point(S(94), S(9));
        ttsSubLabel.SetBounds(S(12), S(38), innerW - S(24), S(18));
        ttsToggleBtn.AutoSize = false;
        ttsToggleBtn.Size = new Size(S(84), S(24));
        ttsToggleBtn.Location = new Point(innerW - S(92), S(11));
        ttsToggleBtn.Click += (_, _) => TtsToggleRequested?.Invoke();

        ttsAddrRow = new Panel { Location = new Point(S(10), S(56)), Size = new Size(innerW - S(20), S(32)), BackColor = Theme.Current.Surface };
        ttsAddrRow.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, ttsAddrRow.Width, 0); };
        ttsCopyBtn.AutoSize = false;
        ttsCopyBtn.SetBounds(0, S(5), innerW - S(84), S(24));
        ttsCopyBtn.Click += async (_, _) =>
        {
            if (CopyTtsEndpointRequested?.Invoke() == true) await FlashCopiedAsync(ttsCopyBtn);
        };
        ttsRestartBtn.Location = new Point(ttsAddrRow.Width - S(26), S(4));
        ttsRestartBtn.Click += (_, _) => TtsRestartRequested?.Invoke();
        ttsVoicesBtn.Location = new Point(ttsAddrRow.Width - S(55), S(4));
        ttsVoicesBtn.Click += (_, _) => OpenTtsVoicesRequested?.Invoke();
        ttsAddrRow.Controls.AddRange([ttsCopyBtn, ttsVoicesBtn, ttsRestartBtn]);
        ttsCard.Controls.AddRange([ttsTitle, ttsPill, ttsSubLabel, ttsToggleBtn, ttsAddrRow]);
        body.Controls.Add(ttsCard);

        // 2x2 Quick Actions
        var tileW = (innerW - S(6)) / 2;
        tileCheckUpd = QuickTile("检查 ST 更新", Icons.Restart, tileW, (_, _) => { HideFlyout(); CheckUpdatesRequested?.Invoke(); });
        tileRepair = QuickTile("依赖修复", Icons.Repair, tileW, (_, _) => { HideFlyout(); RepairRequested?.Invoke(); });
        tileDiag = QuickTile("复制诊断", Icons.History, tileW, async (s, _) =>
        {
            if (CopyDiagnosticsRequested?.Invoke() == true && s is ThemedButton b) await FlashCopiedAsync(b);
        });
        tileMgrUpd = QuickTile("管理器更新", Icons.Download, tileW, (_, _) => { HideFlyout(); CheckManagerUpdateRequested?.Invoke(); });
        body.Controls.AddRange([tileCheckUpd, tileRepair, tileDiag, tileMgrUpd]);

        // Footer
        footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.NavRail, Margin = Padding.Empty };
        footer.Paint += (_, e) => { using var pen = new Pen(Theme.Current.Border); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        versionLabel.Text = "v" + ManagerVersion.Current;
        versionLabel.Location = new Point(S(12), S(11));
        pendingUpdBtn.Location = new Point(S(8), S(7));
        pendingUpdBtn.Backdrop = Theme.Current.AccentSoft;
        pendingUpdBtn.Click += (_, _) => { HideFlyout(); RestartAndUpdateRequested?.Invoke(); };
        quitBtn = new ThemedButton
        {
            Text = "退出全部",
            IconGlyph = Icons.Power,
            Variant = ButtonVariant.Quiet,
            PreferredHeight = 26,
            Font = Typography.CaptionBold,
            DangerHover = true,
            Backdrop = Theme.Current.NavRail,
            AutoSize = true
        };
        quitBtn.Click += (_, _) => { HideFlyout(); ExitRequested?.Invoke(); };
        footer.Controls.AddRange([versionLabel, pendingUpdBtn, quitBtn]);
        footer.Resize += (_, _) => quitBtn.Location = new Point(footer.Width - quitBtn.Width - S(8), (footer.Height - quitBtn.Height) / 2);
        root.Controls.Add(footer, 0, 2);

        Deactivate += (_, _) => HideFlyout();
    }

    private int S(int logical) => Draw.Scale(this, logical);

    private ThemedButton QuickTile(string text, string glyph, int width, EventHandler click)
    {
        var b = new ThemedButton
        {
            Text = text,
            IconGlyph = glyph,
            Variant = ButtonVariant.Secondary,
            PreferredHeight = 30,
            Font = Typography.Caption,
            AutoSize = false,
            Size = new Size(width, S(30))
        };
        b.Click += click;
        return b;
    }

    public void UpdateState(TrayFlyoutSnapshot s)
    {
        if (IsDisposed) return;
        var p = Theme.Current;

        stCard.AccentBarColor = p.ToneColor(s.StTone);
        stPill.ApplyTone(s.StTone, s.StStatusLabel);
        stPortLabel.Text = s.StPortText;
        stPortLabel.Location = new Point(stPill.Right + S(6), S(13));
        stSubLabel.Text = s.StSubtext;
        stPrimaryBtn.Visible = !s.StBusy;
        stPrimaryBtn.Text = s.StPrimaryLabel;
        stPrimaryBtn.IconGlyph = s.StPrimaryLabel switch
        {
            "打开网页" => Icons.OpenExternal,
            "重新检测" or "重新读取" => Icons.Restart,
            "去配置" => Icons.Settings,
            _ => Icons.Play
        };
        stSpinner.Visible = s.StBusy;
        stAddrRow.Visible = s.StRunning;
        stAddrRow.BackColor = p.Surface;
        stCopyBtn.Text = s.StAddressDisplay;
        stStopBtn.Enabled = !s.StBusy;
        stRestartBtn.Enabled = !s.StBusy;
        stCard.Height = s.StRunning ? S(94) : S(60);

        ttsCard.AccentBarColor = s.TtsTone == StatusTone.Running ? p.Teal : p.ToneColor(s.TtsTone);
        ttsPill.ApplyTone(s.TtsTone, s.TtsStatusLabel, useTealForRunning: true);
        ttsSubLabel.Text = s.TtsSubtext;
        ttsToggleBtn.Text = s.TtsHasProcess ? "停止"
            : !s.TtsConfigured ? "去配置"
            : s.TtsTone == StatusTone.Error ? "重试" : "启动";
        ttsToggleBtn.IconGlyph = s.TtsHasProcess ? Icons.Stop
            : !s.TtsConfigured ? Icons.Settings
            : s.TtsTone == StatusTone.Error ? Icons.Restart : Icons.Play;
        ttsToggleBtn.DangerHover = s.TtsHasProcess;
        ttsToggleBtn.Enabled = s.TtsCanToggle;
        ttsRestartBtn.Enabled = s.TtsCanToggle;
        ttsAddrRow.Visible = s.TtsReady;
        ttsAddrRow.BackColor = p.Surface;
        ttsCopyBtn.Text = s.TtsEndpointDisplay;
        ttsCard.Location = new Point(S(10), stCard.Bottom + S(8));
        ttsCard.Height = s.TtsReady ? S(92) : S(60);

        var gridY = ttsCard.Bottom + S(8);
        var tileW = (ClientSize.Width - S(26)) / 2;
        tileCheckUpd.SetBounds(S(10), gridY, tileW, S(30));
        tileRepair.SetBounds(S(10) + tileW + S(6), gridY, tileW, S(30));
        tileDiag.SetBounds(S(10), gridY + S(36), tileW, S(30));
        tileMgrUpd.SetBounds(S(10) + tileW + S(6), gridY + S(36), tileW, S(30));
        tileCheckUpd.Enabled = s.CanMaintain;
        tileRepair.Enabled = s.CanMaintain;
        tileMgrUpd.Enabled = s.CanCheckManagerUpdate;

        var hasUpd = !string.IsNullOrEmpty(s.PendingManagerVersion);
        versionLabel.Visible = !hasUpd;
        pendingUpdBtn.Visible = hasUpd;
        if (hasUpd)
        {
            pendingUpdBtn.IconGlyph = Icons.Download;
            pendingUpdBtn.TextColorOverride = p.Accent;
            pendingUpdBtn.Text = $"{s.PendingManagerVersion} 就绪 · 重启更新";
            pendingUpdBtn.Size = pendingUpdBtn.GetPreferredSize(Size.Empty);
        }

        var bodyH = gridY + S(74);
        var totalH = S(42) + bodyH + S(38) + 2;
        if (ClientSize.Height != totalH) ClientSize = new Size(S(312), totalH);
        quitBtn.Location = new Point(footer.Width - quitBtn.Width - S(8), (footer.Height - quitBtn.Height) / 2);
        Invalidate(true);
    }

    public void ShowNearTray()
    {
        var cursor = Cursor.Position;
        var screen = Screen.FromPoint(cursor);
        var area = screen.WorkingArea;
        var bounds = screen.Bounds;
        var margin = S(12);
        var minX = area.Left + margin;
        var maxX = Math.Max(minX, area.Right - Width - margin);
        var minY = area.Top + margin;
        var maxY = Math.Max(minY, area.Bottom - Height - margin);

        var taskbarBottom = bounds.Bottom - area.Bottom;
        var taskbarTop = area.Top - bounds.Top;
        var taskbarLeft = area.Left - bounds.Left;
        var taskbarRight = bounds.Right - area.Right;

        int x, y;
        if (taskbarBottom > 0)
        {
            // Horizontal taskbar at the bottom: sit above the tray, aligned to the cursor.
            x = Math.Clamp(cursor.X - Width / 2, minX, maxX);
            y = maxY;
        }
        else if (taskbarTop > 0)
        {
            x = Math.Clamp(cursor.X - Width / 2, minX, maxX);
            y = minY;
        }
        else if (taskbarLeft > 0)
        {
            x = minX;
            y = Math.Clamp(cursor.Y - Height / 2, minY, maxY);
        }
        else if (taskbarRight > 0)
        {
            x = maxX;
            y = Math.Clamp(cursor.Y - Height / 2, minY, maxY);
        }
        else
        {
            // Auto-hide taskbar or a non-standard shell: anchor to the nearest edge.
            x = Math.Clamp(cursor.X - Width / 2, minX, maxX);
            y = cursor.Y > area.Bottom - S(60)
                ? maxY
                : cursor.Y < area.Top + S(60)
                    ? minY
                    : Math.Clamp(cursor.Y - Height / 2, minY, maxY);
        }

        Location = new Point(
            Math.Min(Math.Max(area.Left, x), Math.Max(area.Left, area.Right - Width)),
            Math.Min(Math.Max(area.Top, y), Math.Max(area.Top, area.Bottom - Height)));
        Show();
        Activate();
    }

    public void HideFlyout()
    {
        if (!Visible) return;
        lastHiddenUtc = DateTime.UtcNow;
        Hide();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { HideFlyout(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private async Task FlashCopiedAsync(ThemedButton button)
    {
        var origText = button.Text;
        var origIcon = button.IconGlyph;
        button.Text = "已复制";
        button.IconGlyph = Icons.Check;
        button.IconColorOverride = Theme.Current.SuccessText;
        button.Invalidate();
        await Task.Delay(1300);
        if (IsDisposed || button.IsDisposed) return;
        button.Text = origText;
        button.IconGlyph = origIcon;
        button.IconColorOverride = null;
        button.Invalidate();
    }
}
