using System.Diagnostics;
using System.Globalization;
using System.Windows;
using Microsoft.Win32;
using MKnETchecK.App.Services;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(Window? owner)
    {
        InitializeComponent();
        if (owner != null && owner.IsVisible) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        LoadFrom(App.Manager.Settings);
        var v = typeof(SettingsWindow).Assembly.GetName().Version;
        AboutText.Text = $"MKnETchecK {v?.Major}.{v?.Minor}.{v?.Build} · Datos en: {AppPaths.DataDir}";
    }

    private void LoadFrom(AppSettings s)
    {
        StartupBox.IsChecked = s.StartWithWindows; MinimizedBox.IsChecked = s.StartMinimized;
        CloseBox.SelectedIndex = (int)s.CloseBehavior;
        IntervalBox.Text = s.DefaultIntervalSeconds.ToString(CultureInfo.InvariantCulture);
        TimeoutBox.Text = s.DefaultTimeoutMs.ToString(CultureInfo.InvariantCulture);
        ConcurrencyBox.Text = s.MaxConcurrentChecks.ToString(CultureInfo.InvariantCulture);
        MuteBox.IsChecked = s.GlobalMute; BalloonBox.IsChecked = s.ShowBalloonNotifications;
        TopBox.IsChecked = s.AlwaysOnTop; WidgetsBox.IsChecked = s.WidgetsVisible; OpacitySlider.Value = s.DefaultOpacityPercent;
        RetentionBox.Text = s.HistoryRetentionDays.ToString(CultureInfo.InvariantCulture);
    }

    private bool TryRead(out AppSettings s, out string? error)
    {
        error = null;
        s = new AppSettings
        {
            StartWithWindows = StartupBox.IsChecked == true, StartMinimized = MinimizedBox.IsChecked == true,
            CloseBehavior = (CloseBehavior)Math.Max(0, CloseBox.SelectedIndex), GlobalMute = MuteBox.IsChecked == true,
            ShowBalloonNotifications = BalloonBox.IsChecked == true, AlwaysOnTop = TopBox.IsChecked == true,
            WidgetsVisible = WidgetsBox.IsChecked == true, DefaultOpacityPercent = Math.Round(OpacitySlider.Value),
        };
        if (!int.TryParse(IntervalBox.Text.Trim(), out var iv) || iv < 1 || iv > 86400) { error = "El intervalo predeterminado debe ser un número entre 1 y 86400 segundos."; return false; }
        if (!int.TryParse(TimeoutBox.Text.Trim(), out var to) || to < 100 || to > 120000) { error = "El tiempo de espera debe estar entre 100 y 120000 ms."; return false; }
        if (!int.TryParse(ConcurrencyBox.Text.Trim(), out var cc) || cc < 1 || cc > 2000) { error = "Las comprobaciones simultáneas deben estar entre 1 y 2000."; return false; }
        if (!int.TryParse(RetentionBox.Text.Trim(), out var rd) || rd < 1 || rd > 3650) { error = "El historial debe conservarse entre 1 y 3650 días."; return false; }
        s.DefaultIntervalSeconds = iv; s.DefaultTimeoutMs = to; s.MaxConcurrentChecks = cc; s.HistoryRetentionDays = rd;
        return true;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!TryRead(out var s, out var err)) { MessageBox.Show(this, err, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        App.Manager.ApplySettings(s);
        DialogResult = true;
    }
    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Title = "Exportar configuración", Filter = "Configuración MKnETchecK (*.mknc.json)|*.mknc.json|JSON (*.json)|*.json", FileName = $"MKnETchecK_{DateTime.Now:yyyyMMdd}.mknc.json" };
        if (dlg.ShowDialog(this) != true) return;
        try { App.Manager.ExportConfig(dlg.FileName); MessageBox.Show(this, "Configuración exportada:\n" + dlg.FileName, "MKnETchecK"); }
        catch (Exception ex) { MessageBox.Show(this, "No se pudo exportar: " + ex.Message, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Importar configuración", Filter = "Configuración MKnETchecK (*.json)|*.json|Todos los archivos|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        var bundle = ConfigTransfer.Read(dlg.FileName, out var err);
        if (bundle == null) { MessageBox.Show(this, err, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var r = MessageBox.Show(this,
            $"El archivo contiene {bundle.Checkers.Count} chequeador(es).\n\nSí = REEMPLAZAR toda la configuración actual\nNo = COMBINAR (añadir a los existentes)\nCancelar = no importar",
            "Importar configuración", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return;
        var (ok, bad) = App.Manager.ImportConfig(bundle, r == MessageBoxResult.Yes);
        MessageBox.Show(this, $"Importados: {ok}" + (bad > 0 ? $"\nOmitidos por configuración no válida: {bad}" : ""), "MKnETchecK");
        LoadFrom(App.Manager.Settings);
    }

    private void OnRestore(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "¿Restaurar todos los ajustes generales a sus valores predeterminados?\nTus chequeadores no se modifican.", "MKnETchecK", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Manager.RestoreDefaultSettings();
        LoadFrom(App.Manager.Settings);
    }

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true }); } catch { }
    }
}
