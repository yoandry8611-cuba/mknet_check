using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using MKnETchecK.App.Views;
using MKnETchecK.Core.Engine;
using MKnETchecK.Core.Models;
using MKnETchecK.Data;

namespace MKnETchecK.App.Services;

public sealed class StatsModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private int _t, _a, _i, _p, _c;
    public int Total { get => _t; set { _t = value; N(nameof(Total)); } }
    public int Active { get => _a; set { _a = value; N(nameof(Active)); } }
    public int Inactive { get => _i; set { _i = value; N(nameof(Inactive)); } }
    public int Paused { get => _p; set { _p = value; N(nameof(Paused)); } }
    public int Checking { get => _c; set { _c = value; N(nameof(Checking)); } }
    private void N(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>Núcleo de la aplicación: une motor, historial, sonidos, ventanas flotantes y persistencia. Todo acceso es desde el hilo de interfaz.</summary>
public sealed class CheckerManager : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _ui;
    private readonly Dictionary<string, CheckerViewModel> _byId = new();
    private readonly Dictionary<string, CheckerWidget> _widgets = new();
    private readonly DispatcherTimer _statsTimer;
    private bool _dirty = true, _paused, _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string, string>? BalloonRequested;
    public event Action? SummaryChanged;

    public DataStore Store { get; }
    public MonitorEngine Engine { get; private set; } = null!;
    public HistoryRecorder Recorder { get; }
    public SoundService Sounds { get; } = new();
    public AppSettings Settings { get; private set; }
    public ObservableCollection<CheckerViewModel> Checkers { get; } = new();
    public StatsModel Stats { get; } = new();

    public CheckerManager(DataStore store, Dispatcher ui)
    {
        Store = store; _ui = ui;
        Settings = store.LoadSettings();
        Settings.StartWithWindows = StartupService.IsEnabled();   // el registro de Windows es la fuente de verdad
        Recorder = new HistoryRecorder(store) { RetentionDays = Settings.HistoryRetentionDays };
        _statsTimer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(500) };
        _statsTimer.Tick += (_, _) => { if (_dirty) { _dirty = false; RecomputeStats(); } };
    }

    // ---------------- Estado global (enlazado a la UI) ----------------
    public bool IsGloballyPaused => _paused;
    public bool GlobalMute => Settings.GlobalMute;
    public bool WidgetsVisible => Settings.WidgetsVisible;
    public string PauseButtonText => _paused ? "Reanudar todos" : "Pausar todos";
    public string PauseButtonGlyph => _paused ? "\uE768" : "\uE769";
    public string WidgetsButtonText => Settings.WidgetsVisible ? "Ocultar recuadros" : "Mostrar recuadros";
    public string MuteButtonText => Settings.GlobalMute ? "Activar sonidos" : "Silenciar todo";
    public string MuteButtonGlyph => Settings.GlobalMute ? "\uE767" : "\uE74F";
    private void NotifyGlobal() { foreach (var n in new[] { nameof(IsGloballyPaused), nameof(GlobalMute), nameof(WidgetsVisible), nameof(PauseButtonText), nameof(PauseButtonGlyph), nameof(WidgetsButtonText), nameof(MuteButtonText), nameof(MuteButtonGlyph) }) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n)); SummaryChanged?.Invoke(); }

    // ---------------- Arranque ----------------
    public void Initialize()
    {
        Engine = new MonitorEngine(Settings.MaxConcurrentChecks);
        Engine.StateChanged += OnEngineState;
        Engine.CheckCompleted += OnEngineCheck;
        foreach (var cfg in Store.LoadCheckers().OrderBy(c => c.SortOrder)) AddInternal(cfg);
        _statsTimer.Start();
        RecomputeStats();
        try { Store.Purge(Settings.HistoryRetentionDays); } catch { }
    }

    public CheckerViewModel? Find(string id) => _byId.TryGetValue(id, out var v) ? v : null;

    private CheckerViewModel AddInternal(CheckerConfig cfg)
    {
        var vm = new CheckerViewModel(cfg, this);
        _byId[cfg.Id] = vm; Checkers.Add(vm);
        Engine.Add(cfg);
        if (cfg.WidgetVisible && Settings.WidgetsVisible) ShowWidget(vm);
        _dirty = true;
        return vm;
    }

    // ---------------- Eventos del motor (hilos del ThreadPool) ----------------
    private void OnEngineState(object? s, StateChangedEventArgs e)
    {
        try { Recorder.OnState(e.Config, e.NewState, e.Result); } catch (Exception ex) { Log.Write("Recorder.OnState: " + ex.Message); }
        _ui.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (_disposed || !_byId.TryGetValue(e.Config.Id, out var vm)) return;
            vm.Apply(e.Snapshot);
            _dirty = true;
            if (e.IsStableTransition) OnTransition(vm, e);
        }));
    }

    private void OnEngineCheck(object? s, CheckCompletedEventArgs e)
    {
        try { Recorder.OnCheck(e.Config.Id, e.Result); } catch { }
        _ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!_disposed && _byId.TryGetValue(e.Config.Id, out var vm)) vm.Apply(e.Snapshot);
        }));
    }

    /// <summary>Solo se llega aquí en un cambio REAL ACTIVO↔INACTIVO (nunca en cada comprobación de 3 s).</summary>
    private void OnTransition(CheckerViewModel vm, StateChangedEventArgs e)
    {
        var cfg = vm.Config;
        bool up = e.NewState == CheckerState.Active;
        if (!Settings.GlobalMute && cfg.SoundEnabled && (up ? cfg.UpSoundEnabled : cfg.DownSoundEnabled))
            Sounds.PlayTransition(up ? cfg.UpSound : cfg.DownSound, up, cfg.SoundVolume);
        if (Settings.ShowBalloonNotifications && cfg.NotifyOnChange)
            BalloonRequested?.Invoke(cfg.Name, up ? $"Vuelve a estar ACTIVO ({cfg.DisplayTarget})" : $"Dejó de responder ({cfg.DisplayTarget}): {e.Result?.Error}");
    }

    private void RecomputeStats()
    {
        int a = 0, i = 0, p = 0, c = 0;
        foreach (var v in Checkers) switch (v.State) { case CheckerState.Active: a++; break; case CheckerState.Inactive: i++; break; case CheckerState.Paused: p++; break; default: c++; break; }
        Stats.Total = Checkers.Count; Stats.Active = a; Stats.Inactive = i; Stats.Paused = p; Stats.Checking = c;
        SummaryChanged?.Invoke();
    }

    // ---------------- Operaciones sobre chequeadores ----------------
    public CheckerConfig NewDefaultConfig() => new()
    {
        IntervalSeconds = Settings.DefaultIntervalSeconds, TimeoutMs = Settings.DefaultTimeoutMs,
        Name = $"Chequeador {Checkers.Count + 1}",
    };

    public CheckerViewModel Add(CheckerConfig cfg)
    {
        cfg.SortOrder = Checkers.Count == 0 ? 0 : Checkers.Max(c => c.Config.SortOrder) + 1;
        if (cfg.WinX == null) AssignDefaultPlacement(cfg);
        Store.SaveChecker(cfg);
        return AddInternal(cfg);
    }

    public void Edit(CheckerViewModel vm, CheckerConfig cfg)
    {
        cfg.Id = vm.Id; cfg.SortOrder = vm.Config.SortOrder;
        if (_widgets.TryGetValue(vm.Id, out var w)) { var r = w.GetBoundsPx(); if (r != null) { cfg.WinX = r.Value.x; cfg.WinY = r.Value.y; cfg.WinW = r.Value.w; cfg.WinH = r.Value.h; } }
        else { cfg.WinX ??= vm.Config.WinX; cfg.WinY ??= vm.Config.WinY; cfg.WinW ??= vm.Config.WinW; cfg.WinH ??= vm.Config.WinH; }
        Store.SaveChecker(cfg);
        vm.UpdateConfig(cfg);
        _ = ApplyToEngineAsync(vm);
        SyncWidget(vm);
        _dirty = true;
    }

    private async Task ApplyToEngineAsync(CheckerViewModel vm)
    {
        try { await Engine.UpdateAsync(vm.Config); }
        catch (Exception ex) { Log.Write("UpdateAsync: " + ex.Message); }
        var snap = Engine.GetSnapshot(vm.Id);
        if (snap != null) _ui.BeginInvoke(new Action(() => { if (!_disposed) { vm.Apply(snap); _dirty = true; } }));
    }

    public void Remove(CheckerViewModel vm)
    {
        CloseWidget(vm.Id);
        _byId.Remove(vm.Id); Checkers.Remove(vm);
        _ = Engine.RemoveAsync(vm.Id);
        Recorder.Forget(vm.Id);
        Store.DeleteChecker(vm.Id);
        _dirty = true;
    }

    public CheckerViewModel Duplicate(CheckerViewModel vm)
    {
        var c = vm.Config.Clone();
        c.Id = Guid.NewGuid().ToString("N"); c.Name = vm.Config.Name + " (copia)";
        if (_widgets.TryGetValue(vm.Id, out var w) && w.GetBoundsPx() is { } r) { c.WinX = r.x + 36; c.WinY = r.y + 36; c.WinW = r.w; c.WinH = r.h; }
        else if (c.WinX != null) { c.WinX += 36; c.WinY += 36; }
        return Add(c);
    }

    public void SetEnabled(CheckerViewModel vm, bool enabled)
    {
        var c = vm.Config.Clone(); c.Enabled = enabled;
        Store.SaveChecker(c); vm.UpdateConfig(c);
        _ = ApplyToEngineAsync(vm);
        if (!enabled) vm.PreviewStatePaused();
    }

    public void CheckNow(CheckerViewModel vm) => Engine.CheckNow(vm.Id);

    public void SetWidgetVisible(CheckerViewModel vm, bool visible)
    {
        var c = vm.Config.Clone(); c.WidgetVisible = visible;
        if (_widgets.TryGetValue(vm.Id, out var w) && w.GetBoundsPx() is { } r) { c.WinX = r.x; c.WinY = r.y; c.WinW = r.w; c.WinH = r.h; }
        Store.SaveChecker(c); vm.UpdateConfig(c);
        SyncWidget(vm);
    }

    // ---------------- Recuadros flotantes ----------------
    private void SyncWidget(CheckerViewModel vm)
    {
        bool want = vm.Config.WidgetVisible && Settings.WidgetsVisible;
        if (want) ShowWidget(vm); else CloseWidget(vm.Id);
    }

    private void ShowWidget(CheckerViewModel vm)
    {
        if (_widgets.TryGetValue(vm.Id, out var existing)) { existing.ApplyGlobalWindowSettings(); if (!existing.IsVisible) existing.Show(); return; }
        var w = new CheckerWidget(vm, this);
        _widgets[vm.Id] = w;
        w.Show();
    }

    private void CloseWidget(string id)
    {
        if (_widgets.Remove(id, out var w)) { w.PrepareClose(); w.Close(); }
    }

    public void SaveWidgetBounds(string id, (int x, int y, int w, int h) r)
    {
        if (_disposed || !_byId.TryGetValue(id, out var vm)) return;
        var c = vm.Config; c.WinX = r.x; c.WinY = r.y; c.WinW = r.w; c.WinH = r.h;
        try { Store.SaveChecker(c); } catch (Exception ex) { Log.Write("SaveWidgetBounds: " + ex.Message); }
    }

    /// <summary>Posición inicial en cascada en la esquina superior derecha del monitor principal (píxeles físicos).</summary>
    private void AssignDefaultPlacement(CheckerConfig cfg)
    {
        double scale = NativeMethods.GetDpiForSystem() / 96.0;
        int w = (int)(250 * scale), h = (int)(104 * scale), gap = (int)(10 * scale);
        var wa = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        int n = Checkers.Count, perCol = Math.Max(1, (wa.Height - gap) / (h + gap));
        int col = n / perCol, row = n % perCol;
        cfg.WinW = w; cfg.WinH = h;
        cfg.WinX = Math.Max(wa.Left, wa.Right - (w + gap) * (col + 1));
        cfg.WinY = wa.Top + gap + row * (h + gap);
    }

    public void SetWidgetsVisible(bool visible)
    {
        Settings.WidgetsVisible = visible; Store.SaveSettings(Settings);
        foreach (var vm in Checkers.ToList()) SyncWidget(vm);
        NotifyGlobal();
    }

    public void ToggleWidgetsVisible() => SetWidgetsVisible(!Settings.WidgetsVisible);

    // ---------------- Pausa / silencio / ajustes ----------------
    public void SetGlobalPaused(bool paused)
    {
        _paused = paused; Engine.SetGloballyPaused(paused); NotifyGlobal();
    }

    public void SetMute(bool mute) { Settings.GlobalMute = mute; Store.SaveSettings(Settings); NotifyGlobal(); }

    public void ApplySettings(AppSettings s)
    {
        bool startupChanged = s.StartWithWindows != StartupService.IsEnabled();
        Settings = s;
        if (startupChanged) StartupService.SetEnabled(s.StartWithWindows);
        Store.SaveSettings(s);
        Recorder.RetentionDays = s.HistoryRetentionDays;
        Engine.SetMaxConcurrency(s.MaxConcurrentChecks);
        foreach (var vm in Checkers.ToList()) SyncWidget(vm);
        foreach (var w in _widgets.Values) w.ApplyGlobalWindowSettings();
        foreach (var vm in Checkers) vm.UpdateConfig(vm.Config);   // refresca transparencia global
        NotifyGlobal();
    }

    public void RestoreDefaultSettings()
    {
        var d = new AppSettings { StartWithWindows = StartupService.IsEnabled() };
        ApplySettings(d);
    }

    // ---------------- Exportar / importar ----------------
    public void ExportConfig(string path) { SaveAllBounds(); ConfigTransfer.Export(this, path); }

    public (int imported, int skipped) ImportConfig(ConfigBundle b, bool replace)
    {
        ConfigTransfer.RestoreAssets(b);
        if (replace)
        {
            foreach (var vm in Checkers.ToList()) Remove(vm);
            var s = b.Settings; s.StartWithWindows = Settings.StartWithWindows; ApplySettings(s);
        }
        int ok = 0, bad = 0;
        foreach (var c in b.Checkers)
        {
            if (c.Validate() != null) { bad++; continue; }
            if (_byId.ContainsKey(c.Id)) c.Id = Guid.NewGuid().ToString("N");
            Add(c); ok++;
        }
        return (ok, bad);
    }

    private void SaveAllBounds()
    {
        foreach (var (id, w) in _widgets) if (w.GetBoundsPx() is { } r) SaveWidgetBounds(id, r);
    }

    public IEnumerable<CheckerViewModel> AllCheckers => Checkers.ToList();

    // ---------------- Cierre ----------------
    public void Shutdown()
    {
        if (_disposed) return;
        _statsTimer.Stop();
        try { SaveAllBounds(); } catch { }
        _disposed = true;
        try { Engine.StopAllAsync().Wait(TimeSpan.FromSeconds(4)); } catch { }
        try { Recorder.Shutdown(_byId.Keys.ToList()); } catch (Exception ex) { Log.Write("Recorder.Shutdown: " + ex.Message); }
        foreach (var w in _widgets.Values.ToList()) { w.PrepareClose(); w.Close(); }
        _widgets.Clear();
        try { Store.Dispose(); } catch { }
    }

    public void Dispose() => Shutdown();
}
