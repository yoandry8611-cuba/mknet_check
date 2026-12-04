namespace MKnETchecK.Core.Models;

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimized { get; set; } = true;
    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.MinimizeToTray;
    public int DefaultIntervalSeconds { get; set; } = 3;
    public int DefaultTimeoutMs { get; set; } = 3000;
    public bool GlobalMute { get; set; } = false;
    /// <summary>Transparencia global de los recuadros: 100 = opacos, 30 = muy transparentes.</summary>
    public double DefaultOpacityPercent { get; set; } = 100;
    public bool AlwaysOnTop { get; set; } = true;
    public bool WidgetsVisible { get; set; } = true;
    public bool ShowBalloonNotifications { get; set; } = true;
    public int HistoryRetentionDays { get; set; } = 90;
    public int MaxConcurrentChecks { get; set; } = 100;
}
