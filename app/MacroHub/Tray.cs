using System.Windows;
using WinForms = System.Windows.Forms;

namespace MacroHub;

/// System tray icon with a menu to restore the window, start/stop, pause/resume and exit.
sealed class Tray : IDisposable
{
    readonly WinForms.NotifyIcon _icon;
    readonly WinForms.ToolStripMenuItem _status, _startStop, _pause;

    public Tray(Action show, Action startStop, Action pause, Action exit)
    {
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/MacroHub.ico"))!.Stream;
        _status = new WinForms.ToolStripMenuItem("Idle") { Enabled = false };
        _startStop = new WinForms.ToolStripMenuItem("Start", null, (_, _) => startStop());
        _pause = new WinForms.ToolStripMenuItem("Pause", null, (_, _) => pause());
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(new WinForms.ToolStripMenuItem("Open MacroHub", null, (_, _) => show()));
        menu.Items.Add(_startStop);
        menu.Items.Add(_pause);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(new WinForms.ToolStripMenuItem("Exit", null, (_, _) => exit()));
        _icon = new WinForms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream),
            Text = "MacroHub",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => show();
    }

    public void Update(string status, bool hasMacro, RunState state)
    {
        _status.Text = status;
        _icon.Text = ("MacroHub — " + status).Length > 63 ? "MacroHub" : "MacroHub — " + status;   // tray tooltips max out at 63 chars
        _startStop.Enabled = hasMacro;
        _startStop.Text = state == RunState.Stopped ? "Start" : "Stop";
        _pause.Enabled = state != RunState.Stopped;
        _pause.Text = state == RunState.Paused ? "Resume" : "Pause";
    }

    public void Balloon(string title, string text, LogLevel level)
    {
        _icon.ShowBalloonTip(4000, title, text, level switch
        {
            LogLevel.Error => WinForms.ToolTipIcon.Error,
            LogLevel.Warning => WinForms.ToolTipIcon.Warning,
            _ => WinForms.ToolTipIcon.Info,
        });
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
