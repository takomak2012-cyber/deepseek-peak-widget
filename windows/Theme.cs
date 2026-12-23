// DeepSeek Peak Widget — палитры тем и метрики масштабов (идентичны Linux-версии).
// Цвета хранятся как ARGB uint (0xAARRGGBB), чтобы модуль был чистым и тестируемым.
namespace DeepSeekPeakWidget;

public sealed record ThemeDef(string Id, string Label);

public sealed record ScaleDef(string Id, string Label);

public sealed class Palette
{
    public uint Bg1 { get; init; }
    public uint Bg2 { get; init; }
    public uint Bg3 { get; init; }
    public uint Glow1 { get; init; }
    public uint Glow2 { get; init; }
    public uint Text { get; init; }
    public uint TextSoft { get; init; }
    public uint TextMuted { get; init; }
    public uint TextDim { get; init; }
    public uint Accent { get; init; }
    public uint Peak { get; init; }
    public uint PeakFg { get; init; }
    public uint Offpeak { get; init; }
    public uint OffpeakFg { get; init; }
    public uint Surface { get; init; }
    public uint SurfaceBorder { get; init; }
    public uint Track { get; init; }
    public double ShadowAlpha { get; init; }
    public bool Light { get; init; }
}

public sealed class ScaleMetrics
{
    public float CardW { get; init; }
    public float CardPad { get; init; }
    public float Radius { get; init; }
    public float Logo { get; init; }
    public float Title { get; init; }
    public float Subtitle { get; init; }
    public float StatusFont { get; init; }
    public float StatusPadX { get; init; }
    public float StatusPadY { get; init; }
    public float Dot { get; init; }
    public float Caption { get; init; }
    public float Detail { get; init; }
    public float TileNum { get; init; }
    public float TileUnit { get; init; }
    public float TilePadV { get; init; }
    public float TileRadius { get; init; }
    public float GapHeader { get; init; }
    public float GapSmall { get; init; }
    public float GapTile { get; init; }
    public float TimelineHead { get; init; }
    public float Chip { get; init; }
    public float ChipPadX { get; init; }
    public float ChipPadY { get; init; }
    public float Footer { get; init; }
    public float Gear { get; init; }
    public float GearIcon { get; init; }
    public float TimelineH { get; init; }
    public float TimelineBar { get; init; }
    public float TickFont { get; init; }
    public float TickGap { get; init; }
}

public static class ThemeCatalog
{
    public static readonly IReadOnlyList<ThemeDef> Themes = new List<ThemeDef>
    {
        new("aurora", "Aurora · фиолетовая"),
        new("midnight", "Midnight · синяя"),
        new("sunset", "Sunset · закатная"),
        new("forest", "Forest · изумрудная"),
        new("frost", "Frost · светлая"),
    };

    public static readonly IReadOnlyList<ScaleDef> Scales = new List<ScaleDef>
    {
        new("compact", "Компактный"),
        new("normal", "Обычный"),
        new("large", "Крупный"),
    };

    public static readonly IReadOnlyList<string> ThemeIds = Themes.Select(t => t.Id).ToList();
    public static readonly IReadOnlyList<string> ScaleIds = Scales.Select(s => s.Id).ToList();

