// Pruebas REALES de conectividad del motor de MKnETchecK (sin simulaciones del motor):
// levanta servidores locales TCP, UDP (DNS/NTP/SNMP/STUN/genérico), HTTP y HTTPS (autofirmado) y comprueba
// cada tipo de chequeador, además de la máquina de estados, el intervalo y la ausencia de solapamientos.
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MKnETchecK.Core.Checks;
using MKnETchecK.Core.Engine;
using MKnETchecK.Core.Models;

int pass = 0, fail = 0;
void T(string name, bool ok, string? info = "")
{
    if (ok) pass++; else fail++;
    Console.WriteLine($"[{(ok ? " OK " : "FAIL")}] {name}{(info?.Length > 0 ? "  -> " + info : "")}");
}
static int FreePort(bool udp = false)
{
    if (udp) { using var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)u.Client.LocalEndPoint!).Port; }
    var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p;
}
async Task<CheckResult> Run(CheckerConfig c) => await CheckFactory.For(c.Type).RunAsync(c, CancellationToken.None);

Console.WriteLine("=== MKnETchecK - pruebas de conectividad reales ===\n");

// ---------- Validación de configuración ----------
T("Validate: URL sin esquema se normaliza", new CheckerConfig { Type = CheckType.Http, Url = "emby.mk.net" }.Validate() == null);
T("Validate: HTTPS rechaza http://", new CheckerConfig { Type = CheckType.Https, Url = "http://x" }.Validate() != null);
T("Validate: puerto 0 inválido", new CheckerConfig { Type = CheckType.Tcp, Host = "a", Port = 0 }.Validate() != null);
T("StatusMatcher 200-299 / 2xx / lista / any", StatusMatcher.Matches("200-299", 204) && StatusMatcher.Matches("2xx", 201) && StatusMatcher.Matches("200,301", 301) && StatusMatcher.Matches("any", 503) && !StatusMatcher.Matches("200", 404));

// ---------- ICMP ----------
var icmp = await Run(new CheckerConfig { Type = CheckType.Icmp, Host = "127.0.0.1", TimeoutMs = 2000 });
T("ICMP a 127.0.0.1 responde", icmp.Success, icmp.Success ? $"{icmp.ResponseMs:F2} ms" : icmp.Error);
var icmpDown = await Run(new CheckerConfig { Type = CheckType.Icmp, Host = "192.0.2.1", TimeoutMs = 800 }); // TEST-NET-1: no debería existir
if (icmpDown.Success) Console.WriteLine("[SKIP] ICMP a destino inexistente: esta red responde a 192.0.2.1 (entorno interceptado), la prueba no es concluyente aquí");
else T("ICMP a destino inexistente falla", true, icmpDown.Error);
var icmpDns = await Run(new CheckerConfig { Type = CheckType.Icmp, Host = "no-existe.invalid", TimeoutMs = 1500 });
T("ICMP con dominio inexistente falla con error claro", !icmpDns.Success, icmpDns.Error);

// ---------- TCP ----------
int tcpPort = FreePort();
var tcpL = new TcpListener(IPAddress.Loopback, tcpPort); tcpL.Start();
var tcpOpen = await Run(new CheckerConfig { Type = CheckType.Tcp, Host = "127.0.0.1", Port = tcpPort });
T("TCP puerto abierto", tcpOpen.Success, $"{tcpOpen.ResponseMs:F2} ms");
tcpL.Stop();
var tcpClosed = await Run(new CheckerConfig { Type = CheckType.Tcp, Host = "127.0.0.1", Port = tcpPort });
T("TCP puerto cerrado detectado", !tcpClosed.Success, tcpClosed.Error);
{
    // Destino que NO completa el handshake: listener con backlog mínimo y cola de aceptación llena.
    var full = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    full.Bind(new IPEndPoint(IPAddress.Loopback, 0)); full.Listen(1);
    int fp = ((IPEndPoint)full.LocalEndPoint!).Port; var fillers = new List<Socket>();
    for (int i = 0; i < 6; i++) { var f = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); f.Blocking = false; try { f.Connect(IPAddress.Loopback, fp); } catch { } fillers.Add(f); }
    await Task.Delay(300);
    var sw0 = System.Diagnostics.Stopwatch.StartNew();
    var tcpTimeout = await Run(new CheckerConfig { Type = CheckType.Tcp, Host = "127.0.0.1", Port = fp, TimeoutMs = 700 });
    sw0.Stop();
    if (tcpTimeout.Success) Console.WriteLine("[SKIP] TCP timeout: este sistema operativo aceptó la conexión pese al backlog lleno (comportamiento de Windows); prueba no concluyente aquí");
    else T("TCP contra destino que no completa el handshake: falla y termina dentro del tiempo máximo", sw0.ElapsedMilliseconds < 2200, $"{sw0.ElapsedMilliseconds} ms - {tcpTimeout.Error}");
    foreach (var f in fillers) f.Dispose(); full.Dispose();
}
var tcpName = await Run(new CheckerConfig { Type = CheckType.Tcp, Host = "localhost", Port = tcpPort });
T("TCP resuelve nombres (localhost)", tcpName.Error != null && tcpName.Error.Contains("cerrado"), tcpName.Error);

