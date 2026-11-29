using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacroHub;

public sealed record LoadedMacro(IGameMacro? Macro, string Name, string? Error);

/// Shell: navigation, window chrome, engine wiring, global hotkeys, tray, toasts and dialogs.
/// Pages live in the MainWindow.*.cs partial files.
public partial class MainWindow : Window
{
    const string RepoUrl = "https://github.com/mxyyxml/THROW";

    readonly Engine _engine = new();
    readonly SettingsStore _app;
    readonly ActivityLog _log;
    readonly IReadOnlyList<LoadedMacro> _macros;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    HotkeyManager? _hotkeys;
    readonly List<int> _hotkeyIds = new();
    Tray? _tray;
    bool _exiting, _trayHintShown;
    FrameworkElement? _page;

    public MainWindow(SettingsStore app, ActivityLog log, IReadOnlyList<LoadedMacro> macros)
    {
        _app = app;
        _log = log;
        _macros = macros;
        _engine.Hub = app;
        InitializeComponent();

        var version = AppInfo.Version;
        SideVersion.Text = "v" + version;
        AboutVersion.Text = $"Version {version}";
        AboutBuild.Text = AppInfo.Build;
        AboutData.Text = Paths.Root;

        _engine.StateChanged += () => Ui(OnStateChanged);
        _engine.Logged += (level, msg) => _log.Add(level, _engine.Macro?.Name ?? "MacroHub", msg);
        _log.Added += OnLogAdded;
        _tick.Tick += (_, _) => OnTick();

        SourceInitialized += (_, _) => OnSourceInitialized();
        StateChanged += (_, _) => OnWindowStateChanged();
        IsVisibleChanged += (_, _) => UpdateTick();
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseDown += OnPreviewMouseDown;
    }

    void Ui(Action a) => Dispatcher.BeginInvoke(a);
    Brush B(string key) => (Brush)FindResource(key);
    Style S(string key) => (Style)FindResource(key);

    // ------------------------------------------------------------ startup

    void OnSourceInitialized()
    {
        _engine.OwnWindow = new WindowInteropHelper(this).Handle;
        _hotkeys = new HotkeyManager(this);
        RegisterHotkeys();
        _tray = new Tray(RestoreFromTray, ToggleRun, () => _engine.TogglePause(), () => _ = ExitApp());
        UpdateTray();
        InitPages();   // here rather than Loaded, so start-minimized still opens the last macro for the hotkeys
    }

    public void BringToFront() => RestoreFromTray();

    void InitPages()
    {
        BuildLibrary();
        BuildActivity();
        BuildAppSettings();
        var last = _macros.FirstOrDefault(m => m.Macro != null && m.Macro.Id == _app.Str("LastMacro"));
        if (_app.Bool("OpenLastMacro") && last?.Macro != null)
        {
            OpenMacro(last.Macro, navigate: false);
            NavDashboard.IsChecked = true;
        }
        else NavLibrary.IsChecked = true;
        OnStateChanged();
        _log.Add(LogLevel.Info, "MacroHub", $"MacroHub {AppInfo.Version} ready. {_macros.Count(m => m.Macro != null)} macro(s) loaded.");
        StartUpdateChecks();
    }

    // ------------------------------------------------------------ navigation

    bool _navGuard;

