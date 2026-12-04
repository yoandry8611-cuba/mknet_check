using System.Diagnostics;
using System.Net.Sockets;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

public sealed class TcpCheck : CheckBase
{
    protected override async Task<CheckResult> ExecuteAsync(CheckerConfig cfg, Stopwatch sw, CancellationToken token, CancellationToken external)
    {
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(cfg.Host.Trim(), cfg.Port, token).ConfigureAwait(false);
            return CheckResult.Ok(sw.Elapsed.TotalMilliseconds, "Puerto abierto");
        }
        catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionRefused)
        {
            return CheckResult.Fail("Puerto cerrado (conexión rechazada)", sw.Elapsed.TotalMilliseconds);
        }
        catch (SocketException se) when (se.SocketErrorCode is SocketError.NetworkUnreachable or SocketError.HostUnreachable)
        {
            return CheckResult.Fail("Host o red inalcanzable");
        }
    }
}