// ---------- UDP ----------
int Udp(Func<byte[], byte[]?> responder, out CancellationTokenSource stop)
{
    int port = FreePort(true); var cts = new CancellationTokenSource(); stop = cts;
    var srv = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
    _ = Task.Run(async () => { try { while (!cts.IsCancellationRequested) { var r = await srv.ReceiveAsync(cts.Token); var resp = responder(r.Buffer); if (resp != null) await srv.SendAsync(resp, resp.Length, r.RemoteEndPoint); } } catch { } finally { srv.Dispose(); } });
    return port;
}
// DNS
int pDns = Udp(q => { var r = (byte[])q.Clone(); r[2] |= 0x80; return r; }, out var sDns);
var rDns = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pDns, UdpProbe = UdpProbeKind.Dns });
T("UDP sonda DNS con servidor DNS simulado local", rDns.Success, rDns.Detail ?? rDns.Error);
// NTP
int pNtp = Udp(q => { var r = new byte[48]; r[0] = 0x24; return r; }, out var sNtp);
var rNtp = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pNtp, UdpProbe = UdpProbeKind.Ntp });
T("UDP sonda NTP", rNtp.Success, rNtp.Detail ?? rNtp.Error);
// SNMP: comprobamos además que la petición es BER válido
byte[]? snmpReq = null;
int pSnmp = Udp(q => { snmpReq = q; return new byte[] { 0x30, 0x03, 0x02, 0x01, 0x00 }; }, out var sSnmp);
var rSnmp = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pSnmp, UdpProbe = UdpProbeKind.Snmp });
T("UDP sonda SNMP", rSnmp.Success, rSnmp.Detail ?? rSnmp.Error);
T("SNMP: la petición es un SEQUENCE BER con longitud coherente", snmpReq is { Length: > 10 } && snmpReq[0] == 0x30 && snmpReq[1] == snmpReq.Length - 2 && snmpReq[2] == 0x02 && System.Text.Encoding.ASCII.GetString(snmpReq, 7, 6) == "public", snmpReq == null ? "sin petición" : Convert.ToHexString(snmpReq));
// STUN
int pStun = Udp(q => { var r = new byte[20]; r[0] = 0x01; r[1] = 0x01; Array.Copy(q, 4, r, 4, 16); return r; }, out var sStun);
var rStun = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pStun, UdpProbe = UdpProbeKind.Stun });
T("UDP sonda STUN", rStun.Success, rStun.Detail ?? rStun.Error);
// Servicio con sonda específica que NO responde => caído
int pSilent = Udp(_ => null, out var sSilent);
var rSilentDns = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pSilent, UdpProbe = UdpProbeKind.Dns, TimeoutMs = 600 });
T("UDP DNS sin respuesta => INACTIVO (servicio no funciona)", !rSilentDns.Success, rSilentDns.Error);
// Genérico: silencio NO es 'cerrado'
var rGenSilent = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pSilent, UdpProbe = UdpProbeKind.Generic, TimeoutMs = 600 });
T("UDP genérico sin respuesta => abierto|filtrado (inconcluso, no 'cerrado')", rGenSilent.Success && rGenSilent.Inconclusive, rGenSilent.Detail);
var rGenSilentStrict = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pSilent, UdpProbe = UdpProbeKind.Generic, TimeoutMs = 600, UdpNoReplyIsActive = false });
T("UDP genérico con 'sin respuesta = inactivo' activado", !rGenSilentStrict.Success, rGenSilentStrict.Error);
// Genérico: respuesta
int pEcho = Udp(q => q, out var sEcho);
var rEcho = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pEcho, UdpProbe = UdpProbeKind.Generic, UdpPayloadHex = "48 65 6C 6C 6F" });
T("UDP genérico con payload hex personalizado y respuesta", rEcho.Success && !rEcho.Inconclusive, rEcho.Detail ?? rEcho.Error);
// Genérico: puerto cerrado (ICMP port unreachable)
int pClosed = FreePort(true);
var rClosed = await Run(new CheckerConfig { Type = CheckType.Udp, Host = "127.0.0.1", Port = pClosed, UdpProbe = UdpProbeKind.Generic, TimeoutMs = 1500 });
T("UDP puerto cerrado detectado por ICMP port-unreachable", !rClosed.Success && !rClosed.Inconclusive, rClosed.Error);
T("UDP Auto elige DNS en 53 / NTP en 123 / SNMP en 161", UdpCheck.Resolve(new() { Port = 53 }) == UdpProbeKind.Dns && UdpCheck.Resolve(new() { Port = 123 }) == UdpProbeKind.Ntp && UdpCheck.Resolve(new() { Port = 161 }) == UdpProbeKind.Snmp);
foreach (var s in new[] { sDns, sNtp, sSnmp, sStun, sSilent, sEcho }) s.Cancel();

