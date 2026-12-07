using System.Drawing.Drawing2D;

namespace SillyTavernTray.Ui.Controls;

internal enum LabelTone { Primary, Secondary, Tertiary, Disabled, Danger, Success, Warning, Accent, Teal }

internal sealed class ThemedLabel : Label
{
    public LabelTone Tone { get; set; } = LabelTone.Primary;

    public ThemedLabel()
    {
        AutoSize = true;
        Font = Typography.Body;
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var color = Tone switch
        {
            LabelTone.Secondary => Theme.Current.TextSecondary,
            LabelTone.Tertiary => Theme.Current.TextTertiary,
            LabelTone.Disabled => Theme.Current.TextDisabled,
            LabelTone.Danger => Theme.Current.DangerText,
            LabelTone.Success => Theme.Current.SuccessText,
            LabelTone.Warning => Theme.Current.WarningText,
            LabelTone.Accent => Theme.Current.Accent,
            LabelTone.Teal => Theme.Current.TealText,
            _ => Theme.Current.TextPrimary
        };
        if (ForeColor != color) ForeColor = color;
        base.OnPaint(e);
    }
}

internal class RoundedPanel : Panel
{
    public int Radius { get; set; } = 12;
    public Color? FillColor { get; set; }
    public Color? BorderColor { get; set; }
    public Color? BoardColor { get; set; }
    public Color? AccentBarColor { get; set; }
    public bool TopHighlight { get; set; }
    public int BorderWidth { get; set; } = 1;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var board = BoardColor ?? Draw.ResolveBackdrop(this);
        e.Graphics.Clear(board);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        var fill = FillColor ?? Theme.Current.Surface;
        Draw.FillRounded(e.Graphics, bounds, Radius, fill);

        if (TopHighlight && Width > Radius * 2)
        {
            using var hiPen = new Pen(Theme.Current.CardHighlight, 1f);
            e.Graphics.DrawLine(hiPen, Radius, 1, Width - Radius - 1, 1);
        }

        if (BorderWidth > 0)
            Draw.StrokeRounded(e.Graphics, bounds, Radius, BorderColor ?? Theme.Current.Border, BorderWidth);

        if (AccentBarColor is { } barColor && Height > Draw.Scale(this, 24))
        {
            var barW = Draw.Scale(this, 3);
            var inset = Draw.Scale(this, 10);
            var barRect = new Rectangle(1, inset, barW, Height - inset * 2);
            Draw.FillRounded(e.Graphics, barRect, barW / 2 + 1, barColor);
        }
    }
}

/// <summary>
/// Card footer surface that clips its bottom corners to the card radius, preventing a
/// rectangular footer fill from covering the rounded card corners.
/// </summary>
internal sealed class CardFooterPanel : Panel
{
    private int radius = 12;

    public int Radius
    {
        get => radius;
        set { if (radius != value) { radius = value; UpdateRegion(); } }
    }

    public CardFooterPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = Draw.BottomRoundedRect(
            new Rectangle(0, 0, Width, Height), Draw.Scale(this, radius));
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }
}

/// <summary>
/// Full-rounded semantic status badge (pill) with a glowing status dot and bold caption text.
/// </summary>
internal sealed class StatusPill : Control{
    private string pillText = "已停止";
    private Color dotColor = Color.Gray;
    private Color pillFill = Color.Transparent;
    private Color textColor = Color.Gray;

    public string PillText { get => pillText; set { if (pillText != value) { pillText = value; UpdateSize(); Invalidate(); } } }
    public Color DotColor { get => dotColor; set { if (dotColor != value) { dotColor = value; Invalidate(); } } }
    public Color PillFill { get => pillFill; set { if (pillFill != value) { pillFill = value; Invalidate(); } } }
    public Color TextColor { get => textColor; set { if (textColor != value) { textColor = value; Invalidate(); } } }
    public Color? Backdrop { get; set; }

