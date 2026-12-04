using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MKnETchecK.App.Services;

namespace MKnETchecK.App.Views;

/// <summary>Recuadro flotante independiente sobre el escritorio (una ventana por chequeador).</summary>
public partial class CheckerWidget : Window
{
    private readonly CheckerViewModel _vm;
    private readonly CheckerManager _manager;
    private readonly DispatcherTimer _saveTimer;
    private bool _closing, _placed;

    public CheckerWidget(CheckerViewModel vm, CheckerManager manager)
    {
        InitializeComponent();
        _vm = vm; _manager = manager; DataContext = vm;
        Topmost = manager.Settings.AlwaysOnTop;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveBounds(); };
        ContextMenuOpening += (_, _) => PauseItem.Header = _vm.Config.Enabled ? "Desactivar chequeador" : "Activar chequeador";
        // Mostrar el menú contextual también sobre la tarjeta.
        SourceInitialized += OnSourceInitialized;
        LocationChanged += (_, _) => ScheduleSave();
        SizeChanged += (_, _) => ScheduleSave();
        MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) OnEdit(this, new RoutedEventArgs()); };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        // Ventana "tool": no aparece en Alt+Tab ni en la barra de tareas.
        NativeMethods.SetExStyle(hwnd, (NativeMethods.GetExStyle(hwnd) | NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW);
        var c = _vm.Config;
        if (c.WinX is int x && c.WinY is int y && c.WinW is int w && c.WinH is int h)
        {
            var r = EnsureVisible(x, y, w, h);
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, r.x, r.y, r.w, r.h, NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }
        _placed = true;
    }

    /// <summary>Si el monitor donde estaba el recuadro ya no existe, lo trae al monitor principal (evita recuadros "perdidos").</summary>
    private static (int x, int y, int w, int h) EnsureVisible(int x, int y, int w, int h)
    {
        var rect = new System.Drawing.Rectangle(x, y, w, h);
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var i = System.Drawing.Rectangle.Intersect(s.WorkingArea, rect);
            if (i.Width >= 40 && i.Height >= 30) return (x, y, w, h);
        }
        var wa = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        return (wa.Right - w - 20, wa.Top + 20, w, h);
    }

    public (int x, int y, int w, int h)? GetBoundsPx()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var r)) return null;
        return (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    private void ScheduleSave() { if (!_placed || _closing) return; _saveTimer.Stop(); _saveTimer.Start(); }
    private void SaveBounds() { if (GetBoundsPx() is { } r) _manager.SaveWidgetBounds(_vm.Id, r); }

    public void ApplyGlobalWindowSettings() { Topmost = _manager.Settings.AlwaysOnTop; }
    public void PrepareClose() { _closing = true; _saveTimer.Stop(); }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1 && e.Source is not Thumb)
        { try { DragMove(); } catch { /* DragMove puede lanzar si el botón se suelta a medias */ } }
    }

    private void OnResizeDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        Height = Math.Max(MinHeight, Height + e.VerticalChange);
    }
    private void OnResizeCompleted(object sender, DragCompletedEventArgs e) => SaveBounds();

    protected override void OnClosing(CancelEventArgs e) { base.OnClosing(e); _saveTimer.Stop(); }

    // ---- Menú contextual
    private void OnCheckNow(object s, RoutedEventArgs e) => _manager.CheckNow(_vm);
    private void OnToggleEnabled(object s, RoutedEventArgs e) => _manager.SetEnabled(_vm, !_vm.Config.Enabled);
    private void OnEdit(object s, RoutedEventArgs e) => WindowFactory.EditChecker(_vm);
    private void OnHistory(object s, RoutedEventArgs e) => WindowFactory.ShowHistory(_vm);
    private void OnDuplicate(object s, RoutedEventArgs e) => _manager.Duplicate(_vm);
    private void OnHide(object s, RoutedEventArgs e) => _manager.SetWidgetVisible(_vm, false);
    private void OnOpenMain(object s, RoutedEventArgs e) => ((App)System.Windows.Application.Current).ShowMainWindow();
    private void OnDelete(object s, RoutedEventArgs e) => WindowFactory.DeleteChecker(_vm);
}