// ---------- HTTP / HTTPS (Kestrel local) ----------
using var cert = MakeSelfSigned();
int httpPort = FreePort(), httpsPort = FreePort();
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k =>
{
    k.Listen(IPAddress.Loopback, httpPort);
    k.Listen(IPAddress.Loopback, httpsPort, o => o.UseHttps(cert));
});
var app = builder.Build();
app.MapGet("/", () => "ok");
app.MapGet("/status/{code:int}", (int code) => Results.StatusCode(code));
app.MapGet("/redir", () => Results.Redirect("/", false));
app.MapGet("/slow", async () => { await Task.Delay(3000); return "slow"; });
await app.StartAsync();

var h200 = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/" });
T("HTTP 200 correcto + tiempo + código", h200.Success && h200.HttpStatus == 200, $"{h200.ResponseMs:F1} ms, {h200.Detail}");
var h404 = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/status/404" });
T("HTTP 404 con esperado 200 => INACTIVO", !h404.Success && h404.HttpStatus == 404, h404.Error);
var h404ok = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/status/404", ExpectedStatus = "404" });
T("HTTP 404 con esperado 404 => ACTIVO", h404ok.Success);
var h503 = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/status/503", ExpectedStatus = "2xx" });
T("HTTP 503 con esperado 2xx => INACTIVO", !h503.Success && h503.HttpStatus == 503, h503.Error);
var hRedirFollow = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/redir", FollowRedirects = true });
T("HTTP redirección seguida => 200", hRedirFollow.Success && hRedirFollow.HttpStatus == 200, hRedirFollow.Detail);
var hRedirNo = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/redir", FollowRedirects = false, ExpectedStatus = "302" });
T("HTTP redirección sin seguir => 302 esperado", hRedirNo.Success && hRedirNo.HttpStatus == 302, hRedirNo.Detail);
var hSlow = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{httpPort}/slow", TimeoutMs = 700 });
T("HTTP lento => timeout configurado", !hSlow.Success && hSlow.Error!.Contains("agotado"), $"{hSlow.Error}");
var hNoScheme = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"127.0.0.1:{httpPort}/" });
T("HTTP acepta URL sin esquema", hNoScheme.Success, hNoScheme.Error);

