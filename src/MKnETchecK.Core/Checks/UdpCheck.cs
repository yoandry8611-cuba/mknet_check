using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

/// <summary>
/// UDP no tiene conexión. Estrategia:
///  - Sonda específica (DNS, NTP, SNMP, STUN): se envía una petición válida y se exige una respuesta válida. Sin respuesta = servicio caído.
///  - Genérica: respuesta = abierto; ICMP "port unreachable" = cerrado; silencio = abierto|filtrado (inconcluso, nunca "cerrado").
/// </summary>
public sealed class UdpCheck : CheckBase
{
    protected override async Task<CheckResult> ExecuteAsync(CheckerConfig cfg, Stopwatch sw, CancellationToken token, CancellationToken external)
    {
        var addrs = await Dns.GetHostAddressesAsync(cfg.Host.Trim(), token).ConfigureAwait(false);
        var addr = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs.FirstOrDefault()
                   ?? throw new SocketException((int)SocketError.HostNotFound);

        var kind = Resolve(cfg);
        var (payload, validator, label) = BuildProbe(kind, cfg);

        using var sock = new Socket(addr.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        sock.Connect(new IPEndPoint(addr, cfg.Port));
        sw.Restart();
        try
        {
            await sock.SendAsync(payload, SocketFlags.None, token).ConfigureAwait(false);
            var buf = new byte[2048];
            // Se pueden recibir datagramas ajenos al protocolo: seguimos leyendo hasta el timeout.
            while (true)
            {
                int n = await sock.ReceiveAsync(buf, SocketFlags.None, token).ConfigureAwait(false);
                double ms = sw.Elapsed.TotalMilliseconds;
                if (validator == null || validator(buf.AsSpan(0, n)))
                    return CheckResult.Ok(ms, kind == UdpProbeKind.Generic ? "Respuesta recibida (abierto)" : $"Respuesta {label} válida");
                if (kind != UdpProbeKind.Generic && n > 0 && validator != null)
                    return CheckResult.Fail($"Respuesta no válida para {label}", ms);
            }
        }
        catch (SocketException se) when (se.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
        {
            return CheckResult.Fail("Puerto cerrado (ICMP: puerto inalcanzable)", sw.Elapsed.TotalMilliseconds);
        }
        catch (SocketException se) when (se.SocketErrorCode is SocketError.NetworkUnreachable or SocketError.HostUnreachable)
        {
            return CheckResult.Fail("Host o red inalcanzable");
        }
        catch (OperationCanceledException) when (!external.IsCancellationRequested)
        {
            if (kind == UdpProbeKind.Generic)
            {
                return cfg.UdpNoReplyIsActive
                    ? CheckResult.Ok(sw.Elapsed.TotalMilliseconds, "Sin respuesta: abierto|filtrado (no concluyente)", inconclusive: true)
                    : CheckResult.Fail("Sin respuesta UDP (abierto|filtrado)");
            }
            return CheckResult.Fail($"Sin respuesta del servicio {label}");
        }
    }

    public static UdpProbeKind Resolve(CheckerConfig cfg)
    {
        if (cfg.UdpProbe != UdpProbeKind.Auto) return cfg.UdpProbe;
        return cfg.Port switch
        {
            53 => UdpProbeKind.Dns,
            123 => UdpProbeKind.Ntp,
            161 => UdpProbeKind.Snmp,
            3478 or 19302 => UdpProbeKind.Stun,
            _ => UdpProbeKind.Generic,
        };
    }

    private delegate bool Validator(ReadOnlySpan<byte> data);

    private static (byte[] payload, Validator? validator, string label) BuildProbe(UdpProbeKind kind, CheckerConfig cfg)
    {
        switch (kind)
        {
            case UdpProbeKind.Dns:
            {
                var id = RandomNumberGenerator.GetBytes(2);
                var q = new List<byte> { id[0], id[1], 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
                foreach (var part in new[] { "example", "com" }) { q.Add((byte)part.Length); q.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
                q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                byte i0 = id[0], i1 = id[1];
                return (q.ToArray(), d => d.Length >= 12 && d[0] == i0 && d[1] == i1 && (d[2] & 0x80) != 0, "DNS");
            }
            case UdpProbeKind.Ntp:
            {
                var p = new byte[48]; p[0] = 0x1B;
                return (p, d => d.Length >= 48 && ((d[0] & 7) == 4 || (d[0] & 7) == 5), "NTP");
            }
            case UdpProbeKind.Snmp:
                return (BuildSnmpGet(), d => d.Length > 2 && d[0] == 0x30, "SNMP");
            case UdpProbeKind.Stun:
            {
                var p = new byte[20]; p[0] = 0x00; p[1] = 0x01; p[4] = 0x21; p[5] = 0x12; p[6] = 0xA4; p[7] = 0x42;
                RandomNumberGenerator.GetBytes(12).CopyTo(p, 8);
                var txn = p.AsSpan(8, 12).ToArray();
                return (p, d => d.Length >= 20 && (d[0] & 0xC0) == 0 && d[4] == 0x21 && d[5] == 0x12 && d[6] == 0xA4 && d[7] == 0x42 && d.Slice(8, 12).SequenceEqual(txn), "STUN");
            }
            default:
            {
                byte[] payload = Array.Empty<byte>();
                if (!string.IsNullOrWhiteSpace(cfg.UdpPayloadHex)) HexUtil.TryParse(cfg.UdpPayloadHex, out payload);
                if (payload.Length == 0) payload = new byte[] { 0x00 };
                return (payload, null, "UDP");
            }
        }
    }

    // SNMPv1 GET sysDescr.0 con comunidad "public" (BER). Cualquier respuesta SNMP demuestra que el agente está vivo.
    private static byte[] BuildSnmpGet()
    {
        static byte[] Tlv(byte tag, byte[] content)
        {
            var l = new List<byte> { tag };
            if (content.Length < 128) l.Add((byte)content.Length); else { l.Add(0x81); l.Add((byte)content.Length); }
            l.AddRange(content); return l.ToArray();
        }
        static byte[] Cat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
        var oid = Tlv(0x06, new byte[] { 0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00 });
        var varbind = Tlv(0x30, Cat(oid, new byte[] { 0x05, 0x00 }));
        var vbl = Tlv(0x30, varbind);
        var pdu = Tlv(0xA0, Cat(Tlv(0x02, new byte[] { 0, 0, 0, 1 }), Tlv(0x02, new byte[] { 0 }), Tlv(0x02, new byte[] { 0 }), vbl));
        return Tlv(0x30, Cat(Tlv(0x02, new byte[] { 0 }), Tlv(0x04, System.Text.Encoding.ASCII.GetBytes("public")), pdu));
    }
}
