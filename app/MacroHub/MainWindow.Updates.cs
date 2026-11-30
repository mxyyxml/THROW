using System.Windows;
using System.Windows.Threading;

namespace MacroHub;

public partial class MainWindow
{
    UpdateInfo? _update;
    bool _updating;
    DispatcherTimer? _updateTimer;

    /// Checks at startup and every 6 hours (if enabled). A found update installs itself only at startup,
    /// before any macro runs; later it is offered instead.
    void StartUpdateChecks()
    {
        if (App.IsSmokeTest) return;   // CI must not depend on the network or replace itself
        if (_app.Bool("CheckForUpdates")) _ = CheckForUpdates(startup: true, manual: false);
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += (_, _) => { if (_app.Bool("CheckForUpdates")) _ = CheckForUpdates(startup: false, manual: false); };
        _updateTimer.Start();
    }

    async Task CheckForUpdates(bool startup, bool manual)
    {
        if (_updating) return;
        UpdateStatus.Text = "Checking for updates…";
        CheckUpdatesBtn.IsEnabled = false;
        try { _update = await Updater.Check(); }
        catch (Exception ex)
        {
            UpdateStatus.Text = "Couldn't check for updates: " + ex.Message;
            _log.Add(LogLevel.Warning, "Updates", "Couldn't check for updates: " + ex.Message);
            if (manual) Notify(LogLevel.Warning, "Update check failed", ex.Message, logIt: false);
            return;
        }
        finally { CheckUpdatesBtn.IsEnabled = true; }

        if (_update == null)
        {
            UpdateStatus.Text = $"You're on the latest version ({AppInfo.Build}).";
            if (manual) Notify(LogLevel.Success, "Up to date", $"MacroHub {AppInfo.Version} is the latest version.", logIt: false);
            return;
        }

        var v = _update.Version.Split('+')[0];
        UpdateStatus.Text = $"Version {_update.Version} is available (you have {AppInfo.Build}).";
        InstallUpdateBtn.Visibility = Visibility.Visible;
        SideUpdateBtn.Visibility = Visibility.Visible;
        SideUpdateText.Text = $"Update to {v}";
        _log.Add(LogLevel.Info, "Updates", $"Update available: {_update.Version}.");

        bool rolledBackFrom = _update.Version == _app.Str("SkipBuild");   // you went back from this one: only install if asked
        if (rolledBackFrom) UpdateStatus.Text += " You rolled back from this version, so it won't install by itself.";
        if (startup && _app.Bool("AutoInstallUpdates") && !App.NoAutoUpdate && !rolledBackFrom && _engine.State == RunState.Stopped)
            await InstallUpdate(confirm: false);
        else
            Notify(LogLevel.Info, "Update available", $"MacroHub {v} is ready to install (sidebar or About).", logIt: false);
    }

    async Task InstallUpdate(bool confirm)
    {
        if (_update == null || _updating) return;
        var v = _update.Version.Split('+')[0];
        if (_engine.State != RunState.Stopped)
        {
            var (c, _) = await Ask("Update MacroHub", $"A macro is running. Stop it and install {v}? MacroHub restarts in a few seconds.", new[] { "Stop and update", "Later" });
            if (c != "Stop and update") return;
            _engine.Stop();
        }
        else if (confirm)
        {
            var (c, _) = await Ask("Update MacroHub", $"Install version {v}? MacroHub restarts in a few seconds. Your settings and profiles are kept.", new[] { "Install", "Later" });
            if (c != "Install") return;
        }
        if (!await ConfirmLeaveSettings()) return;

        _updating = true;
        InstallUpdateBtn.IsEnabled = SideUpdateBtn.IsEnabled = CheckUpdatesBtn.IsEnabled = false;
        UpdateProgress.Visibility = Visibility.Visible;
        _log.Add(LogLevel.Info, "Updates", $"Downloading {_update.Version}…");
        try
        {
            await Updater.Install(_update, new Progress<double>(p =>
            {
                UpdateProgress.Value = p;
                SideUpdateText.Text = $"Downloading {p:P0}";
                UpdateStatus.Text = $"Downloading {v}… {p:P0}";
            }));
            _log.Add(LogLevel.Success, "Updates", $"Installing {_update.Version} and restarting.");
            await ExitApp(force: true);
        }
        catch (Exception ex)
        {
            UpdateStatus.Text = "Update failed: " + ex.Message;
            SideUpdateText.Text = $"Update to {v}";
            Notify(LogLevel.Error, "Update failed", ex.Message);
        }
        finally
        {
            _updating = false;
            InstallUpdateBtn.IsEnabled = SideUpdateBtn.IsEnabled = CheckUpdatesBtn.IsEnabled = true;
            UpdateProgress.Visibility = Visibility.Collapsed;
        }
    }

    void CheckUpdates_Click(object s, RoutedEventArgs e) => _ = CheckForUpdates(startup: false, manual: true);
    void InstallUpdate_Click(object s, RoutedEventArgs e) => _ = InstallUpdate(confirm: true);
}
