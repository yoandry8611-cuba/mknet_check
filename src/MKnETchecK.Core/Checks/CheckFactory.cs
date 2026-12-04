using MKnETchecK.Core.Models;

namespace MKnETchecK.Core.Checks;

public static class CheckFactory
{
    private static readonly IcmpCheck Icmp = new();
    private static readonly TcpCheck Tcp = new();
    private static readonly UdpCheck Udp = new();
    private static readonly HttpCheck Http = new();

    public static ICheck For(CheckType t) => t switch
    {
        CheckType.Icmp => Icmp,
        CheckType.Tcp => Tcp,
        CheckType.Udp => Udp,
        _ => Http,
    };
}
