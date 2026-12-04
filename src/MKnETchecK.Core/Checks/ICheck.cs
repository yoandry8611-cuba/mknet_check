using System.Diagnostics;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

public interface ICheck
{
    Task<CheckResult> RunAsync(CheckerConfig config, CancellationToken cancellation);
}

/// <summary>Base común: tiempo máximo, cronómetro y traducción de excepciones a resultados.</summary>
public abstract class CheckBase : ICheck
{
    /// <summary>Margen extra sobre el timeout configurado (ICMP lo necesita para recibir su propio TimedOut).</summary>
    protected virtual int GraceMs => 0;

    public async Task<CheckResult> RunAsync(CheckerConfig config, CancellationToken cancellation)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        cts.CancelAfter(config.TimeoutMs + GraceMs);
        var sw = Stopwatch.StartNew();
        try
        {
            return await ExecuteAsync(config, sw, cts.Token, cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return CheckResult.Fail($"Tiempo de espera agotado ({config.TimeoutMs} ms)");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return CheckResult.Fail(Describe(ex));
        }
    }

    protected abstract Task<CheckResult> ExecuteAsync(CheckerConfig cfg, Stopwatch sw, CancellationToken token, CancellationToken external);

    protected static string Describe(Exception ex)
    {
        var e = ex;
        while (e.InnerException != null && (e is AggregateException || e is System.Net.Http.HttpRequestException)) e = e.InnerException;
        return e switch
        {
            System.Net.Sockets.SocketException se when se.SocketErrorCode == System.Net.Sockets.SocketError.HostNotFound => "No se pudo resolver el nombre (DNS)",
            System.Net.Sockets.SocketException se when se.SocketErrorCode == System.Net.Sockets.SocketError.TryAgain => "No se pudo resolver el nombre (DNS)",
            System.Net.Sockets.SocketException se when se.SocketErrorCode == System.Net.Sockets.SocketError.NoData => "No se pudo resolver el nombre (DNS)",
            _ => e.Message,
        };
    }
}
