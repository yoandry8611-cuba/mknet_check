using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using MKnETchecK.App.Services;
using MKnETchecK.Core.Checks;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Views;

public partial class CheckerEditWindow : Window
{
    private readonly CheckerConfig _work;
    private readonly CheckerViewModel _previewVm;
    private readonly List<ToggleButton> _iconButtons = new();
    private readonly List<(string label, Func<CheckerConfig, string> getter, Action<CheckerConfig, string> setter, Button swatch, TextBlock hex, bool alpha)> _colorRows = new();
    private string _iconKey, _upKey, _downKey;
    private CheckerState _previewState = CheckerState.Active;
    private bool _loading = true;
    private static readonly int[] IntervalValues = { 3, 5, 10, 15, 30, 60 };

    public CheckerConfig? Result { get; private set; }

    public CheckerEditWindow(Window? owner, CheckerConfig cfg, bool isNew)
    {
        InitializeComponent();
        if (owner != null && owner.IsVisible) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Title = isNew ? "Nuevo chequeador" : "Editar chequeador — " + cfg.Name;
        _work = cfg.Clone();
        _iconKey = _work.IconKey; _upKey = _work.UpSound; _downKey = _work.DownSound;
        _previewVm = new CheckerViewModel(_work.Clone(), null);
        Preview.DataContext = _previewVm;
        BuildIconList(); BuildColorRows();
        Load();
        _loading = false;
        SyncPreview();
        Loaded += (_, _) => NameBox.Focus();
    }

    // ===================== Carga =====================
    private void Load()
    {
        var c = _work;
        NameBox.Text = c.Name; TypeBox.SelectedIndex = (int)c.Type;
        HostBox.Text = c.Host; PortBox.Text = c.Port.ToString(CultureInfo.InvariantCulture); UrlBox.Text = c.Url;
        ExpectedBox.Text = c.ExpectedStatus; FollowBox.IsChecked = c.FollowRedirects; StrictBox.IsChecked = c.StrictCertificate;
        UdpProbeBox.SelectedIndex = (int)c.UdpProbe; UdpHexBox.Text = c.UdpPayloadHex; UdpNoReplyBox.IsChecked = c.UdpNoReplyIsActive;
        TimeoutBox.Text = c.TimeoutMs.ToString(CultureInfo.InvariantCulture); FailBox.Text = c.FailuresToInactive.ToString(CultureInfo.InvariantCulture);
        int idx = Array.IndexOf(IntervalValues, c.IntervalSeconds);
        if (idx >= 0) IntervalBox.SelectedIndex = idx; else { IntervalBox.SelectedIndex = IntervalValues.Length; IntervalCustomBox.Text = c.IntervalSeconds.ToString(CultureInfo.InvariantCulture); }
        EnabledBox.IsChecked = c.Enabled; WidgetBox.IsChecked = c.WidgetVisible;

        TintBox.IsChecked = c.TintIcon; BorderStateBox.IsChecked = c.BorderFollowsState;
        GlobalOpacityBox.IsChecked = c.OpacityPercent == null; OpacitySlider.Value = c.OpacityPercent ?? 100; OpacitySlider.IsEnabled = c.OpacityPercent != null;
        ShowIconBox.IsChecked = c.ShowIcon; ShowTargetBox.IsChecked = c.ShowTarget; ShowStateBox.IsChecked = c.ShowState;
        ShowResponseBox.IsChecked = c.ShowResponse; ShowExtraBox.IsChecked = c.ShowExtra;

        SoundBox.IsChecked = c.SoundEnabled; UpSoundBox.IsChecked = c.UpSoundEnabled; DownSoundBox.IsChecked = c.DownSoundEnabled;
        UpPathBox.Text = SoundLabel(_upKey); DownPathBox.Text = SoundLabel(_downKey);
        VolumeSlider.Value = Math.Clamp(c.SoundVolume, 0, 1) * 100; NotifyBox.IsChecked = c.NotifyOnChange;
        UpdatePanels(); RefreshColorRows(); SelectIcon(_iconKey);
    }

