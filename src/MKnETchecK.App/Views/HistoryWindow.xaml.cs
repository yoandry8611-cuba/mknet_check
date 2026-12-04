using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using MKnETchecK.App.Services;
using MKnETchecK.Core.Models;
using MKnETchecK.Data;

namespace MKnETchecK.App.Views;

public partial class HistoryWindow : Window
{
    private sealed record Row(string Time, string State, Brush Brush, string Response, string Detail);

    private readonly CheckerViewModel _vm;

    public HistoryWindow(CheckerViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        TitleText.Text = vm.Name;
        SubtitleText.Text = $"{vm.TypeLabel} · {vm.TargetText}";
        Title = "Historial — " + vm.Name;
        Loaded += async (_, _) => await LoadAsync();
    }

    private static string Pct(double? v) => v.HasValue ? v.Value.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "—";
    private static string Dur(double secs)
    {
        var t = TimeSpan.FromSeconds(secs);
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays} d {t.Hours} h {t.Minutes} min";
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes} min";
        if (t.TotalMinutes >= 1) return $"{(int)t.TotalMinutes} min {t.Seconds} s";
        return $"{(int)t.TotalSeconds} s";
    }

    private async Task LoadAsync()
    {
        var store = App.Manager.Store; var id = _vm.Id; var cfg = _vm.Config;
        App.Manager.Recorder.Flush();   // incluye lo que aún está en memoria
        var data = await Task.Run(() =>
        {
            var now = DateTime.UtcNow;
            return (
                a24: store.GetAvailability(id, now.AddHours(-24)), a7: store.GetAvailability(id, now.AddDays(-7)),
                a30: store.GetAvailability(id, now.AddDays(-30)), all: store.GetAvailability(id, null),
                up: store.GetUptime(id, null, now), ev: store.GetEvents(id, 2000));
        });
        Av24.Text = Pct(data.a24.AvailabilityPercent); Av7.Text = Pct(data.a7.AvailabilityPercent);
        Av30.Text = Pct(data.a30.AvailabilityPercent); AvAll.Text = Pct(data.all.AvailabilityPercent);
        UpTime.Text = Dur(data.up.ActiveSeconds); DownTime.Text = Dur(data.up.InactiveSeconds); Outages.Text = data.up.Outages.ToString(CultureInfo.InvariantCulture);
        Resp.Text = data.a24.AvgMs.HasValue ? $"{data.a24.AvgMs:0.#} · {data.a24.MinMs:0.#} · {data.a24.MaxMs:0.#} ms" : "—";

        Grid.ItemsSource = data.ev.Select(e => new Row(
            e.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            CsvExporter.StateName(e.State),
            BrushCache.Get(e.State switch { CheckerState.Active => cfg.ActiveColor, CheckerState.Inactive => cfg.InactiveColor, CheckerState.Paused => cfg.PausedColor, _ => cfg.CheckingColor }),
            e.ResponseMs.HasValue ? e.ResponseMs.Value.ToString("0.#", CultureInfo.InvariantCulture) + " ms" : "—",
            e.Error ?? "")).ToList();
    }

    private async void OnRefresh(object s, RoutedEventArgs e) => await LoadAsync();

    private void OnExportEvents(object s, RoutedEventArgs e) => Export("eventos", (path) => CsvExporter.ExportEvents(App.Manager.Store, _vm.Config, path));
    private void OnExportSamples(object s, RoutedEventArgs e) => Export("muestras", (path) => { App.Manager.Recorder.Flush(); CsvExporter.ExportSamples(App.Manager.Store, _vm.Config, path); });

    private void Export(string kind, Action<string> action)
    {
        var safe = new string(_vm.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        var dlg = new SaveFileDialog { Title = "Exportar " + kind, Filter = "CSV (*.csv)|*.csv", FileName = $"{safe}_{kind}_{DateTime.Now:yyyyMMdd_HHmm}.csv" };
        if (dlg.ShowDialog(this) != true) return;
        try { action(dlg.FileName); MessageBox.Show(this, "Exportación completada:\n" + dlg.FileName, "MKnETchecK"); }
        catch (Exception ex) { MessageBox.Show(this, "No se pudo exportar: " + ex.Message, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void OnClear(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"¿Borrar todo el historial de «{_vm.Name}»? Esta acción no se puede deshacer.", "MKnETchecK", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        App.Manager.Recorder.Forget(_vm.Id);
        await Task.Run(() => App.Manager.Store.ClearHistory(_vm.Id));
        await LoadAsync();
    }
}