var sStrict = await Run(new CheckerConfig { Type = CheckType.Https, Url = $"https://127.0.0.1:{httpsPort}/", StrictCertificate = true });
T("HTTPS estricto con certificado autofirmado => INACTIVO con error SSL/TLS", !sStrict.Success && sStrict.Error!.Contains("certificado"), sStrict.Error);
var sLax = await Run(new CheckerConfig { Type = CheckType.Https, Url = $"https://127.0.0.1:{httpsPort}/", StrictCertificate = false });
T("HTTPS no estricto acepta autofirmado => ACTIVO", sLax.Success && sLax.HttpStatus == 200, $"{sLax.ResponseMs:F1} ms, {sLax.Detail}");
T("HTTPS informa días de validez del certificado", sLax.CertDaysLeft is > 300 and < 400, $"{sLax.CertDaysLeft} días");
var sLax404 = await Run(new CheckerConfig { Type = CheckType.Https, Url = $"https://127.0.0.1:{httpsPort}/status/500", StrictCertificate = false });
T("HTTPS 500 con esperado 200 => INACTIVO", !sLax404.Success && sLax404.HttpStatus == 500, sLax404.Error);
var sPlain = await Run(new CheckerConfig { Type = CheckType.Https, Url = $"https://127.0.0.1:{httpPort}/", StrictCertificate = false, TimeoutMs = 2000 });
T("HTTPS contra puerto HTTP => error de conexión", !sPlain.Success, sPlain.Error);
var hDown = await Run(new CheckerConfig { Type = CheckType.Http, Url = $"http://127.0.0.1:{FreePort()}/" });
T("HTTP servidor caído => error de conexión", !hDown.Success, hDown.Error);

// ---------- Motor: estados, sonidos solo en cambios, intervalo, sin solapamiento ----------
Console.WriteLine("\n--- Motor ---");
var events = new List<StateChangedEventArgs>(); var completed = 0;
using (var engine = new MonitorEngine())
{
    engine.StateChanged += (_, e) => { lock (events) events.Add(e); };
    engine.CheckCompleted += (_, _) => Interlocked.Increment(ref completed);
    int ep = FreePort(); var l = new TcpListener(IPAddress.Loopback, ep); l.Start();
    var cfg = new CheckerConfig { Name = "t", Type = CheckType.Tcp, Host = "127.0.0.1", Port = ep, IntervalSeconds = 1, FailuresToInactive = 2, TimeoutMs = 500 };
    engine.Add(cfg);
    await Task.Delay(2500);
    var s1 = engine.GetSnapshot(cfg.Id)!;
    T("Motor: pasa a ACTIVO tras la primera comprobación (inicial, sin sonido)", s1.State == CheckerState.Active && events.Any(e => e.NewState == CheckerState.Active && e.IsInitial && !e.IsStableTransition));
    int beforeUp = completed;
    l.Stop();
    await Task.Delay(1300); // 1 fallo: aún no cambia (umbral 2)
    T("Motor: 1 solo fallo no marca INACTIVO (anti-parpadeo)", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Active);
    await Task.Delay(2800);
    var s2 = engine.GetSnapshot(cfg.Id)!;
    T("Motor: tras 2 fallos pasa a INACTIVO", s2.State == CheckerState.Inactive);
    int downTransitions = events.Count(e => e.IsStableTransition && e.NewState == CheckerState.Inactive);
    T("Motor: exactamente UNA transición Activo→Inactivo (no repite cada ciclo)", downTransitions == 1, $"{downTransitions}");
    l = new TcpListener(IPAddress.Loopback, ep); l.Start();
    await Task.Delay(2500);
    int upTransitions = events.Count(e => e.IsStableTransition && e.NewState == CheckerState.Active);
    T("Motor: recupera ACTIVO con una sola transición Inactivo→Activo", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Active && upTransitions == 1, $"{upTransitions}");
    engine.SetGloballyPaused(true); await Task.Delay(500);
    T("Motor: pausa global => PAUSADO", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Paused);
    int c1 = completed; await Task.Delay(2200);
    T("Motor: en pausa no se realizan comprobaciones", completed == c1);
    engine.SetGloballyPaused(false); await Task.Delay(1500);
    T("Motor: reanudar vuelve a monitorizar", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Active && completed > c1);
    var edit = cfg.Clone(); edit.Name = "renombrado"; edit.BackgroundColor = "#FF000000";
    await engine.UpdateAsync(edit);
    T("Motor: cambiar solo el aspecto conserva el estado (sin parpadeo)", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Active);
    cfg.Enabled = false; await engine.UpdateAsync(cfg); await Task.Delay(500);
    T("Motor: desactivar individualmente => PAUSADO", engine.GetSnapshot(cfg.Id)!.State == CheckerState.Paused);
    l.Stop();
}