    private static string SoundLabel(string key) => AssetStore.IsCustom(key) ? AssetStore.Display(key) : "Sonido predeterminado";

    // ===================== Lectura =====================
    /// <summary>Vuelca los controles en 'c'. Con strict=false ignora números inválidos (vista previa).</summary>
    private bool Collect(CheckerConfig c, bool strict, out string? error)
    {
        error = null;
        c.Name = NameBox.Text.Trim(); c.Type = (CheckType)Math.Max(0, TypeBox.SelectedIndex);
        c.Host = HostBox.Text.Trim(); c.Url = UrlBox.Text.Trim();
        if (int.TryParse(PortBox.Text.Trim(), out var port)) c.Port = port; else if (strict && c.Type is CheckType.Tcp or CheckType.Udp) { error = "El puerto debe ser un número entre 1 y 65535."; return false; }
        c.ExpectedStatus = string.IsNullOrWhiteSpace(ExpectedBox.Text) ? "200" : ExpectedBox.Text.Trim();
        c.FollowRedirects = FollowBox.IsChecked == true; c.StrictCertificate = StrictBox.IsChecked == true;
        c.UdpProbe = (UdpProbeKind)Math.Max(0, UdpProbeBox.SelectedIndex); c.UdpPayloadHex = UdpHexBox.Text.Trim(); c.UdpNoReplyIsActive = UdpNoReplyBox.IsChecked == true;
        if (int.TryParse(TimeoutBox.Text.Trim(), out var to)) c.TimeoutMs = to; else if (strict) { error = "El tiempo máximo de espera debe ser un número (ms)."; return false; }
        if (int.TryParse(FailBox.Text.Trim(), out var fl)) c.FailuresToInactive = fl; else if (strict) { error = "Los fallos para marcar INACTIVO deben ser un número."; return false; }
        if (IntervalBox.SelectedIndex >= 0 && IntervalBox.SelectedIndex < IntervalValues.Length) c.IntervalSeconds = IntervalValues[IntervalBox.SelectedIndex];
        else if (int.TryParse(IntervalCustomBox.Text.Trim(), out var iv)) c.IntervalSeconds = iv;
        else if (strict) { error = "El intervalo personalizado debe ser un número de segundos."; return false; }
        c.Enabled = EnabledBox.IsChecked == true; c.WidgetVisible = WidgetBox.IsChecked == true;

        c.IconKey = _iconKey; c.TintIcon = TintBox.IsChecked == true; c.BorderFollowsState = BorderStateBox.IsChecked == true;
        c.OpacityPercent = GlobalOpacityBox.IsChecked == true ? null : Math.Round(OpacitySlider.Value);
        c.ShowIcon = ShowIconBox.IsChecked == true; c.ShowTarget = ShowTargetBox.IsChecked == true; c.ShowState = ShowStateBox.IsChecked == true;
        c.ShowResponse = ShowResponseBox.IsChecked == true; c.ShowExtra = ShowExtraBox.IsChecked == true;
        // colores: ya están en _work (se editan directamente)
        c.BackgroundColor = _work.BackgroundColor; c.TextColor = _work.TextColor; c.BorderColor = _work.BorderColor; c.IconColor = _work.IconColor;
        c.ActiveColor = _work.ActiveColor; c.InactiveColor = _work.InactiveColor; c.CheckingColor = _work.CheckingColor; c.PausedColor = _work.PausedColor;

        c.SoundEnabled = SoundBox.IsChecked == true; c.UpSoundEnabled = UpSoundBox.IsChecked == true; c.DownSoundEnabled = DownSoundBox.IsChecked == true;
        c.UpSound = _upKey; c.DownSound = _downKey; c.SoundVolume = VolumeSlider.Value / 100.0; c.NotifyOnChange = NotifyBox.IsChecked == true;
        return true;
    }

