using System.Drawing;
using System.Windows.Threading;
using MKnETchecK.Core.Models;
using WF = System.Windows.Forms;

namespace MKnETchecK.App.Services;

/// <summary>Ícono de la bandeja del sistema (NotifyIcon) con el menú pedido: abrir, mostrar/ocultar, pausar, reanudar, configuración, salir.</summary>
public sealed class TrayService : IDisposable
{
    private readonly WF.NotifyIcon _icon;
    private readonly App _app;
    private readonly CheckerManager _manager;
    private readonly WF.ToolStripMenuItem _open, _toggleWidgets, _pause, _resume, _mute, _settings, _exit;
    private readonly List<(string title, string text)> _balloonQueue = new();
    private readonly DispatcherTimer _balloonTimer;
    private readonly Icon _appIcon;

    public TrayService(App app, CheckerManager manager)
    {
        _app = app; _manager = manager;
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/MKnETchecK.ico"))!.Stream;
        _appIcon = new Icon(stream, WF.SystemInformation.SmallIconSize);

        var menu = new WF.ContextMenuStrip { ShowImageMargin = false, Renderer = new WF.ToolStripProfessionalRenderer(new DarkColors()), ForeColor = Color.White, Font = new Font("Segoe UI", 9.5f) };
        _open = new WF.ToolStripMenuItem("Abrir MKnETchecK") { Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold) };
        _toggleWidgets = new WF.ToolStripMenuItem("Ocultar chequeadores");
        _pause = new WF.ToolStripMenuItem("Pausar todos los chequeadores");
        _resume = new WF.ToolStripMenuItem("Reanudar todos los chequeadores");
        _mute = new WF.ToolStripMenuItem("Silenciar todos los sonidos");
        _settings = new WF.ToolStripMenuItem("Configuración…");
        _exit = new WF.ToolStripMenuItem("Salir");
        _open.Click += (_, _) => _app.ShowMainWindow();
        _toggleWidgets.Click += (_, _) => _manager.ToggleWidgetsVisible();
        _pause.Click += (_, _) => _manager.SetGlobalPaused(true);
        _resume.Click += (_, _) => _manager.SetGlobalPaused(false);
        _mute.Click += (_, _) => _manager.SetMute(!_manager.GlobalMute);
        _settings.Click += (_, _) => { _app.ShowMainWindow(); WindowFactory.ShowSettings(); };
        _exit.Click += (_, _) => _app.ExitApplication();
        menu.Items.AddRange(new WF.ToolStripItem[] { _open, new WF.ToolStripSeparator(), _toggleWidgets, _pause, _resume, _mute, new WF.ToolStripSeparator(), _settings, new WF.ToolStripSeparator(), _exit });
        menu.Opening += (_, _) => RefreshMenu();

        _icon = new WF.NotifyIcon { Icon = _appIcon, Text = "MKnETchecK", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) _app.ShowMainWindow(); };   // clic en el ícono = abrir ventana principal

        _balloonTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        _balloonTimer.Tick += (_, _) => FlushBalloons();
        _manager.BalloonRequested += OnBalloon;
        _manager.SummaryChanged += UpdateTooltip;
        UpdateTooltip();
    }

    private void RefreshMenu()
    {
        _toggleWidgets.Text = _manager.WidgetsVisible ? "Ocultar chequeadores" : "Mostrar chequeadores";
        _pause.Enabled = !_manager.IsGloballyPaused; _resume.Enabled = _manager.IsGloballyPaused;
        _mute.Text = _manager.GlobalMute ? "Activar sonidos" : "Silenciar todos los sonidos";
    }

    private void UpdateTooltip()
    {
        var s = _manager.Stats;
        var text = $"MKnETchecK — {s.Active} activos · {s.Inactive} inactivos" + (s.Paused > 0 ? $" · {s.Paused} pausados" : "");
        _icon.Text = text.Length > 63 ? text[..63] : text;    // límite de NotifyIcon.Text
    }

    // Agrupa avisos para no inundar el centro de notificaciones si caen muchos equipos a la vez.
    private void OnBalloon(string title, string text)
    {
        _balloonQueue.Add((title, text));
        if (!_balloonTimer.IsEnabled) _balloonTimer.Start();
    }

    private void FlushBalloons()
    {
        _balloonTimer.Stop();
        if (_balloonQueue.Count == 0) return;
        var items = _balloonQueue.ToList(); _balloonQueue.Clear();
        bool anyDown = items.Any(i => i.text.Contains("Dejó de responder"));
        if (items.Count == 1) _icon.ShowBalloonTip(5000, items[0].title, items[0].text, anyDown ? WF.ToolTipIcon.Warning : WF.ToolTipIcon.Info);
        else _icon.ShowBalloonTip(6000, $"{items.Count} cambios de estado", string.Join("\n", items.Take(4).Select(i => i.title)) + (items.Count > 4 ? $"\n… y {items.Count - 4} más" : ""), anyDown ? WF.ToolTipIcon.Warning : WF.ToolTipIcon.Info);
    }

    public void ShowInfo(string title, string text) => _icon.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.Info);

    public void Dispose()
    {
        _manager.BalloonRequested -= OnBalloon; _manager.SummaryChanged -= UpdateTooltip;
        _balloonTimer.Stop();
        _icon.Visible = false; _icon.Dispose(); _appIcon.Dispose();
    }

    private sealed class DarkColors : WF.ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(32, 32, 36), Sel = Color.FromArgb(70, 70, 78), Line = Color.FromArgb(70, 70, 78);
        public override Color ToolStripDropDownBackground => Bg;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Sel;
        public override Color MenuItemSelected => Sel;
        public override Color MenuItemSelectedGradientBegin => Sel;
        public override Color MenuItemSelectedGradientEnd => Sel;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Line;
    }
}
