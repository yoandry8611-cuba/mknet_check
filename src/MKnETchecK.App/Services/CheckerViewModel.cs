using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using MKnETchecK.Core.Engine;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Services;

/// <summary>Modelo de vista de un chequeador: une su configuración con el último estado conocido del motor.</summary>
public sealed class CheckerViewModel : INotifyPropertyChanged
{
    private readonly CheckerManager? _manager;
    private CheckerState _state = CheckerState.Checking;
    private CheckResult? _last;
    private double? _loss;
    private ImageBrush? _mask; private string? _maskKey;

    public event PropertyChangedEventHandler? PropertyChanged;
    public CheckerConfig Config { get; private set; }

    public CheckerViewModel(CheckerConfig cfg, CheckerManager? manager) { Config = cfg; _manager = manager; if (!cfg.Enabled) _state = CheckerState.Paused; }

    public void UpdateConfig(CheckerConfig cfg) { Config = cfg; Refresh(); }

    public void Apply(CheckerSnapshot s) { _state = s.State; _last = s.LastResult; _loss = s.LossPercent; Refresh(); }

    /// <summary>Solo para la vista previa del editor.</summary>
    public void PreviewState(CheckerState st)
    {
        _state = st;
        _last = st switch
        {
            CheckerState.Active => CheckResult.Ok(12.4, "Puerto abierto", Config.Type is CheckType.Http or CheckType.Https ? 200 : null),
            CheckerState.Inactive => CheckResult.Fail("Sin respuesta"),
            _ => null,
        };
        if (_last != null && Config.Type == CheckType.Icmp) _last.PacketLossPercent = st == CheckerState.Active ? 0 : 100;
        _loss = _last?.PacketLossPercent;
        Refresh();
    }

    public void PreviewStatePaused() { _state = CheckerState.Paused; Refresh(); }

    private void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    // ---- Identidad
    public string Id => Config.Id;
    public string Name => Config.Name;
    public string TypeLabel => Config.TypeLabel;
    public string TargetText => Config.DisplayTarget;
    public bool IsEnabledChecker { get => Config.Enabled; set { if (value != Config.Enabled) _manager?.SetEnabled(this, value); } }
    public bool WidgetVisibleFlag => Config.WidgetVisible;

    // ---- Estado
    public CheckerState State => _state;
    public string StateText => _state switch { CheckerState.Active => "ACTIVO", CheckerState.Inactive => "INACTIVO", CheckerState.Paused => "PAUSADO", _ => "COMPROBANDO" };
    public Brush StateBrush => BrushCache.Get(_state switch
    {
        CheckerState.Active => Config.ActiveColor, CheckerState.Inactive => Config.InactiveColor,
        CheckerState.Paused => Config.PausedColor, _ => Config.CheckingColor,
    });

    public string ResponseText => _state is CheckerState.Active or CheckerState.Inactive && _last?.ResponseMs is double ms
        ? (ms < 1 ? "<1 ms" : $"{ms.ToString(ms < 10 ? "0.0" : "0", CultureInfo.InvariantCulture)} ms") : "—";
    public string ResponseDisplay => (Config.ShowState ? "· " : "") + ResponseText;

    public string ExtraText
    {
        get
        {
            if (_state is CheckerState.Paused) return "Detenido";
            if (_last == null) return "Esperando primera comprobación…";
            switch (Config.Type)
            {
                case CheckType.Icmp: return $"Pérdida: {(_loss ?? _last.PacketLossPercent ?? 0).ToString("0.#", CultureInfo.InvariantCulture)}%";
                case CheckType.Http:
                case CheckType.Https:
                {
                    var t = _last.HttpStatus is int h ? $"HTTP {h}" : (_last.Error ?? "Sin respuesta");
                    if (_last.CertDaysLeft is int d && Config.Type == CheckType.Https) t += $" · cert. {d} d";
                    return t;
                }
                default:
                    if (_last.Success) return _last.Inconclusive ? "Abierto|filtrado" : (Config.Type == CheckType.Tcp ? "Puerto abierto" : "Responde");
                    return _last.Error ?? "Sin respuesta";
            }
        }
    }

    public string ErrorText => _state == CheckerState.Inactive ? (_last?.Error ?? "") : "";

    public string TooltipText
    {
        get
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Config.Name).AppendLine($"{Config.TypeLabel} · {Config.DisplayTarget}").Append($"Estado: {StateText}");
            if (_last != null) { sb.Append($"\nÚltima comprobación: {_last.TimestampUtc.ToLocalTime():HH:mm:ss}"); }
            if (!string.IsNullOrEmpty(_last?.Detail) && _state == CheckerState.Active) sb.Append("\n" + _last!.Detail);
            if (!string.IsNullOrEmpty(ErrorText)) sb.Append("\nError: " + ErrorText);
            sb.Append("\n\nClic derecho: opciones · Arrastrar: mover");
            return sb.ToString();
        }
    }

    // ---- Aspecto
    public Brush BackgroundBrush => BrushCache.Get(Config.BackgroundColor, "#FF1E1E22");
    public Brush TextBrush => BrushCache.Get(Config.TextColor);
    public Brush BorderBrushValue => Config.BorderFollowsState ? StateBrush : BrushCache.Get(Config.BorderColor, "#FF3A3A42");
    public Brush IconColorBrush => BrushCache.Get(Config.IconColor, "#FFFF8C00");
    public ImageSource? IconSource => IconService.Load(Config.IconKey);
    public Brush? IconMask
    {
        get
        {
            if (_mask != null && _maskKey == Config.IconKey) return _mask;
            var src = IconSource; if (src == null) return null;
            _mask = new ImageBrush(src) { Stretch = Stretch.Uniform }; _mask.Freeze(); _maskKey = Config.IconKey;
            return _mask;
        }
    }
    public double WidgetOpacity => Math.Clamp((Config.OpacityPercent ?? _manager?.Settings.DefaultOpacityPercent ?? 100) / 100.0, 0.2, 1.0);

    public Visibility IconVisibility => Config.ShowIcon ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TintedIconVisibility => Config.TintIcon ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PlainIconVisibility => Config.TintIcon ? Visibility.Collapsed : Visibility.Visible;
    public Visibility TargetVisibility => Config.ShowTarget ? Visibility.Visible : Visibility.Collapsed;
    public Visibility StateVisibility => Config.ShowState ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ResponseVisibility => Config.ShowResponse ? Visibility.Visible : Visibility.Collapsed;
    public Visibility StateLineVisibility => Config.ShowState || Config.ShowResponse ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ExtraVisibility => Config.ShowExtra ? Visibility.Visible : Visibility.Collapsed;
}