    // ===================== Paneles según el tipo =====================
    private void UpdatePanels()
    {
        var t = (CheckType)Math.Max(0, TypeBox.SelectedIndex);
        HostPanel.Visibility = t is CheckType.Icmp or CheckType.Tcp or CheckType.Udp ? Visibility.Visible : Visibility.Collapsed;
        PortPanel.Visibility = t is CheckType.Tcp or CheckType.Udp ? Visibility.Visible : Visibility.Collapsed;
        UrlPanel.Visibility = t is CheckType.Http or CheckType.Https ? Visibility.Visible : Visibility.Collapsed;
        StrictPanel.Visibility = t == CheckType.Https ? Visibility.Visible : Visibility.Collapsed;
        UdpPanel.Visibility = t == CheckType.Udp ? Visibility.Visible : Visibility.Collapsed;
        UpdateUdpGeneric();
    }
    private void UpdateUdpGeneric()
    {
        int i = UdpProbeBox.SelectedIndex;
        // Genérica (1) o Automática (0, puede acabar siendo genérica en puertos no estándar)
        UdpGenericPanel.Visibility = i is 0 or 1 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void OnTypeChanged(object s, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        UpdatePanels(); SyncPreview();
    }
    private void OnUdpProbeChanged(object s, SelectionChangedEventArgs e) { if (!_loading) UpdateUdpGeneric(); }
    private void OnIntervalChanged(object s, SelectionChangedEventArgs e)
    {
        bool custom = IntervalBox.SelectedIndex == IntervalValues.Length;
        IntervalCustomBox.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        IntervalCustomLabel.Visibility = IntervalCustomBox.Visibility;
    }

    // ===================== Íconos =====================
    private void BuildIconList()
    {
        foreach (var ic in IconService.Builtin) AddIconButton(ic.Key, ic.Name);
        if (AssetStore.IsCustom(_iconKey)) AddIconButton(_iconKey, "Ícono personalizado");
    }

    private void AddIconButton(string key, string tooltip)
    {
        var tb = new ToggleButton
        {
            Width = 52, Height = 52, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(6), Tag = key, ToolTip = tooltip,
            Content = new Image { Source = IconService.Load(key), Stretch = Stretch.Uniform },
        };
        tb.Click += (_, _) => { SelectIcon(key); SyncPreview(); };
        _iconButtons.Add(tb);
        // IconList es un ItemsControl con WrapPanel: se añaden como Items.
        IconList.Items.Add(tb);
    }

    private void SelectIcon(string key)
    {
        _iconKey = key;
        foreach (var b in _iconButtons) b.IsChecked = (string)b.Tag == key;
    }

    private void OnImportIcon(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Importar ícono", Filter = "Imágenes (*.png;*.ico;*.svg)|*.png;*.ico;*.svg" };
        if (dlg.ShowDialog(this) != true) return;
        string key;
        try
        {
            if (new FileInfo(dlg.FileName).Length > 10 * 1024 * 1024) { MessageBox.Show(this, "El archivo es demasiado grande (máximo 10 MB).", "MKnETchecK"); return; }
            key = AssetStore.Import(true, dlg.FileName);
        }
        catch (Exception ex) { MessageBox.Show(this, "No se pudo importar el ícono: " + ex.Message, "MKnETchecK"); return; }
        var img = IconService.Load(key);
        if (img == null || ReferenceEquals(img, IconService.Load("server")))
        {
            MessageBox.Show(this, "El archivo no se pudo leer como imagen. Prueba con otro PNG, ICO o SVG.", "MKnETchecK");
            return;
        }
        AddIconButton(key, "Ícono personalizado: " + AssetStore.Display(key));
        TintBox.IsChecked = false;  // los íconos importados suelen traer sus propios colores
        SelectIcon(key); SyncPreview();
    }

    // ===================== Colores =====================
    private void BuildColorRows()
    {
        void Row(string label, Func<CheckerConfig, string> g, Action<CheckerConfig, string> st, bool alpha = true)
        {
            var swatch = new Button { Width = 64, Height = 28, Padding = new Thickness(0), Margin = new Thickness(0, 0, 12, 0) };
            var hex = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(12, 0, 0, 0) };
            var row = (label, g, st, swatch, hex, alpha);
            _colorRows.Add(row);
            swatch.Click += (_, _) =>
            {
                var picked = ColorPickerWindow.Pick(this, g(_work), alpha);
                if (picked == null) return;
                st(_work, picked); RefreshColorRows(); SyncPreview();
            };
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tx = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(swatch, 1); Grid.SetColumn(hex, 2);
            grid.Children.Add(tx); grid.Children.Add(swatch); grid.Children.Add(hex);
            ColorList.Items.Add(grid);
        }
        Row("Fondo", c => c.BackgroundColor, (c, v) => c.BackgroundColor = v);
        Row("Texto", c => c.TextColor, (c, v) => c.TextColor = v);
        Row("Borde", c => c.BorderColor, (c, v) => c.BorderColor = v);
        Row("Ícono", c => c.IconColor, (c, v) => c.IconColor = v);
        Row("Indicador: ACTIVO", c => c.ActiveColor, (c, v) => c.ActiveColor = v, false);
        Row("Indicador: INACTIVO", c => c.InactiveColor, (c, v) => c.InactiveColor = v, false);
        Row("Indicador: COMPROBANDO", c => c.CheckingColor, (c, v) => c.CheckingColor = v, false);
        Row("Indicador: PAUSADO", c => c.PausedColor, (c, v) => c.PausedColor = v, false);

        var reset = new Button { Content = "Restablecer colores predeterminados", Margin = new Thickness(0, 8, 0, 0) };
        reset.Click += (_, _) =>
        {
            var d = new CheckerConfig();
            _work.BackgroundColor = d.BackgroundColor; _work.TextColor = d.TextColor; _work.BorderColor = d.BorderColor; _work.IconColor = d.IconColor;
            _work.ActiveColor = d.ActiveColor; _work.InactiveColor = d.InactiveColor; _work.CheckingColor = d.CheckingColor; _work.PausedColor = d.PausedColor;
            RefreshColorRows(); SyncPreview();
        };
        ColorList.Items.Add(reset);
    }