    private static readonly Dictionary<string, Palette> Palettes = new(StringComparer.Ordinal)
    {
        ["aurora"] = new Palette
        {
            Bg1 = 0xFF0B1024, Bg2 = 0xFF1B1740, Bg3 = 0xFF0A2033,
            Glow1 = 0xFF7C5CFF, Glow2 = 0xFF22D3EE,
            Text = 0xFFF7F8FF, TextSoft = 0xFFD5DAF4, TextMuted = 0xFF9DA6C9, TextDim = 0xFF7882A8,
            Accent = 0xFF8E7CFF, Peak = 0xFFFF8F5E, PeakFg = 0xFFFFC2A6,
            Offpeak = 0xFF3DE0B0, OffpeakFg = 0xFF8FF3D8,
            Surface = 0x11FFFFFF, SurfaceBorder = 0x18FFFFFF, Track = 0x14FFFFFF,
            ShadowAlpha = 0.62, Light = false,
        },
        ["midnight"] = new Palette
        {
            Bg1 = 0xFF050812, Bg2 = 0xFF0D1529, Bg3 = 0xFF081223,
            Glow1 = 0xFF4C7DFF, Glow2 = 0xFF8B5CF6,
            Text = 0xFFF4F7FF, TextSoft = 0xFFCFD9F3, TextMuted = 0xFF8D9ABD, TextDim = 0xFF647294,
            Accent = 0xFF6F9BFF, Peak = 0xFFFF9F43, PeakFg = 0xFFFFC078,
            Offpeak = 0xFF2DD4BF, OffpeakFg = 0xFF7EEADB,
            Surface = 0x0FFFFFFF, SurfaceBorder = 0x17FFFFFF, Track = 0x13FFFFFF,
            ShadowAlpha = 0.66, Light = false,
        },
        ["sunset"] = new Palette
        {
            Bg1 = 0xFF1A0E1E, Bg2 = 0xFF2C1434, Bg3 = 0xFF1B1022,
            Glow1 = 0xFFFF6B6B, Glow2 = 0xFFFFB86B,
            Text = 0xFFFFF8F4, TextSoft = 0xFFEBD7DE, TextMuted = 0xFFBEA4B2, TextDim = 0xFF917887,
            Accent = 0xFFFF8E72, Peak = 0xFFFFB347, PeakFg = 0xFFFFD08A,
            Offpeak = 0xFF5EEAD4, OffpeakFg = 0xFF9CF3E6,
            Surface = 0x11FFFFFF, SurfaceBorder = 0x1AFFFFFF, Track = 0x16FFFFFF,
            ShadowAlpha = 0.64, Light = false,
        },
        ["forest"] = new Palette
        {
            Bg1 = 0xFF071A17, Bg2 = 0xFF0D2B26, Bg3 = 0xFF071E20,
            Glow1 = 0xFF22C58B, Glow2 = 0xFF2DD4BF,
            Text = 0xFFF2FFF9, TextSoft = 0xFFC9E9DD, TextMuted = 0xFF8DB4A7, TextDim = 0xFF64897D,
            Accent = 0xFF34D399, Peak = 0xFFFBBF24, PeakFg = 0xFFFDE08A,
            Offpeak = 0xFF5EEAD4, OffpeakFg = 0xFFA7F3E4,
            Surface = 0x11FFFFFF, SurfaceBorder = 0x1AFFFFFF, Track = 0x16FFFFFF,
            ShadowAlpha = 0.62, Light = false,
        },
        ["frost"] = new Palette
        {
            Bg1 = 0xFFF9FBFF, Bg2 = 0xFFE8F0FF, Bg3 = 0xFFEEFAFF,
            Glow1 = 0xFF8EA8FF, Glow2 = 0xFF67D5F5,
            Text = 0xFF13203D, TextSoft = 0xFF334669, TextMuted = 0xFF617293, TextDim = 0xFF8795AF,
            Accent = 0xFF3B6CFF, Peak = 0xFFF97316, PeakFg = 0xFFC2410C,
            Offpeak = 0xFF0D9488, OffpeakFg = 0xFF0F766E,
            Surface = 0x0E142D5F, SurfaceBorder = 0x1A142D5F, Track = 0x17142D5F,
            ShadowAlpha = 0.26, Light = true,
        },
    };

    private static readonly Dictionary<string, ScaleMetrics> Metrics = new(StringComparer.Ordinal)
    {
        ["compact"] = new ScaleMetrics
        {
            CardW = 336, CardPad = 18, Radius = 22, Logo = 32,
            Title = 15.5f, Subtitle = 9.6f, StatusFont = 9.0f,
            StatusPadX = 8, StatusPadY = 3.5f, Dot = 11,
            Caption = 11.5f, Detail = 9.6f, TileNum = 30, TileUnit = 8.8f,
            TilePadV = 5, TileRadius = 12,
            GapHeader = 11, GapSmall = 7, GapTile = 6,
            TimelineHead = 9.3f, Chip = 8.8f, ChipPadX = 7, ChipPadY = 3,
            Footer = 8.7f, Gear = 24, GearIcon = 13,
            TimelineH = 28, TimelineBar = 7, TickFont = 8.0f, TickGap = 6,
        },
        ["normal"] = new ScaleMetrics
        {
            CardW = 392, CardPad = 22, Radius = 26, Logo = 38,
            Title = 17.5f, Subtitle = 10.8f, StatusFont = 10.2f,
            StatusPadX = 10, StatusPadY = 4.5f, Dot = 12,
            Caption = 12.5f, Detail = 10.6f, TileNum = 37, TileUnit = 10.0f,
            TilePadV = 6, TileRadius = 14,
            GapHeader = 13, GapSmall = 9, GapTile = 8,
            TimelineHead = 10.2f, Chip = 9.7f, ChipPadX = 8, ChipPadY = 3.5f,
            Footer = 9.5f, Gear = 26, GearIcon = 14,
            TimelineH = 31, TimelineBar = 8, TickFont = 8.6f, TickGap = 7,
        },
        ["large"] = new ScaleMetrics
        {
            CardW = 468, CardPad = 27, Radius = 30, Logo = 44,
            Title = 21.0f, Subtitle = 12.5f, StatusFont = 11.8f,
            StatusPadX = 12, StatusPadY = 5.5f, Dot = 14,
            Caption = 14.5f, Detail = 12.2f, TileNum = 45, TileUnit = 11.8f,
            TilePadV = 8, TileRadius = 17,
            GapHeader = 15, GapSmall = 11, GapTile = 10,
            TimelineHead = 11.8f, Chip = 11.2f, ChipPadX = 10, ChipPadY = 4.5f,
            Footer = 11.0f, Gear = 30, GearIcon = 16,
            TimelineH = 37, TimelineBar = 9, TickFont = 9.6f, TickGap = 8,
        },
    };

    public static Palette GetPalette(string? id)
        => id is not null && Palettes.TryGetValue(id, out var p) ? p : Palettes["aurora"];

    public static ScaleMetrics GetMetrics(string? id)
        => id is not null && Metrics.TryGetValue(id, out var m) ? m : Metrics["normal"];
}
