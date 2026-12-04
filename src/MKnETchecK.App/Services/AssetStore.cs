namespace MKnETchecK.App.Services;

/// <summary>
/// Copia los íconos/sonidos personalizados a la carpeta de datos de la aplicación para que no se rompan si el usuario mueve
/// o borra el archivo original. Las claves guardadas en la configuración tienen la forma "file:nombre.ext".
/// </summary>
public static class AssetStore
{
    public const string Prefix = "file:";

    public static string Import(bool isIcon, string sourcePath)
    {
        var dir = isIcon ? AppPaths.IconsDir : AppPaths.SoundsDir;
        Directory.CreateDirectory(dir);
        var safe = new string(Path.GetFileName(sourcePath).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        var name = Guid.NewGuid().ToString("N")[..8] + "_" + safe;
        File.Copy(sourcePath, Path.Combine(dir, name), true);
        return Prefix + name;
    }

    public static bool IsCustom(string? key) => key != null && key.StartsWith(Prefix, StringComparison.Ordinal);

    public static string? Resolve(bool isIcon, string? key)
    {
        if (!IsCustom(key)) return null;
        var name = Path.GetFileName(key!.Substring(Prefix.Length)); // evita rutas relativas maliciosas en configuraciones importadas
        var p = Path.Combine(isIcon ? AppPaths.IconsDir : AppPaths.SoundsDir, name);
        return File.Exists(p) ? p : null;
    }

    public static string Display(string? key) => IsCustom(key) ? key!.Substring(Prefix.Length).Split('_', 2).Last() : "";
}
