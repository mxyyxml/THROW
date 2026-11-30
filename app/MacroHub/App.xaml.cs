using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MacroHub;

public partial class App : Application
{
    Mutex? _single;
    EventWaitHandle? _showSignal;
    ActivityLog? _log;
    bool _smoke;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--selftest"))
        {
            try
            {
                SelfTest.Run();
                if (MacroCatalog.Load().Any(m => m.Error != null)) throw new InvalidOperationException("A macro failed to load.");
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        _smoke = e.Args.Contains("--smoketest");
        IsSmokeTest = _smoke;
        NoAutoUpdate = e.Args.Contains("--no-auto-update");
        int rb = Array.IndexOf(e.Args, "--rolled-back");
        RolledBackFrom = rb >= 0 && rb + 1 < e.Args.Length ? e.Args[rb + 1] : null;

        // started by the updater: let the old version exit (and free the single-instance lock) first
        int u = Array.IndexOf(e.Args, "--after-update");
        bool updated = u >= 0 && u + 1 < e.Args.Length && int.TryParse(e.Args[u + 1], out var oldPid) && WaitForExit(oldPid);

        // one MacroHub at a time; starting it again brings the running one to the front
        _single = new Mutex(true, _smoke ? "MacroHub.Smoke" : "MacroHub.SingleInstance", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, _smoke ? "MacroHub.Smoke.Show" : "MacroHub.Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }
        Native.timeBeginPeriod(1);   // 1 ms sleeps, for tight meter timing
        HookErrors();

        var splash = new SplashWindow();
        try
        {
            splash.Show();
            await splash.Step("Loading settings…", 15);
            var app = AppSettings.Load();
            Theme.Apply(app);
            _log = new ActivityLog(Dispatcher) { ToFile = app.Bool("LogToFile") && !_smoke };
            Updater.CleanupOld();
            ActivityLog.PruneOldFiles(Paths.Logs, TimeSpan.FromDays(14));
            if (RolledBackFrom != null) app.Set("SkipBuild", RolledBackFrom);
            if (!_smoke && app.Str("LastBuild") != AppInfo.Build)
            {
                Native.RefreshShellIcons();   // otherwise Explorer keeps showing the old icon for the same exe path
                app.Set("LastBuild", AppInfo.Build);
            }

            await splash.Step("Checking components…", 40);
            try { SelfTest.Run(); }
            catch (Exception ex) { _log.Add(LogLevel.Error, "MacroHub", ex.Message); }

            await splash.Step("Loading macros…", 65);
            var macros = MacroCatalog.Load();
            foreach (var m in macros.Where(m => m.Error != null)) _log.Add(LogLevel.Error, m.Name, "Failed to load: " + m.Error);

            await splash.Step("Opening…", 90);
            var main = new MainWindow(app, _log, macros);
            MainWindow = main;
            new WindowInteropHelper(main).EnsureHandle();   // hotkeys and tray work even when starting hidden
            if (_smoke || !app.Bool("StartMinimized")) main.Show();
            splash.Close();
            ListenForSecondInstance(main);
            if (updated) main.Notify(LogLevel.Success, "Updated", $"MacroHub was updated to {AppInfo.Version}.");
            if (_smoke) await RunSmokeTest(main);
        }
        catch (Exception ex)
        {
            splash.Close();
            WriteCrash(ex);
            if (!_smoke) MessageBox.Show("MacroHub couldn't start:\n\n" + ex.Message, "MacroHub", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public static bool IsSmokeTest { get; private set; }
    public static bool NoAutoUpdate { get; private set; }
    static string? RolledBackFrom;

    static bool WaitForExit(int pid)
    {
        try { System.Diagnostics.Process.GetProcessById(pid).WaitForExit(15000); }
        catch (ArgumentException) { /* already gone */ }
        return true;
    }

    void ListenForSecondInstance(MainWindow main)
    {
        var t = new Thread(() =>
        {
            while (_showSignal!.WaitOne())
                Dispatcher.BeginInvoke(() => main.BringToFront());
        }) { IsBackground = true, Name = "single-instance" };
        t.Start();
    }

    /// CI: opens every page and a macro, then exits. Any unhandled error exits with code 2.
    async Task RunSmokeTest(MainWindow main)
    {
        try
        {
            await main.RunSmokeTest();
            Shutdown(0);
        }
        catch (Exception ex)
        {
            WriteCrash(ex);
            Shutdown(3);
        }
    }

    void HookErrors()
    {
        DispatcherUnhandledException += (_, a) =>
        {
            Report(a.Exception);
            a.Handled = true;
            if (_smoke) Shutdown(2);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => WriteCrash(a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            _log?.Add(LogLevel.Error, "MacroHub", a.Exception.GetBaseException().Message);
            a.SetObserved();
        };
    }

    void Report(Exception ex)
    {
        WriteCrash(ex);
        _log?.Add(LogLevel.Error, "MacroHub", $"{ex.GetType().Name}: {ex.Message}");
        if (MainWindow is MainWindow main && main.IsVisible)
            main.Notify(LogLevel.Error, "Unexpected error", ex.Message + " (details in the log folder)", logIt: false);
        else if (!_smoke)
            MessageBox.Show(ex.Message, "MacroHub error", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    static void WriteCrash(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(Paths.Logs);
            File.WriteAllText(System.IO.Path.Combine(Paths.Logs, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt"), $"MacroHub {AppInfo.Build}\n\n{ex}");
        }
        catch { /* nothing else we can do */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Native.timeEndPeriod(1);
        base.OnExit(e);
    }
}
