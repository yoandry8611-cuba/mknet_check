using System.Windows;
using MKnETchecK.App.Services;
using MKnETchecK.App.Views;
using MKnETchecK.Data;

namespace MKnETchecK.App;

public partial class App : System.Windows.Application
{
    public static CheckerManager Manager { get; private set; } = null!;

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private TrayService? _tray;
    private MainWindow? _main;
    private bool _exiting;

    public bool IsExiting => _exiting;
    public Window? MainWindowIfVisible => _main is { IsVisible: true } ? _main : null;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ---- Una sola instancia: si ya hay una, la despierta y termina.
        _mutex = new Mutex(true, AppPaths.MutexName, out bool created);
        if (!created)
        {
            try { using var ev = EventWaitHandle.OpenExisting(AppPaths.ShowEventName); ev.Set(); } catch { }
            _mutex.Dispose(); _mutex = null;
            Shutdown();
            return;
        }

        AppPaths.EnsureDirs();
        DispatcherUnhandledException += (_, a) => { Log.Write("UI: " + a.Exception); a.Handled = true; };   // un error de UI no debe tumbar la monitorización
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Write("Fatal: " + a.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Write("Task: " + a.Exception); a.SetObserved(); };

        bool autostart = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        DataStore store;
        try { store = new DataStore(AppPaths.DbFile); }
        catch (Exception ex)
        {
            Log.Write("DB: " + ex);
            MessageBox.Show("No se pudo abrir la base de datos local:\n" + ex.Message + "\n\nCarpeta: " + AppPaths.DataDir, "MKnETchecK", MessageBoxButton.OK, MessageBoxImage.Error);
            ExitApplication(); return;
        }
        try { store.RecoverOpenIntervals(); } catch (Exception ex) { Log.Write("Recover: " + ex.Message); }

        Manager = new CheckerManager(store, Dispatcher);
        Manager.Initialize();
        StartupService.RepairIfNeeded();
        _tray = new TrayService(this, Manager);
        _main = new MainWindow();

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppPaths.ShowEventName);
        var wake = new Thread(() =>
        {
            while (true)
            {
                try { _showEvent.WaitOne(); } catch { break; }
                if (_exiting) break;
                Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            }
        }) { IsBackground = true, Name = "MKnETchecK.Wake" };
        wake.Start();

        // Inicia minimizada en la bandeja. Excepción: la primera vez (sin chequeadores) se muestra la ventana para empezar.
        bool firstRun = Manager.Checkers.Count == 0;
        if (!Manager.Settings.StartMinimized || firstRun) ShowMainWindow();
        else if (!autostart) _tray.ShowInfo("MKnETchecK sigue activo", "Está en la bandeja del sistema. Haz clic en su ícono para abrir la ventana.");
    }

    public void ShowMainWindow()
    {
        if (_main == null || _exiting) return;
        if (!_main.IsVisible) _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        _main.Topmost = true; _main.Topmost = false;   // la trae al frente aunque haya otra ventana activa
        _main.Focus();
    }

    /// <summary>Única vía de salida definitiva (menú de la bandeja).</summary>
    public void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        try { _showEvent?.Set(); } catch { }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        try { _tray?.Dispose(); } catch { }
        try { Manager?.Shutdown(); } catch (Exception ex) { Log.Write("Shutdown: " + ex.Message); }
        try { _showEvent?.Dispose(); } catch { }
        try { _mutex?.ReleaseMutex(); _mutex?.Dispose(); } catch { }
        base.OnExit(e);
    }
}
