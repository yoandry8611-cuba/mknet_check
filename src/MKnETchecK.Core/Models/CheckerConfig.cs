using System.Text.Json.Serialization;

namespace MKnETchecK.Core.Models;

/// <summary>Configuración completa y serializable de un chequeador (monitorización + aspecto + sonido + ventana).</summary>
public sealed class CheckerConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Nuevo chequeador";
    public int SortOrder { get; set; }
    public bool Enabled { get; set; } = true;

    // ---- Monitorización
    public CheckType Type { get; set; } = CheckType.Tcp;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 80;
    public string Url { get; set; } = "";
    /// <summary>"200", "200-299", "2xx", "200,301,302" o "any".</summary>
    public string ExpectedStatus { get; set; } = "200";
    public bool FollowRedirects { get; set; } = true;
    /// <summary>true = validación estricta; false = acepta autofirmados/internos.</summary>
    public bool StrictCertificate { get; set; } = true;
    public int TimeoutMs { get; set; } = 3000;
    public int IntervalSeconds { get; set; } = 3;
    /// <summary>Fallos consecutivos necesarios para pasar de ACTIVO a INACTIVO (evita parpadeos por 1 paquete perdido).</summary>
    public int FailuresToInactive { get; set; } = 2;
    public UdpProbeKind UdpProbe { get; set; } = UdpProbeKind.Auto;
    public string UdpPayloadHex { get; set; } = "";
    /// <summary>Solo sonda genérica: si no hay respuesta ni ICMP "port unreachable" se considera abierto|filtrado (ACTIVO).</summary>
    public bool UdpNoReplyIsActive { get; set; } = true;

    // ---- Aspecto
    public string IconKey { get; set; } = "server";
    public bool TintIcon { get; set; } = true;
    public string BackgroundColor { get; set; } = "#FF1E1E22";
    public string TextColor { get; set; } = "#FFFFFFFF";
    public string BorderColor { get; set; } = "#FF3A3A42";
    public string IconColor { get; set; } = "#FFFF8C00";
    public string ActiveColor { get; set; } = "#FF22C55E";
    public string InactiveColor { get; set; } = "#FFEF4444";
    public string CheckingColor { get; set; } = "#FFFACC15";
    public string PausedColor { get; set; } = "#FF9CA3AF";
    public bool BorderFollowsState { get; set; } = false;
    /// <summary>null = usar la transparencia global.</summary>
    public double? OpacityPercent { get; set; }

    // ---- Información visible
    public bool ShowIcon { get; set; } = true;
    public bool ShowTarget { get; set; } = true;
    public bool ShowState { get; set; } = true;
    public bool ShowResponse { get; set; } = true;
    public bool ShowExtra { get; set; } = true;

    // ---- Sonidos
    public bool SoundEnabled { get; set; } = true;
    public bool UpSoundEnabled { get; set; } = true;
    public bool DownSoundEnabled { get; set; } = true;
    /// <summary>Vacío = sonido predeterminado.</summary>
    public string UpSound { get; set; } = "";
    public string DownSound { get; set; } = "";
    public double SoundVolume { get; set; } = 0.8;
    public bool NotifyOnChange { get; set; } = true;

    // ---- Ventana flotante (píxeles físicos)
    public bool WidgetVisible { get; set; } = true;
    public int? WinX { get; set; }
    public int? WinY { get; set; }
    public int? WinW { get; set; }
    public int? WinH { get; set; }

    [JsonIgnore]
    public string DisplayTarget => Type switch
    {
        CheckType.Icmp => Host,
        CheckType.Tcp or CheckType.Udp => $"{Host}:{Port}",
        _ => Url,
    };

    [JsonIgnore]
    public string TypeLabel => Type switch
    {
        CheckType.Icmp => "ICMP Ping",
        CheckType.Tcp => "TCP",
        CheckType.Udp => "UDP",
        CheckType.Http => "HTTP",
        CheckType.Https => "HTTPS",
        _ => Type.ToString(),
    };

    public CheckerConfig Clone()
    {
        var c = (CheckerConfig)MemberwiseClone();
        return c;
    }

    /// <summary>Devuelve un mensaje de error si la configuración no es válida; null si es válida.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) return "El nombre no puede estar vacío.";
        if (TimeoutMs < 100 || TimeoutMs > 120_000) return "El tiempo de espera debe estar entre 100 y 120000 ms.";
        if (IntervalSeconds < 1 || IntervalSeconds > 86_400) return "El intervalo debe estar entre 1 y 86400 segundos.";
        if (FailuresToInactive < 1 || FailuresToInactive > 50) return "Los fallos para marcar inactivo deben estar entre 1 y 50.";
        switch (Type)
        {
            case CheckType.Icmp:
                if (string.IsNullOrWhiteSpace(Host)) return "Introduce una dirección IP o dominio.";
                break;
            case CheckType.Tcp:
            case CheckType.Udp:
                if (string.IsNullOrWhiteSpace(Host)) return "Introduce una dirección IP o dominio.";
                if (Port < 1 || Port > 65535) return "El puerto debe estar entre 1 y 65535.";
                if (Type == CheckType.Udp && !string.IsNullOrWhiteSpace(UdpPayloadHex) && !HexUtil.TryParse(UdpPayloadHex, out _))
                    return "El contenido hexadecimal UDP no es válido.";
                break;
            case CheckType.Http:
            case CheckType.Https:
                if (!UrlUtil.TryNormalize(Url, Type == CheckType.Https, out _, out var err)) return err;
                if (!StatusMatcher.IsValidSpec(ExpectedStatus)) return "El código HTTP esperado no es válido (ej.: 200, 200-299, 2xx, 200,301 o any).";
                break;
        }
        return null;
    }

    /// <summary>Firma de los campos que cambian QUÉ se monitoriza. Si cambia, el estado previo deja de ser válido.</summary>
    public string MonitorSignature() => string.Join('|', (int)Type, Host.Trim(), Port, Url.Trim(), ExpectedStatus, FollowRedirects,
        StrictCertificate, (int)UdpProbe, UdpPayloadHex, UdpNoReplyIsActive);
}