    private void RefreshColorRows()
    {
        foreach (var r in _colorRows)
        {
            var hex = r.getter(_work);
            r.swatch.Background = new SolidColorBrush(BrushCache.ParseColor(hex));
            r.hex.Text = hex;
        }
    }

    private void OnOpacityModeChanged(object s, RoutedEventArgs e) { OpacitySlider.IsEnabled = GlobalOpacityBox.IsChecked != true; }
    private void OnOpacityChanged(object s, RoutedPropertyChangedEventArgs<double> e) { }

    // ===================== Vista previa =====================
    private void OnAnyChanged(object s, EventArgs e) => SyncPreview();

    private void SyncPreview()
    {
        if (_loading) return;
        var c = _work.Clone();
        Collect(c, false, out _);
        if (string.IsNullOrWhiteSpace(c.Name)) c.Name = "Sin nombre";
        _previewVm.UpdateConfig(c);
        _previewVm.PreviewState(_previewState);
    }
    private void SetPreview(CheckerState st) { _previewState = st; SyncPreview(); }
    private void OnPreviewActive(object s, RoutedEventArgs e) => SetPreview(CheckerState.Active);
    private void OnPreviewInactive(object s, RoutedEventArgs e) => SetPreview(CheckerState.Inactive);
    private void OnPreviewChecking(object s, RoutedEventArgs e) => SetPreview(CheckerState.Checking);
    private void OnPreviewPaused(object s, RoutedEventArgs e) => SetPreview(CheckerState.Paused);

