using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MKnETchecK.App.Services;
using MKnETchecK.Core.Models;

namespace MKnETchecK.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = App.Manager;
        App.Manager.Checkers.CollectionChanged += (_, _) => UpdateEmpty();
        UpdateEmpty();
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };   // minimizar = a la bandeja (sin botón en la barra de tareas)
    }

    private void UpdateEmpty() => EmptyHint.Visibility = App.Manager.Checkers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnClosing(CancelEventArgs e)
    {
        var app = (App)System.Windows.Application.Current;
        if (app.IsExiting) { base.OnClosing(e); return; }
        switch (App.Manager.Settings.CloseBehavior)
        {
            case CloseBehavior.Exit: e.Cancel = true; app.ExitApplication(); return;
            case CloseBehavior.Ask:
                var r = MessageBox.Show(this, "¿Quieres salir de MKnETchecK?\n\nSí = Salir y detener la monitorización\nNo = Minimizar a la bandeja del sistema",
                    "MKnETchecK", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                e.Cancel = true;
                if (r == MessageBoxResult.Yes) app.ExitApplication(); else if (r == MessageBoxResult.No) Hide();
                return;
            default:
                e.Cancel = true; Hide(); return;   // la X NO cierra la aplicación
        }
    }

    private static CheckerViewModel? Vm(object sender) => (sender as FrameworkElement)?.DataContext as CheckerViewModel;

    private void OnNew(object s, RoutedEventArgs e) => WindowFactory.NewChecker();
    private void OnEdit(object s, RoutedEventArgs e) { if (Vm(s) is { } vm) WindowFactory.EditChecker(vm); }
    private void OnDuplicate(object s, RoutedEventArgs e) { if (Vm(s) is { } vm) App.Manager.Duplicate(vm); }
    private void OnToggleWidget(object s, RoutedEventArgs e)
    {
        if (Vm(s) is not { } vm) return;
        bool show = !(vm.Config.WidgetVisible && App.Manager.Settings.WidgetsVisible);
        if (show && !App.Manager.Settings.WidgetsVisible) App.Manager.SetWidgetsVisible(true);
        App.Manager.SetWidgetVisible(vm, show);
    }
    private void OnHistory(object s, RoutedEventArgs e) { if (Vm(s) is { } vm) WindowFactory.ShowHistory(vm); }
    private void OnDelete(object s, RoutedEventArgs e) { if (Vm(s) is { } vm) WindowFactory.DeleteChecker(vm); }
    private void OnRowDoubleClick(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindAncestor<Button>(d) == null && FindAncestor<CheckBox>(d) == null && Grid.SelectedItem is CheckerViewModel vm) WindowFactory.EditChecker(vm);
    }
    private static T? FindAncestor<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null) { if (d is T t) return t; d = System.Windows.Media.VisualTreeHelper.GetParent(d); }
        return null;
    }

    private void OnToggleWidgets(object s, RoutedEventArgs e) => App.Manager.ToggleWidgetsVisible();
    private void OnTogglePause(object s, RoutedEventArgs e) => App.Manager.SetGlobalPaused(!App.Manager.IsGloballyPaused);
    private void OnToggleMute(object s, RoutedEventArgs e) => App.Manager.SetMute(!App.Manager.GlobalMute);
    private void OnSettings(object s, RoutedEventArgs e) => WindowFactory.ShowSettings();
}