public static class HexUtil
{
    public static bool TryParse(string s, out byte[] data)
    {
        data = Array.Empty<byte>();
        var clean = new string(s.Where(ch => !char.IsWhiteSpace(ch) && ch != '-' && ch != ':').ToArray());
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) clean = clean[2..];
        if (clean.Length % 2 != 0) return false;
        try { data = Convert.FromHexString(clean); return true; } catch { return false; }
    }
}

public static class UrlUtil
{
    public static bool TryNormalize(string raw, bool https, out Uri uri, out string error)
    {
        uri = null!; error = "";
        var s = (raw ?? "").Trim();
        if (s.Length == 0) { error = "Introduce la URL completa."; return false; }
        if (!s.Contains("://")) s = (https ? "https://" : "http://") + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
        { error = "La URL no es válida."; return false; }
        if (https && u.Scheme != "https") { error = "Un chequeador HTTPS requiere una URL https://"; return false; }
        if (!https && u.Scheme != "http") { error = "Un chequeador HTTP requiere una URL http://"; return false; }
        uri = u; return true;
    }
}

public static class StatusMatcher
{
    public static bool IsValidSpec(string spec) => Parse(spec) != null;

    public static bool Matches(string spec, int status)
    {
        var ranges = Parse(spec);
        if (ranges == null) return status >= 200 && status < 300;
        foreach (var (lo, hi) in ranges) if (status >= lo && status <= hi) return true;
        return false;
    }

    private static List<(int lo, int hi)>? Parse(string? spec)
    {
        spec = (spec ?? "").Trim().ToLowerInvariant();
        if (spec.Length == 0) return null;
        var list = new List<(int, int)>();
        foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw is "any" or "*") { list.Add((100, 599)); continue; }
            if (raw.Length == 3 && raw[1] == 'x' && raw[2] == 'x' && char.IsDigit(raw[0])) { int d = raw[0] - '0'; list.Add((d * 100, d * 100 + 99)); continue; }
            var parts = raw.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length == 1 && int.TryParse(parts[0], out var a) && a is >= 100 and <= 599) { list.Add((a, a)); continue; }
            if (parts.Length == 2 && int.TryParse(parts[0], out var lo) && int.TryParse(parts[1], out var hi) && lo <= hi && lo >= 100 && hi <= 599) { list.Add((lo, hi)); continue; }
            return null;
        }
        return list.Count == 0 ? null : list;
    }
}