    // ===================== Sonidos =====================
    private string? PickSound()
    {
        var dlg = new OpenFileDialog { Title = "Seleccionar sonido", Filter = "Audio (*.wav;*.mp3;*.wma;*.aac;*.m4a;*.ogg)|*.wav;*.mp3;*.wma;*.aac;*.m4a;*.ogg|Todos los archivos|*.*" };
        if (dlg.ShowDialog(this) != true) return null;
        try
        {
            if (new FileInfo(dlg.FileName).Length > 20 * 1024 * 1024) { MessageBox.Show(this, "El archivo es demasiado grande (máximo 20 MB).", "MKnETchecK"); return null; }
            return AssetStore.Import(false, dlg.FileName);
        }
        catch (Exception ex) { MessageBox.Show(this, "No se pudo importar el sonido: " + ex.Message, "MKnETchecK"); return null; }
    }
    private void OnBrowseUp(object s, RoutedEventArgs e) { var k = PickSound(); if (k != null) { _upKey = k; UpPathBox.Text = SoundLabel(k); } }
    private void OnBrowseDown(object s, RoutedEventArgs e) { var k = PickSound(); if (k != null) { _downKey = k; DownPathBox.Text = SoundLabel(k); } }
    private void OnDefaultUp(object s, RoutedEventArgs e) { _upKey = ""; UpPathBox.Text = SoundLabel(""); }
    private void OnDefaultDown(object s, RoutedEventArgs e) { _downKey = ""; DownPathBox.Text = SoundLabel(""); }
    private void OnPreviewUp(object s, RoutedEventArgs e) => App.Manager.Sounds.Preview(_upKey, true, VolumeSlider.Value / 100.0);
    private void OnPreviewDown(object s, RoutedEventArgs e) => App.Manager.Sounds.Preview(_downKey, false, VolumeSlider.Value / 100.0);

    // ===================== Probar / guardar =====================
    private async void OnTest(object s, RoutedEventArgs e)
    {
        var c = _work.Clone();
        if (!Collect(c, true, out var err) || (err = c.Validate()) != null)
        { TestResult.Foreground = Brushes.OrangeRed; TestResult.Text = err ?? "Configuración no válida."; return; }
        TestButton.IsEnabled = false; TestResult.Foreground = Brushes.Gray; TestResult.Text = "Comprobando…";
        try
        {
            var r = await Task.Run(() => CheckFactory.For(c.Type).RunAsync(c, CancellationToken.None));
            string ms = r.ResponseMs is double d ? $" · {(d < 1 ? "<1" : d.ToString("0.#", CultureInfo.InvariantCulture))} ms" : "";
            if (r.Success)
            {
                TestResult.Foreground = Brushes.LimeGreen;
                TestResult.Text = "✔ " + (r.Detail ?? "Responde") + ms + (r.HttpStatus is int h ? $" · HTTP {h}" : "") + (r.CertDaysLeft is int dl ? $" · certificado válido {dl} días" : "");
            }
            else { TestResult.Foreground = Brushes.OrangeRed; TestResult.Text = "✘ " + r.Error + ms; }
        }
        catch (Exception ex) { TestResult.Foreground = Brushes.OrangeRed; TestResult.Text = "✘ " + ex.Message; }
        finally { TestButton.IsEnabled = true; }
    }

    private void OnSave(object s, RoutedEventArgs e)
    {
        var c = _work.Clone();
        if (!Collect(c, true, out var err)) { MessageBox.Show(this, err, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        err = c.Validate();
        if (err != null) { MessageBox.Show(this, err, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (c.Type is CheckType.Http or CheckType.Https && UrlUtil.TryNormalize(c.Url, c.Type == CheckType.Https, out var u, out _)) c.Url = u.ToString();
        Result = c; DialogResult = true;
    }
    private void OnCancel(object s, RoutedEventArgs e) => DialogResult = false;
}
