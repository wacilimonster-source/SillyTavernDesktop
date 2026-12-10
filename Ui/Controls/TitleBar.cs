using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SillyTavernTray.Ui.Controls;

internal sealed class TitleBar : Panel
{
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 0x0002;

    private readonly SegmentedControl viewTabs;
    private readonly ThemedIconButton settingsButton;
    private readonly ThemedIconButton minimizeButton;
    private readonly ThemedIconButton closeButton;
    private readonly ToolTip tip = new() { InitialDelay = 500, ReshowDelay = 100 };

    public event EventHandler? SettingsClicked;
    public event EventHandler? MinimizeClicked;
    public event EventHandler? CloseClicked;
    public event EventHandler<int>? ViewChanged;

    public Icon? AppIcon { get; set; }
    public string Title { get; set; } = "SillyTavern 管理器";
    public string Version { get; set; } = "";
    public bool ShowBottomBorder { get; set; }
    public bool ShowSettingsButton { get => settingsButton.Visible; set { settingsButton.Visible = value; PositionControls(); } }
    public bool ShowMinimizeButton { get => minimizeButton.Visible; set { minimizeButton.Visible = value; PositionControls(); } }
    public bool ShowCloseButton { get => closeButton.Visible; set { closeButton.Visible = value; PositionControls(); } }
    public bool ShowViewTabs { get => viewTabs.Visible; set { viewTabs.Visible = value; PositionControls(); } }
    public int SelectedViewIndex
    {
        get => viewTabs.SelectedIndex;
        set { if (viewTabs.SelectedIndex != value) viewTabs.SelectedIndex = value; }
    }
    public bool LogUnread
    {
        get => viewTabs.UnreadIndex == 1;
        set => viewTabs.UnreadIndex = value ? 1 : -1;
    }

    public TitleBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        BackColor = Color.Transparent;
        AccessibleRole = AccessibleRole.Pane;
        AccessibleName = "标题栏";

        viewTabs = new SegmentedControl
        {
            Items = ["概览", "日志"],
            SelectedIndex = 0,
            Visible = false,
            AccessibleName = "主视图切换"
        };
        viewTabs.SelectedIndexChanged += (_, _) => ViewChanged?.Invoke(this, viewTabs.SelectedIndex);

        settingsButton = CreateButton(Icons.Settings, "设置 (Ctrl+,)", () => SettingsClicked?.Invoke(this, EventArgs.Empty));
        minimizeButton = CreateButton(Icons.Minimize, "收起到托盘", () => MinimizeClicked?.Invoke(this, EventArgs.Empty));
        closeButton = CreateButton(Icons.Close, "关闭到托盘", () => CloseClicked?.Invoke(this, EventArgs.Empty));
        closeButton.DangerHover = true;
        Controls.AddRange([viewTabs, settingsButton, minimizeButton, closeButton]);
        Height = 46;
    }

    private ThemedIconButton CreateButton(string glyph, string tooltip, Action click)
    {
        var button = new ThemedIconButton { Glyph = glyph, GlyphSize = 15, Size = new Size(30, 30), Text = tooltip };
        button.AccessibleName = tooltip;
        button.Click += (_, _) => click();
        tip.SetToolTip(button, tooltip);
        return button;
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        EnsurePositioned();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        EnsurePositioned();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // TableLayoutPanel may apply the final width without raising OnResize during
        // initial docking (observed with PerMonitorV2). Re-check on paint so the
        // right-aligned controls never keep their pre-parenting 160px coordinates.
        EnsurePositioned();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;
        using (var brush = new SolidBrush(p.Background)) e.Graphics.FillRectangle(brush, ClientRectangle);
        if (ShowBottomBorder)
        {
            using var pen = new Pen(p.Border);
            e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }

        var iconSize = Draw.Scale(this, 22);
        var x = Draw.Scale(this, 16);
        if (AppIcon is not null)
        {
            BrandBadge.Render(e.Graphics,
                new Rectangle(x, (Height - iconSize) / 2, iconSize, iconSize),
                Draw.Scale(this, 6), Draw.Scale(this, 11));
            x += iconSize + Draw.Scale(this, 10);
        }

        var rightLimit = viewTabs.Visible ? viewTabs.Left - Draw.Scale(this, 10)
            : settingsButton.Visible ? settingsButton.Left - Draw.Scale(this, 10)
            : closeButton.Left - Draw.Scale(this, 10);

        var titleSize = TextRenderer.MeasureText(Title, Typography.Title, new Size(4000, 100), TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, Title, Typography.Title,
            new Rectangle(x, (Height - titleSize.Height) / 2, Math.Max(0, rightLimit - x), titleSize.Height),
            p.TextPrimary, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        x += titleSize.Width + Draw.Scale(this, 8);

        if (!string.IsNullOrEmpty(Version))
        {
            var versionSize = TextRenderer.MeasureText(Version, Typography.Caption, new Size(4000, 100), TextFormatFlags.NoPrefix);
            var pillWidth = versionSize.Width + Draw.Scale(this, 14);
            var pillHeight = Draw.Scale(this, 19);
            if (Width >= Draw.Scale(this, 700) && x + pillWidth < rightLimit)
            {
                var pill = new Rectangle(x, (Height - pillHeight) / 2, pillWidth, pillHeight);
                Draw.FillRounded(e.Graphics, pill, pillHeight / 2, p.Surface);
                Draw.StrokeRounded(e.Graphics, pill, pillHeight / 2, p.Border);
                TextRenderer.DrawText(e.Graphics, Version, Typography.Caption, pill, p.TextTertiary,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    private void EnsurePositioned()
    {
        if (Width <= 0 || Height <= 0) return;
        PositionControls();
    }

    private void PositionControls()
    {
        var btnSz = Draw.Scale(this, 30);
        closeButton.Size = minimizeButton.Size = settingsButton.Size = new Size(btnSz, btnSz);
        var y = (Height - btnSz) / 2;
        var x = Width - Draw.Scale(this, 10);
        if (closeButton.Visible)
        {
            x -= closeButton.Width;
            closeButton.Location = new Point(x, y);
            x -= Draw.Scale(this, 4);
        }
        if (minimizeButton.Visible)
        {
            x -= minimizeButton.Width;
            minimizeButton.Location = new Point(x, y);
            x -= Draw.Scale(this, 4);
        }
        if (settingsButton.Visible)
        {
            x -= settingsButton.Width;
            settingsButton.Location = new Point(x, y);
            x -= Draw.Scale(this, 12);
        }
        if (viewTabs.Visible)
        {
            var tw = Math.Max(Draw.Scale(this, 104), viewTabs.MeasureWidth() + Draw.Scale(this, 10));
            var th = Draw.Scale(this, 28);
            viewTabs.Size = new Size(tw, th);
            viewTabs.Location = new Point(x - tw, (Height - th) / 2);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var form = FindForm();
        if (form is null) return;
        ReleaseCapture();
        SendMessage(form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }
}
