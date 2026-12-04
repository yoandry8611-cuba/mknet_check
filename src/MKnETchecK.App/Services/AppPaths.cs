namespace MKnETchecK.App.Services;

public static class AppPaths
{
    public const string MutexName = "MKnETchecK_SingleInstance_Mutex";   // el instalador (AppMutex) usa el mismo nombre
    public const string ShowEventName = "MKnETchecK_ShowWindow_Event";

    public static string DataDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MKnETchecK");
    public static string DbFile => Path.Combine(DataDir, "mknetcheck.db");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string IconsDir => Path.Combine(DataDir, "icons");
    public static string SoundsDir => Path.Combine(DataDir, "sounds");
    public static string DefaultSoundsDir => Path.Combine(AppContext.BaseDirectory, "Assets", "sounds");

    public static void EnsureDirs()
    {
        foreach (var d in new[] { DataDir, LogDir, IconsDir, SoundsDir }) Directory.CreateDirectory(d);
    }
}

public static class Log
{
    private static readonly object Gate = new();
    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                var f = Path.Combine(AppPaths.LogDir, "mknetcheck.log");
                if (File.Exists(f) && new FileInfo(f).Length > 1_000_000) File.Move(f, Path.Combine(AppPaths.LogDir, "mknetcheck.old.log"), true);
                File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
            }
        }
        catch { /* el registro nunca debe provocar fallos */ }
    }
}
