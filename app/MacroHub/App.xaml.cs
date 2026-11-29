using System.Windows;

namespace MacroHub;

public partial class App : Application
{
    Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--selftest"))
        {
            try { SelfTest.Run(); Shutdown(0); }
            catch { Shutdown(1); }
            return;
        }
        _single = new Mutex(true, "MacroHub.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Macro Hub is already running.", "Macro Hub");
            Shutdown();
            return;
        }
        Native.timeBeginPeriod(1);   // 1 ms sleeps, for tight meter timing
        DispatcherUnhandledException += (_, a) =>
        {
            MessageBox.Show(a.Exception.Message, "Macro Hub error");
            a.Handled = true;
        };
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Native.timeEndPeriod(1);
        base.OnExit(e);
    }
}