    async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_navGuard) return;
        var target = sender == NavLibrary ? LibraryPage
            : sender == NavDashboard ? DashboardPage
            : sender == NavSettings ? SettingsPage
            : sender == NavActivity ? ActivityPage
            : sender == NavSecurity ? SecurityPage
            : sender == NavApp ? (FrameworkElement)AppPage
            : AboutPage;
        if (_page == target) return;
        if (!await ConfirmLeaveSettings())
        {
            _navGuard = true;
            (_page == SettingsPage ? NavSettings : NavApp).IsChecked = true;
            _navGuard = false;
            return;
        }
        ShowPage(target);
    }

    void ShowPage(FrameworkElement page)
    {
        EndKeyCapture(null);
        foreach (var p in new FrameworkElement[] { LibraryPage, DashboardPage, SettingsPage, ActivityPage, SecurityPage, AppPage, AboutPage })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        _page = page;
        if (page == DashboardPage) RefreshDashboard();
        if (page == SettingsPage) BuildMacroSettings();
        if (page == AppPage) BuildAppSettings();
        if (page == LibraryPage) BuildLibrary();
        if (page == SecurityPage) _ = BuildSecurity();
        Theme.FadeIn(page);
        UpdateTick();
    }

    void Navigate(RadioButton nav) => nav.IsChecked = true;

    /// Asks before leaving a settings page with unsaved changes. True = OK to leave.
    async Task<bool> ConfirmLeaveSettings()
    {
        bool macroDirty = _page == SettingsPage && MacroSettingsDirty();
        bool appDirty = _page == AppPage && AppSettingsDirty();
        if (!macroDirty && !appDirty) return true;
        var (choice, _) = await Ask("Unsaved changes", "Save your changes before leaving this page?", new[] { "Save", "Discard", "Cancel" });
        if (choice == "Save") return macroDirty ? SaveMacroSettings() : SaveAppSettings();
        if (choice == "Discard")
        {
            if (macroDirty) RevertMacroSettings(); else RevertAppSettings();
            return true;
        }
        return false;
    }

    void GoLibrary_Click(object s, RoutedEventArgs e) => Navigate(NavLibrary);
    void ViewActivity_Click(object s, RoutedEventArgs e) => Navigate(NavActivity);
    void EditSettings_Click(object s, RoutedEventArgs e) => Navigate(NavSettings);

    // ------------------------------------------------------------ engine state

    RunState _lastState = RunState.Stopped;

    void OnStateChanged()
    {
        var s = _engine.State;
        if (s == RunState.Stopped && _lastState != RunState.Stopped && _engine.Macro is { } ran)
        {
            // session report: only numbers the macro actually measured
            var t = (_engine.StoppedAt ?? DateTime.Now) - (_engine.StartedAt ?? DateTime.Now);
            _log.Add(LogLevel.Info, ran.Name, $"Session report ({ran.Modes[_engine.Mode]}, {t:h\\:mm\\:ss}): "
                + string.Join(" · ", ran.Stats(_engine.Mode).Where(x => x.Value != "—").Select(x => $"{x.Label} {x.Value}")));
        }
        _lastState = s;
        string text = _engine.Macro == null ? "Idle" : Capturing ? $"Calibrating · {_engine.Macro.Name}" : s switch
        {
            RunState.Running => $"Running · {_engine.Macro.Name}",
            RunState.Paused => $"Paused · {_engine.Macro.Name}",
            _ => "Ready",
        };
        GlobalStatusText.Text = text;
        GlobalDot.Fill = B(Capturing ? "Accent" : s == RunState.Running ? "Green" : s == RunState.Paused ? "Orange" : "Muted");
        Theme.Pulse(GlobalDot, s == RunState.Running);


        if (_engine.Macro != null) RefreshStatusCard();
        UpdateTray();
        UpdateTick();
    }

    void UpdateTick()
    {
        bool need = _engine.State != RunState.Stopped || _page == DashboardPage;
        if (need && IsVisible) _tick.Start(); else _tick.Stop();   // no polling while idle and hidden
    }

    void OnTick()
    {
        if (_page == DashboardPage && _engine.Macro != null) { RefreshStatusCard(); RefreshLive(); }
    }

    void ToggleRun()
    {
        if (_engine.Macro == null) { Notify(LogLevel.Warning, "No macro open", "Open a macro from the Library first."); return; }
        if (_engine.State == RunState.Stopped)
        {
            if (_recordingOverlay != null) { Notify(LogLevel.Warning, "Recording", "Finish recording the route first."); return; }
            _engine.Start();
        }
        else _engine.Stop();
    }

    void Start_Click(object s, RoutedEventArgs e) => ToggleRun();
    void Pause_Click(object s, RoutedEventArgs e) => _engine.TogglePause();
    async void Restart_Click(object s, RoutedEventArgs e) => await _engine.Restart();
    void Emergency_Click(object s, RoutedEventArgs e) => EmergencyStop();

    void EmergencyStop()
    {
        _engine.EmergencyStop();
        CloseRecordingOverlay(save: false);
        Notify(LogLevel.Warning, "Emergency stop", "Everything stopped and all keys were released.");
    }

    // ------------------------------------------------------------ hotkeys

    void RegisterHotkeys()
    {
        if (_hotkeys == null) return;
        foreach (var id in _hotkeyIds) _hotkeys.Unregister(id);
        _hotkeyIds.Clear();
        TryHotkey(_app.Str("StartStopKey"), "Start / stop", () => { if (Capturing) OnCaptureKey(); else ToggleRun(); });   // F6 captures while calibrating
        TryHotkey(_app.Str("PauseKey"), "Pause", () => _engine.TogglePause());
        TryHotkey(_app.Str("EmergencyKey"), "Emergency stop", EmergencyStop);
        if (_app.Str("CaptureKey") != "") TryHotkey(_app.Str("CaptureKey"), "Capture", OnCaptureKey);
        if (_engine.Macro != null)
            foreach (var c in _engine.Macro.Calibrations)
                if (c.HotkeySetting != "" && _engine.Cfg.Str(c.HotkeySetting) != "")
                    TryHotkey(_engine.Cfg.Str(c.HotkeySetting), c.Label, () => RunCalibration(c, fromHotkey: true));
    }

    void TryHotkey(string key, string what, Action action)
    {
        try { _hotkeyIds.Add(_hotkeys!.Register(key, action)); }
        catch (Exception ex) { _log.Add(LogLevel.Error, "Hotkeys", $"{what} ({key}): {ex.Message}"); }
    }

    void SuspendHotkeys()
    {
        foreach (var id in _hotkeyIds) _hotkeys?.Unregister(id);
        _hotkeyIds.Clear();
    }

    // ------------------------------------------------------------ window chrome, tray, closing

    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    async void Close_Click(object s, RoutedEventArgs e) => await ExitApp();

    void OnWindowStateChanged()
    {
        RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);   // WindowChrome overhang
        MaxBtn.Content = WindowState == WindowState.Maximized ? "" : "";
        if (WindowState == WindowState.Minimized && _app.Bool("MinimizeToTray"))
        {
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray?.Balloon("MacroHub is still running", "Use the tray icon to open it, or to start, pause and stop.", LogLevel.Info);
            }
        }
        UpdateTick();
    }

    void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        UpdateTick();
    }

    void UpdateTray()
    {
        _tray?.Update(GlobalStatusText.Text, _engine.Macro != null, _engine.State);
    }

    async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exiting) return;
        e.Cancel = true;   // Alt+F4 etc. go through the same checks as the close button
        await ExitApp();
    }

    /// Exits after making sure no macro is left running and no settings are lost by accident.
    public async Task ExitApp(bool force = false)
    {
        if (_exiting) return;
        if (!force)
        {
            if (!IsVisible) RestoreFromTray();
            if (_engine.State != RunState.Stopped)
            {
                var (c, _) = await Ask("A macro is running", "Stop it and close MacroHub?", new[] { "Stop and close", "Cancel" });
                if (c != "Stop and close") return;
            }
            if (!await ConfirmLeaveSettings()) return;
        }
        _exiting = true;
        _engine.EmergencyStop();
        CloseRecordingOverlay(save: false);
        _engine.WaitForWorker();
        SuspendHotkeys();
        _tray?.Dispose();
        _log.Add(LogLevel.Info, "MacroHub", "Closed.");
        Application.Current.Shutdown();
    }

    // ------------------------------------------------------------ notifications

    readonly Dictionary<string, DateTime> _recentToasts = new();

    void OnLogAdded(LogEntry e)
    {
        if (_page == DashboardPage && _engine.Macro != null && e.Source == _engine.Macro.Name) RefreshRecent();
        if (_page == ActivityPage && LogListBox.Items.Count > 0) LogListBox.ScrollIntoView(LogListBox.Items[^1]);
        // toasts only for events that matter, never for every throw
        if (e.Level == LogLevel.Error || (e.Level == LogLevel.Success && e.Message.StartsWith("Started"))
            || (e.Level == LogLevel.Warning && (e.Message.StartsWith("Paused") || e.Message.StartsWith("Emergency"))))
            Notify(e.Level, e.Level == LogLevel.Error ? "Something went wrong" : e.Source, e.Message, logIt: false);
    }

    /// Shows a toast (or a tray notification while hidden). Identical messages within 8 s are dropped.
    public void Notify(LogLevel level, string title, string text, bool logIt = true)
    {
        if (logIt) _log.Add(level, "MacroHub", text);
        var key = title + "|" + text;
        if (_recentToasts.TryGetValue(key, out var t) && DateTime.Now - t < TimeSpan.FromSeconds(8)) return;
        _recentToasts[key] = DateTime.Now;

        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            if (_app.Bool("TrayNotifications")) _tray?.Balloon(title, text, level);
            return;
        }
        if (!_app.Bool("Toasts")) return;

        var (glyph, brush) = level switch
        {
            LogLevel.Success => ("", "Good"),
            LogLevel.Warning => ("", "Warn"),
            LogLevel.Error => ("", "Bad"),
            _ => ("", "Accent"),
        };
        var icon = new TextBlock { Text = glyph, Style = S("Icon"), Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = text, Style = S("MutedText"), Margin = new Thickness(0, 2, 0, 0) });
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(body);
        var toast = new Border { Style = S("CardBox"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 8, 0, 0), Child = row, Cursor = Cursors.Hand };
        toast.SetResourceReference(Border.BackgroundProperty, "Card2");
        toast.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.35 };
        toast.MouseLeftButtonUp += (_, _) => ToastHost.Children.Remove(toast);
        ToastHost.Children.Add(toast);
        while (ToastHost.Children.Count > 3) ToastHost.Children.RemoveAt(0);
        Theme.FadeIn(toast, 12, 220);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(level == LogLevel.Error ? 7 : 4) };
        timer.Tick += (_, _) => { timer.Stop(); ToastHost.Children.Remove(toast); };
        timer.Start();
    }

    // ------------------------------------------------------------ dialog

    TaskCompletionSource<string?>? _dialog;

    /// In-app dialog. Returns the clicked button (null on Esc) and the text input, if one was asked for.
    public async Task<(string? Button, string Input)> Ask(string title, string text, string[] buttons,
        string? input = null, Func<string, string?>? validate = null)
    {
        _dialog?.TrySetResult(null);
        var tcs = new TaskCompletionSource<string?>();
        _dialog = tcs;
        DialogTitle.Text = title;
        DialogText.Text = text;
        DialogError.Text = "";
        DialogInput.Visibility = input == null ? Visibility.Collapsed : Visibility.Visible;
        DialogInput.Text = input ?? "";
        DialogButtons.Children.Clear();
        for (int i = 0; i < buttons.Length; i++)
        {
            var label = buttons[i];
            bool primary = i == 0;
            var b = new Button { Content = label, Style = S(primary ? "BtnPrimary" : "Btn"), Margin = new Thickness(8, 0, 0, 0), MinWidth = 80 };
            b.Click += (_, _) =>
            {
                if (primary && input != null && validate?.Invoke(DialogInput.Text.Trim()) is { } err) { DialogError.Text = err; return; }
                tcs.TrySetResult(label);
            };
            DialogButtons.Children.Add(b);
        }
        DialogLayer.Visibility = Visibility.Visible;
        Theme.FadeIn(DialogCard, 10, 160);
        if (input != null) { DialogInput.Focus(); DialogInput.SelectAll(); }
        var result = await tcs.Task;
        DialogLayer.Visibility = Visibility.Collapsed;
        return (result, DialogInput.Text.Trim());
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capture != null) { OnCaptureKey(e); return; }
        if (DialogLayer.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape) { _dialog?.TrySetResult(null); e.Handled = true; }
            else if (e.Key == Key.Enter && DialogButtons.Children.Count > 0)
            {
                ((Button)DialogButtons.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                e.Handled = true;
            }
        }
    }

    // ------------------------------------------------------------ CI smoke test

    /// Clicks through every page, opens a macro, switches modes, edits a setting and exits.
    internal async Task RunSmokeTest()
    {
        async Task Visit(RadioButton nav, string? shot = null) { nav.IsChecked = true; await Task.Delay(350); if (shot != null) Snap(shot); }
        await Visit(NavLibrary, "1-library-empty");
        await Visit(NavDashboard, "2-dashboard-empty");
        foreach (var nav in new[] { NavSettings, NavActivity }) await Visit(nav);
        await Visit(NavApp, "8-app-settings");
        await Visit(NavAbout, "9-about");
        await Visit(NavSecurity, "10-security");
        var first = _macros.First(m => m.Macro != null).Macro!;
        OpenMacro(first, navigate: true);
        await Task.Delay(350);
        if (DashContent.Visibility != Visibility.Visible) throw new InvalidOperationException("Dashboard didn't open.");
        for (int i = 0; i < first.Modes.Length; i++) { SetMode(i); await Task.Delay(350); Snap($"3-dashboard-{first.Modes[i].ToLower()}"); }
        Arm(first.Calibrations[0]); await Task.Delay(350); Snap("4-dashboard-calibrating"); Disarm();
        var (w0, h0) = (Width, Height);
        Width = MinWidth; Height = MinHeight; await Task.Delay(400); Snap("11-dashboard-min-size");
        Width = 1600; Height = 1000; await Task.Delay(400); Snap("12-dashboard-large");
        Width = w0; Height = h0; await Task.Delay(200);
        await Visit(NavSettings, "5-macro-settings");
        await Visit(NavActivity, "6-activity");
        await Visit(NavLibrary, "7-library");
        ToggleRun();   // not calibrated: must refuse with a warning, not throw
        if (_engine.State != RunState.Stopped) throw new InvalidOperationException("Started without calibration.");
        await Visit(NavSettings);
        if (SettingsList.Children.Count == 0) throw new InvalidOperationException("Settings page is empty.");
        AdvancedToggle.IsChecked = true;
        await Task.Delay(100);
        _draft["BetweenThrowsDelay"] = "400";
        if (!SaveMacroSettings() || _engine.Cfg.Int("BetweenThrowsDelay") != 400) throw new InvalidOperationException("Saving settings failed.");
        await Visit(NavApp);
        if (AppSettingsList.Children.Count == 0) throw new InvalidOperationException("App settings page is empty.");
        Notify(LogLevel.Success, "Smoke test", "Toast works.");
        await Visit(NavLibrary);
        await ExitApp(force: true);
    }

    /// CI only (MACROHUB_SCREENS set): saves a PNG of the window so the real rendered UI can be reviewed.
    void Snap(string name)
    {
        var dir = Environment.GetEnvironmentVariable("MACROHUB_SCREENS");
        if (string.IsNullOrEmpty(dir)) return;
        System.IO.Directory.CreateDirectory(dir);
        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(ActualWidth * dpi.DpiScaleX), (int)(ActualHeight * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bmp.Render(this);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var f = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png"));
        png.Save(f);
    }

    // ------------------------------------------------------------ about

    void OpenRepo_Click(object s, RoutedEventArgs e) => OpenUrl(RepoUrl);
    void OpenReleases_Click(object s, RoutedEventArgs e) => OpenUrl(RepoUrl + "/releases/latest");
    void OpenLogs_Click(object s, RoutedEventArgs e) { System.IO.Directory.CreateDirectory(Paths.Logs); OpenUrl(Paths.Logs); }
    void OpenData_Click(object s, RoutedEventArgs e) => OpenUrl(Paths.Root);

    void OpenUrl(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Notify(LogLevel.Error, "Couldn't open", ex.Message); }
    }
}
