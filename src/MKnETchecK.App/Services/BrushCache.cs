using System.Windows.Media;

namespace MKnETchecK.App.Services;

public static class BrushCache
{
    private static readonly Dictionary<string, SolidColorBrush> Cache = new();

    public static SolidColorBrush Get(string? hex, string fallback = "#FFFFFFFF")
    {
        hex = string.IsNullOrWhiteSpace(hex) ? fallback : hex.Trim();
        lock (Cache)
        {
            if (Cache.TryGetValue(hex, out var b)) return b;
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(hex); } catch { c = (Color)ColorConverter.ConvertFromString(fallback); }
            b = new SolidColorBrush(c); b.Freeze();
            Cache[hex] = b;
            return b;
        }
    }

    public static string ToHex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    public static Color ParseColor(string? hex, string fallback = "#FFFFFFFF")
    {
        try { return (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? fallback : hex.Trim()); }
        catch { return (Color)ColorConverter.ConvertFromString(fallback); }
    }
}
