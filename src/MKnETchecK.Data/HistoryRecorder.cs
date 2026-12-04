using MKnETchecK.Core.Models;

namespace MKnETchecK.Data;

/// <summary>
/// Recibe los resultados del motor. Los cambios de estado se guardan al instante; las muestras se agregan por minuto
/// en memoria y se vuelcan a disco cada 15 s (así 100 chequeadores a 3 s no escriben miles de filas).
/// </summary>
public sealed class HistoryRecorder : IDisposable
{
    private sealed class Acc { public long Ok, Fail; public double Sum; public double? Min, Max; }

    private readonly DataStore _store;
    private readonly Dictionary<(string id, long minute), Acc> _acc = new();
    private readonly Dictionary<string, CheckerState?> _lastLogged = new();
    private readonly object _lock = new();
    private readonly Timer _timer;
    private int _purgeCounter;
    public int RetentionDays { get; set; } = 90;

    public HistoryRecorder(DataStore store)
    {
        _store = store;
        _timer = new Timer(_ => Flush(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
    }

    public void OnCheck(string id, CheckResult r)
    {
        long minute = DataStore.ToMs(r.TimestampUtc) / 60000;
        lock (_lock)
        {
            if (!_acc.TryGetValue((id, minute), out var a)) _acc[(id, minute)] = a = new Acc();
            if (r.Success) { a.Ok++; } else { a.Fail++; }
            if (r.ResponseMs is double ms && r.Success)
            {
                a.Sum += ms; a.Min = a.Min is null ? ms : Math.Min(a.Min.Value, ms); a.Max = a.Max is null ? ms : Math.Max(a.Max.Value, ms);
            }
        }
    }

    /// <summary>Registra el cambio si es un estado "real" (Activo/Inactivo/Pausado) distinto del último registrado.</summary>
    public void OnState(CheckerConfig cfg, CheckerState newState, CheckResult? r)
    {
        if (newState == CheckerState.Checking) return;
        lock (_lock)
        {
            if (!_lastLogged.TryGetValue(cfg.Id, out var last)) { last = _store.GetLastEvent(cfg.Id)?.state; _lastLogged[cfg.Id] = last; }
            if (last == newState) return;
            _lastLogged[cfg.Id] = newState;
            _store.AddEvent(cfg.Id, DateTime.UtcNow, newState, r?.Success == true ? r.ResponseMs : null, newState == CheckerState.Inactive ? r?.Error : (newState == CheckerState.Paused ? null : r?.Detail));
        }
    }

    public void Forget(string id)
    {
        lock (_lock)
        {
            _lastLogged.Remove(id);
            foreach (var k in _acc.Keys.Where(k => k.id == id).ToList()) _acc.Remove(k);
        }
    }

    public void Flush()
    {
        List<(string, SampleBucket)> batch;
        lock (_lock)
        {
            batch = _acc.Select(kv => (kv.Key.id, new SampleBucket(DataStore.FromMs(kv.Key.minute * 60000), kv.Value.Ok, kv.Value.Fail, kv.Value.Sum, kv.Value.Min, kv.Value.Max))).ToList();
            _acc.Clear();
        }
        try
        {
            if (batch.Count > 0) _store.AddSamples(batch);
            if (++_purgeCounter % 240 == 0) _store.Purge(RetentionDays); // cada ~1 h
        }
        catch { /* el historial nunca debe tumbar la aplicación */ }
    }

    /// <summary>Al salir: vuelca lo pendiente y cierra los intervalos abiertos para que el tiempo con la app cerrada no cuente como disponible.</summary>
    public void Shutdown(IEnumerable<string> checkerIds)
    {
        _timer.Dispose();
        Flush();
        lock (_lock)
        {
            foreach (var id in checkerIds)
            {
                var last = _lastLogged.TryGetValue(id, out var l) ? l : _store.GetLastEvent(id)?.state;
                if (last is CheckerState.Active or CheckerState.Inactive)
                { _store.AddEvent(id, DateTime.UtcNow, CheckerState.Paused, null, "Aplicación cerrada"); _lastLogged[id] = CheckerState.Paused; }
            }
        }
    }

    public void Dispose() => _timer.Dispose();
}
