namespace MKnETchecK.Core.Models;

/// <summary>Resultado de UNA comprobación.</summary>
public sealed class CheckResult
{
    public bool Success { get; init; }
    /// <summary>UDP sin respuesta: el servicio puede estar abierto o filtrado; no se puede afirmar nada.</summary>
    public bool Inconclusive { get; init; }
    public double? ResponseMs { get; init; }
    public double? PacketLossPercent { get; set; }
    public int? HttpStatus { get; init; }
    public int? CertDaysLeft { get; init; }
    public string? Error { get; init; }
    public string? Detail { get; init; }
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;

    public static CheckResult Ok(double ms, string? detail = null, int? http = null, int? certDays = null, bool inconclusive = false)
        => new() { Success = true, ResponseMs = ms, Detail = detail, HttpStatus = http, CertDaysLeft = certDays, Inconclusive = inconclusive };

    public static CheckResult Fail(string error, double? ms = null, int? http = null, int? certDays = null)
        => new() { Success = false, Error = error, ResponseMs = ms, HttpStatus = http, CertDaysLeft = certDays };
}
