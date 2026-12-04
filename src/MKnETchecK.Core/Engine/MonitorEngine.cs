using System.Collections.Concurrent;
using MKnETchecK.Core.Checks;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Engine;

/// <summary>
/// Motor de monitorización independiente de la interfaz. Administra un bucle ligero (async, sin hilo dedicado)
/// por chequeador y limita las comprobaciones simultáneas para no saturar CPU, sockets ni red.
/// Los eventos se disparan en hilos del ThreadPool: la UI debe pasar al hilo de interfaz.
/// </summary>
public sealed class MonitorEngine : IDisposable
{
    private readonly ConcurrentDictionary<string, CheckerRunner> _runners = new();
    private readonly Func<CheckType, ICheck> _checkFor;
    private SemaphoreSlim _gate;
    private volatile bool _paused;
    private bool _disposed;

    public MonitorEngine(int maxConcurrentChecks = 100, Func<CheckType, ICheck>? checkFactory = null)
    {
        _gate = new SemaphoreSlim(Math.Max(1, maxConcurrentChecks));
        _checkFor = checkFactory ?? CheckFactory.For;
    }

    internal SemaphoreSlim Gate => _gate;
    internal ICheck CheckFor(CheckType t) => _checkFor(t);

    public event EventHandler<CheckCompletedEventArgs>? CheckCompleted;
    public event EventHandler<StateChangedEventArgs>? StateChanged;

    public bool IsGloballyPaused => _paused;
    public int Count => _runners.Count;

    internal void RaiseCheckCompleted(CheckCompletedEventArgs e) { try { CheckCompleted?.Invoke(this, e); } catch { } }
    internal void RaiseStateChanged(StateChangedEventArgs e) { try { StateChanged?.Invoke(this, e); } catch { } }

    public void Add(CheckerConfig cfg)
    {
        if (_disposed) return;
        var runner = new CheckerRunner(this, cfg, null);
        if (!_runners.TryAdd(cfg.Id, runner)) throw new InvalidOperationException("Ya existe un chequeador con ese Id.");
        runner.Start();
    }

    /// <summary>Aplica cambios. Si cambia lo que se monitoriza, reinicia el estado; si solo cambia el aspecto/intervalo, no interrumpe nada.</summary>
    public async Task UpdateAsync(CheckerConfig cfg)
    {
        if (!_runners.TryGetValue(cfg.Id, out var runner)) { Add(cfg); return; }
        if (runner.Config.MonitorSignature() == cfg.MonitorSignature()) { runner.SetConfig(cfg); return; }
        await RemoveAsync(cfg.Id).ConfigureAwait(false);
        Add(cfg);
    }

    public async Task RemoveAsync(string id)
    {
        if (_runners.TryRemove(id, out var r)) await r.StopAsync().ConfigureAwait(false);
    }

    public CheckerSnapshot? GetSnapshot(string id) => _runners.TryGetValue(id, out var r) ? r.Snapshot() : null;
    public IReadOnlyList<CheckerSnapshot> GetSnapshots() => _runners.Values.Select(r => r.Snapshot()).ToList();

    public void SetGloballyPaused(bool paused)
    {
        _paused = paused;
        foreach (var r in _runners.Values) r.Poke();
    }

    /// <summary>Fuerza una comprobación inmediata de un chequeador.</summary>
    public void CheckNow(string id) { if (_runners.TryGetValue(id, out var r)) r.Poke(); }

    public void SetMaxConcurrency(int max)
    {
        var old = _gate; _gate = new SemaphoreSlim(Math.Max(1, max));
        // Las comprobaciones en curso liberan el semáforo antiguo; las nuevas usan el nuevo.
        _ = old;
    }

    public async Task StopAllAsync()
    {
        var all = _runners.Values.ToList();
        _runners.Clear();
        await Task.WhenAll(all.Select(r => r.StopAsync())).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopAllAsync().GetAwaiter().GetResult();
    }
}
