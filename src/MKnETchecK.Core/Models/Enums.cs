namespace MKnETchecK.Core.Models;

public enum CheckType { Icmp = 0, Tcp = 1, Udp = 2, Http = 3, Https = 4 }

public enum CheckerState { Checking = 0, Active = 1, Inactive = 2, Paused = 3 }

/// <summary>Sonda UDP específica de protocolo. Auto = se elige por puerto.</summary>
public enum UdpProbeKind { Auto = 0, Generic = 1, Dns = 2, Ntp = 3, Snmp = 4, Stun = 5 }

public enum CloseBehavior { MinimizeToTray = 0, Exit = 1, Ask = 2 }
