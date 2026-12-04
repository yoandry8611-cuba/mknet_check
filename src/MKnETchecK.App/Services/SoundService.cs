using System.Media;
using System.Windows.Media;

namespace MKnETchecK.App.Services;

/// <summary>Reproduce sonidos de cambio de estado (WAV, MP3, WMA, etc. mediante MediaPlayer). Debe llamarse desde el hilo de interfaz.</summary>
public sealed class SoundService
{
    private readonly List<MediaPlayer> _active = new();
    private string? _lastPath; private DateTime _lastAt = DateTime.MinValue;
    private const int MaxSimultaneous = 4;

    public static string DefaultUp => Path.Combine(AppPaths.DefaultSoundsDir, "up.wav");
    public static string DefaultDown => Path.Combine(AppPaths.DefaultSoundsDir, "down.wav");

    public static string? PathFor(string? key, bool up)
    {
        var custom = AssetStore.Resolve(false, key);
        if (custom != null) return custom;
        var d = up ? DefaultUp : DefaultDown;
        return File.Exists(d) ? d : null;
    }

    /// <summary>Reproduce un sonido evitando ráfagas: si 40 equipos caen a la vez no suenan 40 alarmas idénticas.</summary>
    public void PlayTransition(string? key, bool up, double volume)
    {
        var path = PathFor(key, up);
        if (path == null) { SystemSounds.Exclamation.Play(); return; }
        var now = DateTime.UtcNow;
        if (path == _lastPath && (now - _lastAt).TotalMilliseconds < 600) return;
        _lastPath = path; _lastAt = now;
        Play(path, volume);
    }

    /// <summary>Vista previa desde el editor (ignora silencio global).</summary>
    public void Preview(string? key, bool up, double volume)
    {
        var path = PathFor(key, up);
        if (path == null) { SystemSounds.Beep.Play(); return; }
        Play(path, volume);
    }

    private void Play(string path, double volume)
    {
        if (_active.Count >= MaxSimultaneous) return;
        try
        {
            var p = new MediaPlayer { Volume = Math.Clamp(volume, 0, 1) };
            void Done() { try { p.Close(); } catch { } _active.Remove(p); }
            p.MediaEnded += (_, _) => Done();
            p.MediaFailed += (_, _) => { Done(); SystemSounds.Exclamation.Play(); };
            _active.Add(p);
            p.Open(new Uri(path, UriKind.Absolute));
            p.Play();
            // Seguro anti-fugas: si por algún motivo nunca llega MediaEnded, liberamos pasados 30 s.
            _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (_active.Contains(p)) Done(); })));
        }
        catch (Exception ex) { Log.Write("SoundService: " + ex.Message); }
    }
}
