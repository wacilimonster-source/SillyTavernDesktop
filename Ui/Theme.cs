using System.Drawing.Text;

namespace SillyTavernTray.Ui;

internal enum StatusTone { Stopped, Running, Busy, Error }

internal sealed class Palette
{
    public Color Background { get; init; }
    public Color NavRail { get; init; }
    public Color Surface { get; init; }
    public Color SurfaceFooter { get; init; }
    public Color SurfaceHover { get; init; }
    public Color SurfaceMuted { get; init; }
    public Color Border { get; init; }
    public Color BorderStrong { get; init; }
    public Color CardHighlight { get; init; }
    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextTertiary { get; init; }
    public Color TextDisabled { get; init; }
    public Color Accent { get; init; }
    public Color AccentHover { get; init; }
    public Color AccentPressed { get; init; }
    public Color AccentSoft { get; init; }
    public Color OnAccent { get; init; }
    public Color OnDanger { get; init; }
    public Color Success { get; init; }
    public Color SuccessText { get; init; }
    public Color SuccessSoft { get; init; }
    public Color Warning { get; init; }
    public Color WarningText { get; init; }
    public Color WarningSoft { get; init; }
    public Color Danger { get; init; }
    public Color DangerText { get; init; }
    public Color DangerSoft { get; init; }
    public Color Purple { get; init; }
    public Color Teal { get; init; }
    public Color TealText { get; init; }
    public Color TealSoft { get; init; }
    public Color FocusRing { get; init; }

    public Color ToneColor(StatusTone tone) => tone switch
    {
        StatusTone.Running => Success,
        StatusTone.Busy => Warning,
        StatusTone.Error => Danger,
        _ => TextTertiary
    };

    public Color ToneText(StatusTone tone) => tone switch
    {
        StatusTone.Running => SuccessText,
        StatusTone.Busy => WarningText,
        StatusTone.Error => DangerText,
        _ => TextSecondary
    };

    public Color ToneSurface(StatusTone tone) => tone switch
    {
        StatusTone.Running => SuccessSoft,
        StatusTone.Busy => WarningSoft,
        StatusTone.Error => DangerSoft,
        _ => SurfaceMuted
    };
}

internal static class Theme
{
    public static Palette Current => Dark;

    public static readonly Palette Dark = new()
    {
        Background = Color.FromArgb(0x14, 0x16, 0x1A),
        NavRail = Color.FromArgb(0x19, 0x1C, 0x22),
        Surface = Color.FromArgb(0x1E, 0x21, 0x28),
        SurfaceFooter = Color.FromArgb(0x24, 0x28, 0x30),
        SurfaceHover = Color.FromArgb(0x2A, 0x2F, 0x39),
        SurfaceMuted = Color.FromArgb(0x24, 0x28, 0x30),
        Border = Color.FromArgb(0x2C, 0x31, 0x3B),
        BorderStrong = Color.FromArgb(0x3E, 0x45, 0x53),
        CardHighlight = Color.FromArgb(14, 0xFF, 0xFF, 0xFF),
        TextPrimary = Color.FromArgb(0xEC, 0xEF, 0xF4),
        TextSecondary = Color.FromArgb(0xA2, 0xAA, 0xB7),
        TextTertiary = Color.FromArgb(0x74, 0x7D, 0x8C),
        TextDisabled = Color.FromArgb(0x4E, 0x55, 0x62),
        Accent = Color.FromArgb(0x6E, 0x8B, 0xFF),
        AccentHover = Color.FromArgb(0x82, 0x9C, 0xFF),
        AccentPressed = Color.FromArgb(0x5B, 0x78, 0xEE),
        AccentSoft = Color.FromArgb(0x22, 0x2B, 0x45),
        OnAccent = Color.FromArgb(0x0E, 0x13, 0x26),
        OnDanger = Color.FromArgb(0x1C, 0x10, 0x10),
        Success = Color.FromArgb(0x3E, 0xC9, 0x82),
        SuccessText = Color.FromArgb(0x6C, 0xE0, 0xA3),
        SuccessSoft = Color.FromArgb(0x17, 0x2B, 0x22),
        Warning = Color.FromArgb(0xE5, 0xA9, 0x4C),
        WarningText = Color.FromArgb(0xF0, 0xBF, 0x70),
        WarningSoft = Color.FromArgb(0x2D, 0x24, 0x16),
        Danger = Color.FromArgb(0xE8, 0x6F, 0x68),
        DangerText = Color.FromArgb(0xF4, 0x93, 0x8D),
        DangerSoft = Color.FromArgb(0x30, 0x1C, 0x1C),
        Purple = Color.FromArgb(0xB7, 0x94, 0xF6),
        Teal = Color.FromArgb(0x2D, 0xD4, 0xBF),
        TealText = Color.FromArgb(0x5E, 0xEA, 0xD4),
        TealSoft = Color.FromArgb(0x15, 0x2C, 0x2B),
        FocusRing = Color.FromArgb(140, 0x6E, 0x8B, 0xFF)
    };
}
internal static class Typography
{
    public const string Family = "Microsoft YaHei UI";

    private static readonly string MonoFamilyName = ResolveMonoFamily();
    private static readonly string IconFamilyName = ResolveIconFamily();

    // Point sizes are derived from the v3 prototype's CSS pixel scale (pt = px * 0.75)
    // so the WinForms rendering keeps the same optical sizes as the design mockups.
    public static readonly Font Status = new(Family, 12.75f, FontStyle.Bold);
    public static readonly Font PageTitle = new(Family, 11.25f, FontStyle.Bold);
    public static readonly Font Title = new(Family, 10.5f, FontStyle.Bold);
    public static readonly Font CardTitle = new(Family, 10.875f, FontStyle.Bold);
    public static readonly Font CardSubtitle = new(Family, 10.125f, FontStyle.Bold);
    public static readonly Font Section = new(Family, 9.75f, FontStyle.Bold);
    public static readonly Font Body = new(Family, 9.375f);
    public static readonly Font Meta = new(Family, 9f);
    public static readonly Font Caption = new(Family, 8.625f);
    public static readonly Font CaptionBold = new(Family, 8.625f, FontStyle.Bold);
    public static readonly Font Button = new(Family, 9.375f);
    public static readonly Font ButtonBold = new(Family, 9.375f, FontStyle.Bold);
    public static readonly Font Mono = new(MonoFamilyName, 9f);
    public static readonly Font MonoBold = new(MonoFamilyName, 9f, FontStyle.Bold);

    private static readonly Dictionary<int, Font> IconFonts = new();

    public static Font IconFont(int pixelSize)
    {
        lock (IconFonts)
        {
            if (!IconFonts.TryGetValue(pixelSize, out var font))
            {
                font = new Font(IconFamilyName, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
                IconFonts[pixelSize] = font;
            }
            return font;
        }
    }

    private static string ResolveMonoFamily()
    {
        try
        {
            using var collection = new InstalledFontCollection();
            foreach (var family in collection.Families)
                if (string.Equals(family.Name, "Cascadia Mono", StringComparison.OrdinalIgnoreCase)) return "Cascadia Mono";
        }
        catch { }
        return "Consolas";
    }

    private static string ResolveIconFamily()
    {
        try
        {
            using var collection = new InstalledFontCollection();
            var names = collection.Families.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (names.Contains("Segoe Fluent Icons")) return "Segoe Fluent Icons";
            if (names.Contains("Segoe MDL2 Assets")) return "Segoe MDL2 Assets";
        }
        catch { }
        return "Segoe UI Symbol";
    }
}