    public StatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Typography.CaptionBold;
        AutoSize = false;
        AccessibleRole = AccessibleRole.StaticText;
        UpdateSize();
    }

    public void ApplyTone(StatusTone tone, string label, bool useTealForRunning = false)
    {
        var p = Theme.Current;
        pillText = label;
        AccessibleName = label;
        if (tone == StatusTone.Running && useTealForRunning)
        {
            dotColor = p.Teal;
            pillFill = p.TealSoft;
            textColor = p.TealText;
        }
        else if (tone == StatusTone.Running)
        {
            dotColor = p.Success;
            pillFill = p.SuccessSoft;
            textColor = p.SuccessText;
        }
        else if (tone == StatusTone.Busy)
        {
            dotColor = p.Warning;
            pillFill = p.WarningSoft;
            textColor = p.WarningText;
        }
        else if (tone == StatusTone.Error)
        {
            dotColor = p.Danger;
            pillFill = p.DangerSoft;
            textColor = p.DangerText;
        }
        else
        {
            dotColor = p.TextTertiary;
            pillFill = p.NavRail;
            textColor = p.TextSecondary;
        }
        UpdateSize();
        Invalidate();
    }

    private void UpdateSize()
    {
        var measured = TextRenderer.MeasureText(pillText, Font, new Size(2000, 100), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var dot = Draw.Scale(this, 7);
        var w = Draw.Scale(this, 9) + dot + Draw.Scale(this, 6) + measured.Width + Draw.Scale(this, 9);
        var h = Draw.Scale(this, 20);
        Size = new Size(w, h);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var bg = Draw.ResolveBackdrop(this, Backdrop);
        using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Draw.FillRounded(e.Graphics, bounds, Height / 2, pillFill == Color.Transparent ? Theme.Current.NavRail : pillFill);

        var dot = Draw.Scale(this, 7);
        var dx = Draw.Scale(this, 9);
        var dy = (Height - dot) / 2;
        using (var halo = new SolidBrush(Color.FromArgb(48, dotColor.R, dotColor.G, dotColor.B)))
            e.Graphics.FillEllipse(halo, dx - 2, dy - 2, dot + 4, dot + 4);
        using (var brush = new SolidBrush(dotColor))
            e.Graphics.FillEllipse(brush, dx, dy, dot, dot);

        var tx = dx + dot + Draw.Scale(this, 6);
        TextRenderer.DrawText(e.Graphics, pillText, Font,
            new Rectangle(tx, 0, Math.Max(0, Width - tx - Draw.Scale(this, 6)), Height), textColor,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Small rounded feature tag used by the onboarding card.</summary>
internal sealed class TagChip : Control
{
    public TagChip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Typography.Caption;
        AccessibleRole = AccessibleRole.StaticText;
        AutoSize = true;
        Margin = new Padding(0, 0, Draw.Scale(this, 8), 0);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text ?? "", Font, new Size(2000, 100),
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        return new Size(text.Width + Draw.Scale(this, 22), Draw.Scale(this, 24));
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AutoSize = true; }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var backdrop = Draw.ResolveBackdrop(this);
        using (var b = new SolidBrush(backdrop)) e.Graphics.FillRectangle(b, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var p = Theme.Current;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Draw.FillRounded(e.Graphics, bounds, Height / 2, p.SurfaceFooter);
        Draw.StrokeRounded(e.Graphics, bounds, Height / 2, p.Border);
        TextRenderer.DrawText(e.Graphics, Text ?? "", Font, bounds, p.TextSecondary,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Rounded ST brand badge matching the v3 onboarding prototype.</summary>
internal sealed class BrandBadge : Control
{
    public BrandBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(48, 48);
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "SillyTavern";
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var backdrop = Draw.ResolveBackdrop(this);
        using (var b = new SolidBrush(backdrop)) e.Graphics.FillRectangle(b, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Draw.RoundedRect(bounds, Draw.Scale(this, 14));
        using (var brush = new LinearGradientBrush(
                   new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Bottom),
                   Color.FromArgb(0xD9, 0x48, 0x3B), Color.FromArgb(0x9E, 0x26, 0x20)))
        {
            var oldClip = e.Graphics.Clip;
            e.Graphics.SetClip(path);
            e.Graphics.FillRectangle(brush, bounds);
            e.Graphics.Clip = oldClip;
        }
        TextRenderer.DrawText(e.Graphics, "ST", Typography.CaptionBold, bounds, Color.White,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter);
    }
}

internal sealed class Spinner : Control
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private float angle;

    public Spinner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(16, 16);
        timer.Tick += (_, _) => { angle = (angle + 14) % 360; Invalidate(); };
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && SystemInformation.UIEffectsEnabled) timer.Start();
        else timer.Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var thickness = Math.Max(2f, Draw.ScaleF(this, 2f));
        var pad = (int)Math.Ceiling(thickness / 2f) + 1;
        var rect = new Rectangle(pad, pad, Width - pad * 2 - 1, Height - pad * 2 - 1);
        using var track = new Pen(Draw.Blend(Theme.Current.Warning, Theme.Current.Surface, 0.72), thickness);
        e.Graphics.DrawArc(track, rect, 0, 360);
        using var pen = new Pen(Theme.Current.Warning, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        e.Graphics.DrawArc(pen, rect, angle, 110);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
