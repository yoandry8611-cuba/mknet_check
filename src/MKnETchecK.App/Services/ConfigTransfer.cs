using System.Text.Json;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Services;

public sealed class AssetBlob { public string Kind { get; set; } = ""; public string Name { get; set; } = ""; public string Base64 { get; set; } = ""; }

public sealed class ConfigBundle
{
    public int Version { get; set; } = 1;
    public string App { get; set; } = "MKnETchecK";
    public DateTime ExportedUtc { get; set; } = DateTime.UtcNow;
    public AppSettings Settings { get; set; } = new();
    public List<CheckerConfig> Checkers { get; set; } = new();
    public List<AssetBlob> Assets { get; set; } = new();
}

public static class ConfigTransfer
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private const long MaxAssetBytes = 15 * 1024 * 1024;

    public static void Export(CheckerManager m, string path)
    {
        var b = new ConfigBundle { Settings = m.Settings, Checkers = m.Checkers.Select(v => v.Config).ToList() };
        var seen = new HashSet<string>();
        void Add(bool icon, string? key)
        {
            if (!AssetStore.IsCustom(key) || !seen.Add((icon ? "i:" : "s:") + key)) return;
            var p = AssetStore.Resolve(icon, key); if (p == null) return;
            var fi = new FileInfo(p); if (fi.Length > MaxAssetBytes) return;
            b.Assets.Add(new AssetBlob { Kind = icon ? "icon" : "sound", Name = key!.Substring(AssetStore.Prefix.Length), Base64 = Convert.ToBase64String(File.ReadAllBytes(p)) });
        }
        foreach (var c in b.Checkers) { Add(true, c.IconKey); Add(false, c.UpSound); Add(false, c.DownSound); }
        File.WriteAllText(path, JsonSerializer.Serialize(b, Opt));
    }

    public sealed record ImportResult(int Imported, int Skipped, string? Error);

    public static ConfigBundle? Read(string path, out string? error)
    {
        error = null;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Length > 200 * 1024 * 1024) { error = "El archivo es demasiado grande."; return null; }
            var b = JsonSerializer.Deserialize<ConfigBundle>(File.ReadAllText(path), Opt);
            if (b == null || b.App != "MKnETchecK") { error = "El archivo no es una configuración de MKnETchecK."; return null; }
            return b;
        }
        catch (Exception ex) { error = "No se pudo leer el archivo: " + ex.Message; return null; }
    }

    public static void RestoreAssets(ConfigBundle b)
    {
        AppPaths.EnsureDirs();
        foreach (var a in b.Assets)
        {
            try
            {
                var name = Path.GetFileName(a.Name); if (string.IsNullOrEmpty(name)) continue;
                var dir = a.Kind == "icon" ? AppPaths.IconsDir : AppPaths.SoundsDir;
                var target = Path.Combine(dir, name);
                if (!File.Exists(target)) File.WriteAllBytes(target, Convert.FromBase64String(a.Base64));
            }
            catch (Exception ex) { Log.Write("Import asset: " + ex.Message); }
        }
    }
}
