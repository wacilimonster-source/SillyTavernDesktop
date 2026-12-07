namespace SillyTavernTray.Ui;

internal static class TrayMenuTags
{
    public static bool IsDanger(object? tag) =>
        tag as string == "danger" || (tag is ValueTuple<string?, string?> pair && pair.Item1 == "danger");

    public static string? Hint(object? tag) =>
        tag is ValueTuple<string?, string?> pair && !string.IsNullOrEmpty(pair.Item2) ? pair.Item2 : null;
}

internal sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
{
    public TrayMenuRenderer() : base(new TrayColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        // Clear() ignores the clip rectangle and repaints the whole window surface, which
        // stomps on the popup's shadow/edge pixels. Filling the client rectangle keeps the
        // repaint inside the region the renderer actually owns.
        using var brush = new SolidBrush(Theme.Current.Surface);
        e.Graphics.FillRectangle(brush, e.ToolStrip.ClientRectangle);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var p = Theme.Current;
        using var pen = new Pen(p.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(Theme.Current.Surface);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected) return;
        var p = Theme.Current;
        var danger = TrayMenuTags.IsDanger(e.Item.Tag);
        var bounds = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
        Draw.FillRounded(e.Graphics, bounds, 6, danger ? p.DangerSoft : p.AccentSoft);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var p = Theme.Current;
        var color = !e.Item.Enabled ? p.TextDisabled
            : TrayMenuTags.IsDanger(e.Item.Tag) ? p.DangerText
            : p.TextPrimary;
        var rect = e.TextRectangle;
        if (rect.Width <= 0 || rect.Height <= 0)
            rect = new Rectangle(e.Item.Bounds.X + 34, e.Item.Bounds.Y, e.Item.Bounds.Width - 40, e.Item.Bounds.Height);
        var hint = TrayMenuTags.Hint(e.Item.Tag);
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
        if (hint is not null)
        {
            var hintSize = TextRenderer.MeasureText(hint, Typography.Caption, new Size(4000, 100), TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, e.Text, e.Item.Font,
                new Rectangle(rect.X, rect.Y, Math.Max(0, rect.Width - hintSize.Width - 10), rect.Height), color, flags);
            TextRenderer.DrawText(e.Graphics, hint, Typography.Caption,
                new Rectangle(Math.Max(rect.X, rect.Right - hintSize.Width), rect.Y, hintSize.Width, rect.Height),
                p.TextTertiary, flags);
            return;
        }
        TextRenderer.DrawText(e.Graphics, e.Text, e.Item.Font, rect, color, flags);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var p = Theme.Current;
        var y = e.Item.Height / 2;
        using var pen = new Pen(p.Border);
        e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Image is null) return;
        var rect = new Rectangle(e.ImageRectangle.X, e.ImageRectangle.Y, e.ImageRectangle.Width, e.ImageRectangle.Height);
        e.Graphics.DrawImage(e.Image, rect);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { }
}

internal sealed class TrayColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Current.Surface;
    public override Color ImageMarginGradientBegin => Theme.Current.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Current.Surface;
    public override Color ImageMarginGradientEnd => Theme.Current.Surface;
    public override Color MenuBorder => Theme.Current.Border;
    public override Color MenuItemBorder => Color.Transparent;
    public override Color MenuItemSelected => Theme.Current.AccentSoft;
    public override Color MenuItemSelectedGradientBegin => Theme.Current.AccentSoft;
    public override Color MenuItemSelectedGradientEnd => Theme.Current.AccentSoft;
    public override Color SeparatorDark => Theme.Current.Border;
    public override Color SeparatorLight => Theme.Current.Border;
}
