using System.Diagnostics;
using System.Net.NetworkInformation;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

public sealed class IcmpCheck : CheckBase
{
    protected override int GraceMs => 1500;
    private static readonly byte[] Payload = System.Text.Encoding.ASCII.GetBytes("MKnETchecK-ping-0123456789abcdef");

    protected override async Task<CheckResult> ExecuteAsync(CheckerConfig cfg, Stopwatch sw, CancellationToken token, CancellationToken external)
    {
        using var ping = new Ping();
        PingReply reply;
        try
        {
            reply = await ping.SendPingAsync(cfg.Host.Trim(), cfg.TimeoutMs, Payload, new PingOptions(128, true))
                .WaitAsync(token).ConfigureAwait(false);
        }
        catch (PingException pe)
        {
            var inner = pe.InnerException?.Message ?? pe.Message;
            return CheckResult.Fail(inner.Contains("No such host", StringComparison.OrdinalIgnoreCase) || inner.Contains("host", StringComparison.OrdinalIgnoreCase) && inner.Contains("known", StringComparison.OrdinalIgnoreCase)
                ? "No se pudo resolver el nombre (DNS)" : inner);
        }

        if (reply.Status == IPStatus.Success)
        {
            double ms = reply.RoundtripTime > 0 ? reply.RoundtripTime : Math.Min(sw.Elapsed.TotalMilliseconds, 1.0);
            return CheckResult.Ok(ms, reply.Address?.ToString());
        }
        return CheckResult.Fail(reply.Status switch
        {
            IPStatus.TimedOut => "Sin respuesta (timeout)",
            IPStatus.DestinationHostUnreachable => "Host de destino inalcanzable",
            IPStatus.DestinationNetworkUnreachable => "Red de destino inalcanzable",
            IPStatus.TtlExpired => "TTL expirado",
            _ => reply.Status.ToString(),
        });
    }
}
