using System.Windows;
using MKnETchecK.App.Services;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Views;

/// <summary>Punto único para abrir ventanas secundarias (evita duplicados y centraliza los diálogos).</summary>
public static class WindowFactory
{
    private static readonly Dictionary<string, HistoryWindow> History = new();
    private static readonly Dictionary<string, CheckerEditWindow> Editing = new();
    private static SettingsWindow? _settings;

    private static Window? Anchor => ((App)System.Windows.Application.Current).MainWindowIfVisible;

    public static void NewChecker()
    {
        var cfg = App.Manager.NewDefaultConfig();
        var w = new CheckerEditWindow(Anchor, cfg, true);
        if (w.ShowDialog() == true && w.Result != null) App.Manager.Add(w.Result);
    }

    public static void EditChecker(CheckerViewModel vm)
    {
        if (Editing.TryGetValue(vm.Id, out var open)) { open.Activate(); return; }
        var w = new CheckerEditWindow(Anchor, vm.Config, false);
        Editing[vm.Id] = w;
        try { if (w.ShowDialog() == true && w.Result != null && App.Manager.Find(vm.Id) != null) App.Manager.Edit(vm, w.Result); }
        finally { Editing.Remove(vm.Id); }
    }

    public static void DeleteChecker(CheckerViewModel vm)
    {
        var r = MessageBox.Show(Anchor ?? Application.Current.MainWindow, $"¿Eliminar «{vm.Name}» y todo su historial?\nEsta acción no se puede deshacer.",
            "Eliminar chequeador", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r == MessageBoxResult.Yes) App.Manager.Remove(vm);
    }

    public static void ShowHistory(CheckerViewModel vm)
    {
        if (History.TryGetValue(vm.Id, out var w)) { if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal; w.Activate(); return; }
        w = new HistoryWindow(vm);
        var anchor = Anchor; if (anchor != null) w.Owner = anchor; else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        History[vm.Id] = w; w.Closed += (_, _) => History.Remove(vm.Id);
        w.Show();
    }

    public static void ShowSettings()
    {
        if (_settings != null) { _settings.Activate(); return; }
        _settings = new SettingsWindow(Anchor);
        try { _settings.ShowDialog(); } finally { _settings = null; }
    }
}