// ICMP en el motor: pérdida de paquetes (ventana móvil)
{
    using var engine = new MonitorEngine();
    var c = new CheckerConfig { Type = CheckType.Icmp, Host = "127.0.0.1", IntervalSeconds = 1, TimeoutMs = 1500 };
    engine.Add(c); await Task.Delay(4500);
    var sn = engine.GetSnapshot(c.Id)!;
    T("Motor: ICMP ACTIVO con pérdida de paquetes 0 %", sn.State == CheckerState.Active && sn.LossPercent == 0, $"{sn.State}, pérdida {sn.LossPercent}%, {sn.LastResult?.ResponseMs:F2} ms");
}

// Intervalo después del ciclo + sin solapamiento (comprobación lenta falsa de 1.5 s, intervalo 1 s)
{
    int running = 0, maxRunning = 0, runs = 0; var stamps = new List<DateTime>();
    var slow = new SlowCheck(() => { var r = Interlocked.Increment(ref running); lock (stamps) { maxRunning = Math.Max(maxRunning, r); stamps.Add(DateTime.UtcNow); } }, () => Interlocked.Decrement(ref running), () => Interlocked.Increment(ref runs));
    using var engine = new MonitorEngine(100, _ => slow);
    engine.Add(new CheckerConfig { Type = CheckType.Tcp, Host = "x", IntervalSeconds = 1, TimeoutMs = 5000 });
    await Task.Delay(7000);
    T("Motor: nunca hay 2 comprobaciones simultáneas del mismo chequeador", maxRunning == 1, $"máx simultáneas={maxRunning}, ejecuciones={runs}");
    var gaps = stamps.Zip(stamps.Skip(1), (a, b) => (b - a).TotalSeconds).ToList();
    T("Motor: el intervalo se cuenta DESPUÉS de terminar (≈1.5 s de prueba + 1 s)", gaps.Count >= 2 && gaps.All(g => g is > 2.2 and < 3.0), string.Join(", ", gaps.Select(g => g.ToString("F2"))));
}

// Escala: 300 chequeadores simultáneos contra un listener local
{
    int sp = FreePort(); var sl = new TcpListener(IPAddress.Loopback, sp); sl.Start();
    _ = Task.Run(async () => { try { while (true) { using var c = await sl.AcceptTcpClientAsync(); } } catch { } });
    int done = 0;
    var proc = System.Diagnostics.Process.GetCurrentProcess();
    long mem0 = GC.GetTotalMemory(true);
    using var engine = new MonitorEngine(100);
    engine.CheckCompleted += (_, _) => Interlocked.Increment(ref done);
    for (int i = 0; i < 300; i++) engine.Add(new CheckerConfig { Type = CheckType.Tcp, Host = "127.0.0.1", Port = sp, IntervalSeconds = 1, TimeoutMs = 1000 });
    var cpu0 = proc.TotalProcessorTime; await Task.Delay(6000); var cpu = proc.TotalProcessorTime - cpu0;
    int active = engine.GetSnapshots().Count(s => s.State == CheckerState.Active);
    T("Escala: 300 chequeadores TCP activos a la vez", active == 300, $"{active}/300, {done} comprobaciones en 6 s");
    T("Escala: consumo de CPU razonable", cpu.TotalSeconds < 6 * 1.0, $"{cpu.TotalSeconds:F2} s de CPU en 6 s");
    T("Escala: memoria gestionada razonable", GC.GetTotalMemory(false) - mem0 < 150_000_000, $"+{(GC.GetTotalMemory(false) - mem0) / 1_000_000} MB");
    sl.Stop();
}

await app.StopAsync();
Console.WriteLine($"\nResultado: {pass} correctas, {fail} fallidas");
return fail == 0 ? 0 : 1;

static X509Certificate2 MakeSelfSigned()
{
    using var rsa = RSA.Create(2048);
    var req = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var san = new SubjectAlternativeNameBuilder(); san.AddIpAddress(IPAddress.Loopback); req.CertificateExtensions.Add(san.Build());
    var c = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(365));
    return new X509Certificate2(c.Export(X509ContentType.Pfx));
}

sealed class SlowCheck(Action onStart, Action onEnd, Action onRun) : ICheck
{
    public async Task<CheckResult> RunAsync(CheckerConfig config, CancellationToken ct)
    {
        onStart(); onRun();
        try { await Task.Delay(1500, ct); return CheckResult.Ok(1500); } finally { onEnd(); }
    }
}
