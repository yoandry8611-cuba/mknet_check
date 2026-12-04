using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Security;
using System.Security.Authentication;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

/// <summary>HTTP y HTTPS. Cada comprobación abre una conexión nueva (Connection: close) para medir de verdad DNS+TCP+TLS+respuesta.</summary>
public sealed class HttpCheck : CheckBase
{
    private sealed class CertInfo { public DateTime? NotAfter; public SslPolicyErrors Errors; }
    private static readonly HttpRequestOptionsKey<CertInfo> CertKey = new("mknetcheck.cert");
    private static readonly ConcurrentDictionary<(bool strict, bool follow), HttpMessageInvoker> Invokers = new();

    private static HttpMessageInvoker GetInvoker(bool strict, bool follow) => Invokers.GetOrAdd((strict, follow), k =>
    {
        var h = new HttpClientHandler
        {
            AllowAutoRedirect = k.follow,
            MaxAutomaticRedirections = 5,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            ServerCertificateCustomValidationCallback = (req, cert, chain, errors) =>
            {
                if (req != null && req.Options.TryGetValue(CertKey, out var info))
                {
                    info.NotAfter = cert?.NotAfter;
                    info.Errors = errors;
                }
                return !k.strict || errors == SslPolicyErrors.None;
            },
        };
        return new HttpMessageInvoker(h, disposeHandler: false);
    });

    protected override async Task<CheckResult> ExecuteAsync(CheckerConfig cfg, Stopwatch sw, CancellationToken token, CancellationToken external)
    {
        bool https = cfg.Type == CheckType.Https;
        if (!UrlUtil.TryNormalize(cfg.Url, https, out var uri, out var err)) return CheckResult.Fail(err);

        var info = new CertInfo();
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.ConnectionClose = true;
        req.Headers.UserAgent.ParseAdd("MKnETchecK/1.0");
        req.Options.Set(CertKey, info);

        int? days() => info.NotAfter.HasValue ? (int)Math.Floor((info.NotAfter.Value.ToUniversalTime() - DateTime.UtcNow).TotalDays) : null;

        try
        {
            using var resp = await GetInvoker(cfg.StrictCertificate, cfg.FollowRedirects).SendAsync(req, token).ConfigureAwait(false);
            double ms = sw.Elapsed.TotalMilliseconds;
            int code = (int)resp.StatusCode;
            bool ok = StatusMatcher.Matches(cfg.ExpectedStatus, code);
            string detail = $"HTTP {code} {resp.ReasonPhrase}".Trim();
            if (https && !cfg.StrictCertificate && info.Errors != SslPolicyErrors.None) detail += " (certificado no confiable aceptado)";
            return ok
                ? CheckResult.Ok(ms, detail, code, days())
                : CheckResult.Fail($"Código HTTP {code} (esperado: {cfg.ExpectedStatus})", ms, code, days());
        }
        catch (HttpRequestException hre) when (hre.InnerException is AuthenticationException || info.Errors != SslPolicyErrors.None)
        {
            return CheckResult.Fail((info.Errors == SslPolicyErrors.None ? "Error SSL/TLS: " : "Error de certificado SSL/TLS: ") + DescribeSsl(info.Errors, hre), sw.Elapsed.TotalMilliseconds, null, days());
        }
    }

    private static string DescribeSsl(SslPolicyErrors e, Exception ex)
    {
        if (e == SslPolicyErrors.None) return ex.InnerException?.Message ?? ex.Message;
        var parts = new List<string>();
        if (e.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch)) parts.Add("el nombre no coincide con el certificado");
        if (e.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors)) parts.Add("cadena no confiable, caducada o autofirmada");
        if (e.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable)) parts.Add("el servidor no presentó certificado");
        return string.Join("; ", parts);
    }
}
