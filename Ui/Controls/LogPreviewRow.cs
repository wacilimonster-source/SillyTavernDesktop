namespace SillyTavernTray.Ui.Controls;

/// <summary>
/// One compact, three-segment log line for the overview mini log card:
/// muted timestamp, semantic source label, then the message in primary text.
/// The full log workspace uses the same visual language, but this control is
/// deliberately lightweight because it repaints on every live log flush.
/// </summary>
internal sealed class LogPreviewRow : Control
{
    private string timeText = "";
    private string sourceText = "";
    private string messageText = "";
    private Color sourceColor = Theme.Current.TextSecondary;

    public string TimeText { get => timeText; set { timeText = value; Invalidate(); } }
    public string SourceText { get => sourceText; set { sourceText = value; Invalidate(); } }
    public string MessageText { get => messageText; set { messageText = value; Invalidate(); } }
    public Color SourceColor { get => sourceColor; set { if (sourceColor != value) { sourceColor = value; Invalidate(); } } }
    public bool Placeholder { get; set; }
    public Color? Backdrop { get; set; }
    private bool hover;

    public LogPreviewRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        AccessibleRole = AccessibleRole.StaticText;
        Cursor = Cursors.Hand;
    }

    private int S(int logical) => Draw.Scale(this, logical);

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Theme.Current;
        var backdrop = hover ? p.SurfaceHover : Draw.ResolveBackdrop(this, Backdrop);
        using (var brush = new SolidBrush(backdrop))
            e.Graphics.FillRectangle(brush, ClientRectangle);

        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        if (Placeholder)
        {
            TextRenderer.DrawText(e.Graphics, messageText, Typography.Mono, ClientRectangle,
                p.TextTertiary, flags);
            return;
        }

        var x = 0;
        if (timeText.Length > 0)
        {
            var timeSize = TextRenderer.MeasureText(timeText, Typography.Mono,
                new Size(2000, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(e.Graphics, timeText, Typography.Mono,
                new Rectangle(x, 0, timeSize.Width + S(2), Height), p.TextTertiary, flags);
            x += timeSize.Width + S(8);
        }

        if (sourceText.Length > 0)
        {
            var srcSize = TextRenderer.MeasureText(sourceText, Typography.MonoBold,
                new Size(2000, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var srcWidth = Math.Max(S(38), srcSize.Width);
            TextRenderer.DrawText(e.Graphics, sourceText, Typography.MonoBold,
                new Rectangle(x, 0, srcWidth + S(2), Height), sourceColor, flags);
            x += srcWidth + S(8);
        }

        var messageWidth = Math.Max(0, Width - x);
        TextRenderer.DrawText(e.Graphics, messageText, Typography.Mono,
            new Rectangle(x, 0, messageWidth, Height), p.TextPrimary,
            flags | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}
