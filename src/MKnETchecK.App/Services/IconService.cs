using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace MKnETchecK.App.Services;

public sealed record BuiltinIcon(string Key, string Name);

public static class IconService
{
    public static readonly IReadOnlyList<BuiltinIcon> Builtin = new List<BuiltinIcon>
    {
        new("server", "Servidor"), new("router", "Router"), new("switch", "Switch"), new("computer", "Computadora"),
        new("internet", "Internet"), new("camera", "Cámara IP"), new("web", "Página web"), new("database", "Base de datos"),
        new("emby", "Emby"), new("ftp", "FTP"), new("dns", "DNS"), new("http", "HTTP"), new("https", "HTTPS"),
        new("tcp", "TCP"), new("udp", "UDP"), new("mikrotik", "MikroTik"), new("netdevice", "Dispositivo de red"),
    };

    private static readonly Dictionary<string, ImageSource?> Cache = new();

    public static ImageSource? Load(string? key)
    {
        if (string.IsNullOrEmpty(key)) key = "server";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var hit)) return hit;
            ImageSource? img = null;
            try { img = AssetStore.IsCustom(key) ? LoadCustom(AssetStore.Resolve(true, key)) : LoadBuiltin(key); }
            catch (Exception ex) { Log.Write($"IconService: no se pudo cargar '{key}': {ex.Message}"); }
            img ??= key == "server" ? null : Load("server");
            Cache[key] = img;
            return img;
        }
    }

    private static ImageSource LoadBuiltin(string key)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri($"pack://application:,,,/Assets/icons/{key}.png", UriKind.Absolute);
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.EndInit(); bi.Freeze();
        return bi;
    }

    private static ImageSource? LoadCustom(string? path)
    {
        if (path == null) return null;
        if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            var settings = new WpfDrawingSettings { IncludeRuntime = false, TextAsGeometry = true, OptimizePath = true };
            using var reader = new FileSvgReader(settings);
            DrawingGroup? dg = reader.Read(path);
            if (dg == null) return null;
            var di = new DrawingImage(dg); di.Freeze();
            return di;
        }
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.CacheOption = BitmapCacheOption.OnLoad;   // no deja el archivo bloqueado
        bi.DecodePixelWidth = 128;
        bi.EndInit(); bi.Freeze();
        return bi;
    }

    public static void Invalidate(string key) { lock (Cache) Cache.Remove(key); }
}
