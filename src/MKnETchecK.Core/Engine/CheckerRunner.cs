using System.Diagnostics;
using MKnETchecK.Core.Checks;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Engine;

/// <summary>
/// Bucle de monitorización de UN chequeador. Un solo bucle secuencial por chequeador garantiza que nunca
/// se solapan dos comprobaciones; la espera (intervalo) se cuenta DESPUÉS de terminar cada ciclo.
/// </summary>
internal sealed class CheckerRunner
{
    private const int RollingWindow = 20;
    private const int CheckingDisplayDelayMs = 400;

    private readonly MonitorEngine _engine;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly Queue<bool> _window = new();
    private readonly object _lock = new();
    private Task? _loop;

    private volatile CheckerConfig _config;
    private CheckerState _display = CheckerState.Checking;
    private CheckerState? _stable;
    private CheckResult? _last;
    private int _failures;
    private DateTime? _lastChange;

    public string Id { get; }
    public CheckerConfig Config => _config;

    public CheckerRunner(MonitorEngine engine, CheckerConfig config, CheckerSnapshot? carry)
    {
        _engine = engine; _config = config.Clone(); Id = config.Id;
        if (carry != null)
        {
            _stable = carry.StableState; _display = carry.State == CheckerState.Checking ? CheckerState.Checking : carry.State;
            _last = carry.LastResult; _failures = carry.ConsecutiveFailures; _lastChange = carry.LastChangeUtc;
        }
    }

    public void Start() => _loop = Task.Run(LoopAsync);

    public void SetConfig(CheckerConfig cfg) { _config = cfg.Clone(); Poke(); }

    public void Poke()
    {
        if (_wake.CurrentCount == 0) { try { _wake.Release(); } catch (SemaphoreFullException) { } }
    }

    public async Task StopAsync()
    {
        _cts.Cancel();
        if (_loop != null) { try { await _loop.ConfigureAwait(false); } catch { } }
        _cts.Dispose();
    }

    public CheckerSnapshot Snapshot()
    {
        lock (_lock) return MakeSnapshot();
    }

    private CheckerSnapshot MakeSnapshot() => new(Id, _display, _stable, _last, _failures, LossLocked(), _lastChange);

    private double? LossLocked() => _config.Type == CheckType.Icmp && _window.Count > 0
        ? Math.Round(100.0 * _window.Count(x => !x) / _window.Count, 1) : null;

    private async Task LoopAsync()
    {
        var ct = _cts.Token;
        try
        {
            // Reparte el arranque de muchos chequeadores para no lanzar todo en el mismo instante.
            await Task.Delay(Random.Shared.Next(0, 400), ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested)
            {
                var cfg = _config;
                if (!cfg.Enabled || _engine.IsGloballyPaused)
                {
                    Transition(CheckerState.Paused, null);
                    await _wake.WaitAsync(ct).ConfigureAwait(false);
                    continue;
                }

                if (_display == CheckerState.Paused) Transition(CheckerState.Checking, null);

                CheckResult result;
                var checkTask = RunOneAsync(cfg, ct);
                // Solo mostramos COMPROBANDO si la comprobación tarda; así no parpadea cada 3 s.
                if (await Task.WhenAny(checkTask, Task.Delay(CheckingDisplayDelayMs, ct)).ConfigureAwait(false) != checkTask)
                    Transition(CheckerState.Checking, null);
                try { result = await checkTask.ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }

                // Si mientras tanto se pausó/desactivó, descartamos el resultado.
                if (!_config.Enabled || _engine.IsGloballyPaused) continue;

                Apply(cfg, result);

                // El intervalo corre desde que TERMINA la comprobación. Poke() lo interrumpe (cambios/reanudar).
                await _wake.WaitAsync(TimeSpan.FromSeconds(Math.Max(1, _config.IntervalSeconds)), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Debug.WriteLine("Runner crashed: " + ex); }
    }

    private async Task<CheckResult> RunOneAsync(CheckerConfig cfg, CancellationToken ct)
    {
        var gate = _engine.Gate; // se libera el mismo semáforo que se adquirió
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try { return await _engine.CheckFor(cfg.Type).RunAsync(cfg, ct).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private void Apply(CheckerConfig cfg, CheckResult result)
    {
        StateChangedEventArgs? changed = null;
        CheckCompletedEventArgs completed;
        lock (_lock)
        {
            if (cfg.Type == CheckType.Icmp)
            {
                _window.Enqueue(result.Success);
                while (_window.Count > RollingWindow) _window.Dequeue();
                result.PacketLossPercent = LossLocked();
            }

            var prevDisplay = _display; var prevStable = _stable;
            CheckerState newStable;
            if (result.Success) { _failures = 0; newStable = CheckerState.Active; }
            else
            {
                _failures++;
                newStable = (_stable == null || _stable == CheckerState.Inactive || _failures >= Math.Max(1, cfg.FailuresToInactive))
                    ? CheckerState.Inactive : CheckerState.Active;
            }
            _last = result; _stable = newStable;
            if (_display != newStable) { _display = newStable; _lastChange = DateTime.UtcNow; }
            var snap = MakeSnapshot();
            completed = new CheckCompletedEventArgs { Config = cfg, Result = result, Snapshot = snap };
            if (prevDisplay != newStable)
            {
                bool initial = prevStable == null;
                bool stableTransition = !initial && prevStable != newStable;
                changed = new StateChangedEventArgs { Config = cfg, OldState = prevDisplay, NewState = newStable, IsInitial = initial, IsStableTransition = stableTransition, Result = result, Snapshot = snap };
            }
        }
        if (changed != null) _engine.RaiseStateChanged(changed);
        _engine.RaiseCheckCompleted(completed);
    }

    private void Transition(CheckerState to, CheckResult? res)
    {
        StateChangedEventArgs? e = null;
        lock (_lock)
        {
            if (_display == to) return;
            var old = _display; _display = to; _lastChange = DateTime.UtcNow;
            e = new StateChangedEventArgs { Config = _config, OldState = old, NewState = to, IsInitial = false, IsStableTransition = false, Result = res, Snapshot = MakeSnapshot() };
        }
        _engine.RaiseStateChanged(e);
    }
}
