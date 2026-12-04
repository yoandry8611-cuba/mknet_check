using MKnETchecK.Core.Models;
using MKnETchecK.Data;

int pass = 0, fail = 0;
void T(string n, bool ok, string? i = null) { if (ok) pass++; else fail++; Console.WriteLine($"[{(ok ? " OK " : "FAIL")}] {n}{(i != null ? "  -> " + i : "")}"); }
var dir = Path.Combine(Path.GetTempPath(), "mknc-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
var db = Path.Combine(dir, "data.db");
Console.WriteLine("=== MKnETchecK - pruebas de persistencia e historial (SQLite real) ===\n");

string id1, id2;
using (var s = new DataStore(db))
{
    var a = new CheckerConfig { Name = "ROUTER PRINCIPAL", Type = CheckType.Tcp, Host = "192.168.1.1", Port = 8291, SortOrder = 1, BackgroundColor = "#FF112233", ActiveColor = "#FF00AA00", WinX = 1200, WinY = 40, WinW = 260, WinH = 110, UpSound = "file:up.wav", OpacityPercent = 55 };
    var b = new CheckerConfig { Name = "EMBY", Type = CheckType.Http, Url = "http://emby.mk.net", SortOrder = 0, ExpectedStatus = "200-299" };
    id1 = a.Id; id2 = b.Id;
    s.SaveChecker(a); s.SaveChecker(b);
    var set = new AppSettings { StartWithWindows = true, DefaultIntervalSeconds = 10, GlobalMute = true, DefaultOpacityPercent = 80, CloseBehavior = CloseBehavior.Ask };
    s.SaveSettings(set);
    T("Se guardan chequeadores y ajustes", true);
}
using (var s = new DataStore(db)) // "reinicio de la aplicación"
{
    var list = s.LoadCheckers();
    T("Persistencia: se recuperan los 2 chequeadores en su orden", list.Count == 2 && list[0].Name == "EMBY" && list[1].Name == "ROUTER PRINCIPAL", string.Join(",", list.Select(x => x.Name)));
    var r = list[1];
    T("Persistencia: colores, posición, tamaño y sonido se conservan", r.BackgroundColor == "#FF112233" && r.ActiveColor == "#FF00AA00" && r.WinX == 1200 && r.WinY == 40 && r.WinW == 260 && r.WinH == 110 && r.UpSound == "file:up.wav" && r.Port == 8291 && r.OpacityPercent == 55);
    var st = s.LoadSettings();
    T("Persistencia: ajustes globales se conservan", st.StartWithWindows && st.DefaultIntervalSeconds == 10 && st.GlobalMute && st.DefaultOpacityPercent == 80 && st.CloseBehavior == CloseBehavior.Ask);
    r.WinX = 5; r.Name = "RENOMBRADO"; s.SaveChecker(r);
    var again = s.LoadCheckers().First(x => x.Id == id1);
    T("Actualizar chequeador (upsert) sin duplicar", s.LoadCheckers().Count == 2 && again.WinX == 5 && again.Name == "RENOMBRADO");
}

// ---- Historial
using (var s = new DataStore(db))
{
    using var rec = new HistoryRecorder(s);
    var cfg = s.LoadCheckers().First(x => x.Id == id1);
    var ok = CheckResult.Ok(10); var bad = CheckResult.Fail("Puerto cerrado");
    rec.OnState(cfg, CheckerState.Checking, null);
    rec.OnState(cfg, CheckerState.Active, ok);
    rec.OnState(cfg, CheckerState.Checking, null);
    rec.OnState(cfg, CheckerState.Active, ok);       // repetido: no debe duplicar
    rec.OnState(cfg, CheckerState.Inactive, bad);
    rec.OnState(cfg, CheckerState.Active, CheckResult.Ok(12));
    var ev = s.GetEvents(id1);
    T("Historial: solo cambios reales (Activo, Inactivo, Activo), sin duplicar ni 'Comprobando'", ev.Count == 3 && ev[0].State == CheckerState.Active && ev[1].State == CheckerState.Inactive && ev[1].Error == "Puerto cerrado" && ev[2].State == CheckerState.Active, string.Join(">", ev.AsEnumerable().Reverse().Select(e => e.State)));
    for (int i = 0; i < 8; i++) rec.OnCheck(id1, CheckResult.Ok(10 + i));
    for (int i = 0; i < 2; i++) rec.OnCheck(id1, CheckResult.Fail("x"));
    rec.Flush(); rec.Flush();
    var av = s.GetAvailability(id1);
    T("Estadísticas: 8 correctas, 2 fallidas => 80 %", av.Ok == 8 && av.Fail == 2 && av.AvailabilityPercent == 80, $"{av.AvailabilityPercent}%");
    T("Estadísticas: media/mín/máx de respuesta", av.AvgMs is > 13.4 and < 13.6 && av.MinMs == 10 && av.MaxMs == 17, $"{av.AvgMs:F2} / {av.MinMs} / {av.MaxMs}");
    for (int i = 0; i < 3; i++) rec.OnCheck(id1, CheckResult.Ok(100)); rec.Flush();   // mismo minuto: debe SUMAR (upsert), no pisar
    var av2 = s.GetAvailability(id1);
    T("Muestras del mismo minuto se acumulan (upsert)", av2.Ok == 11 && av2.Fail == 2 && av2.MaxMs == 100 && av2.MinMs == 10, $"{av2.Ok}/{av2.Fail}");
    var csvE = Path.Combine(dir, "e.csv"); var csvS = Path.Combine(dir, "s.csv");
    CsvExporter.ExportEvents(s, cfg, csvE); CsvExporter.ExportSamples(s, cfg, csvS);
    var lines = File.ReadAllLines(csvE);
    T("Exportación CSV de eventos (cabecera + 3 filas)", lines.Length == 4 && lines[0].StartsWith("chequeador") && lines.Any(l => l.Contains("INACTIVO") && l.Contains("Puerto cerrado")));
    T("Exportación CSV de muestras", File.ReadAllLines(csvS).Length >= 2);
    rec.Shutdown(new[] { id1 });
    var last = s.GetLastEvent(id1);
    T("Cierre de la app registra PAUSADO (el tiempo cerrado no cuenta como disponible)", last?.state == CheckerState.Paused);
}

// ---- Disponibilidad por intervalos (lógica pura)
{
    long t0 = 1_000_000_000_000; long S = 1000;
    var ev = new List<(long, CheckerState)> { (t0, CheckerState.Active), (t0 + 100 * S, CheckerState.Inactive), (t0 + 130 * S, CheckerState.Active), (t0 + 200 * S, CheckerState.Paused), (t0 + 500 * S, CheckerState.Active) };
    var u = DataStore.ComputeUptime(ev, t0 + 600 * S);
    T("Uptime: 100+70+100=270 s activo, 30 s inactivo, 1 caída, pausado no cuenta", Math.Abs(u.ActiveSeconds - 270) < 0.01 && Math.Abs(u.InactiveSeconds - 30) < 0.01 && u.Outages == 1 && u.AvailabilityPercent == 90, $"{u.ActiveSeconds}/{u.InactiveSeconds}/{u.Outages}/{u.AvailabilityPercent}%");
}
using (var s = new DataStore(db))
{
    var u = s.GetUptime(id1, null, DateTime.UtcNow);
    T("Uptime desde BD ejecutable sin errores", u.ActiveSeconds >= 0 && u.Outages == 1, $"{u.ActiveSeconds:F2}s activo, {u.InactiveSeconds:F2}s inactivo, {u.Outages} caída(s)");
    // cierre inesperado: evento Active sin Paused
    s.AddEvent(id2, DateTime.UtcNow.AddMinutes(-5), CheckerState.Active, 5, null);
    s.RecoverOpenIntervals();
    T("Recuperación tras cierre inesperado cierra el intervalo abierto", s.GetLastEvent(id2)?.state == CheckerState.Paused);
    s.Purge(1); // no debe borrar lo reciente
    T("Purga conserva datos recientes", s.GetEvents(id1).Count > 0 && s.GetAvailability(id1).Total > 0);
    s.ClearHistory(id1);
    T("Borrar historial de un chequeador", s.GetEvents(id1).Count == 0 && s.GetAvailability(id1).Total == 0);
    s.DeleteChecker(id2);
    T("Eliminar chequeador elimina también su historial", s.LoadCheckers().Count == 1 && s.GetEvents(id2).Count == 0);
}
var wal = File.Exists(db + "-wal");
Console.WriteLine($"\nResultado: {pass} correctas, {fail} fallidas");
try { Directory.Delete(dir, true); } catch { }
return fail == 0 ? 0 : 1;
static class X { }
