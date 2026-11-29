using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MacroHub;

public partial class MainWindow : Window
{
    // To add a game: write a class implementing IGameMacro in Macros\ and list it here.
    readonly IGameMacro[] _macros = { new Macros.ThrowFoodForAnimals() };

    readonly Engine _engine = new();
    HotkeyManager? _hotkeys;
    readonly List<int> _hubHotkeys = new(), _macroHotkeys = new();
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly List<Button> _modeButtons = new();
    readonly List<(SettingsStore Store, SettingDef Def, TextBox Box)> _fields = new();

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = "v" + Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        _engine.StateChanged += () => Ui(RefreshState);
        _engine.Message += m => Ui(() => LogText.Text = $"{DateTime.Now:HH:mm:ss}   {m}");
        _engine.CountChanged += () => Ui(RefreshStats);
        _clock.Tick += (_, _) => { if (_engine.State == RunState.Running) RefreshStats(); };
        Loaded += async (_, _) => await RunLoader();
    }

    void Ui(Action a) => Dispatcher.BeginInvoke(a);
    Brush B(string key) => (Brush)FindResource(key);
    bool InMacro => _engine.Macro != null && MacroView.Visibility == Visibility.Visible;

    void ShowView(FrameworkElement view)
    {
        foreach (var v in new FrameworkElement[] { LoaderView, LibraryView, MacroView, SettingsView })
            v.Visibility = v == view ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------ loader

    async Task RunLoader()
    {
        try
        {
            await LoadStep("Loading settings...", 20, () => _engine.Hub = new SettingsStore("hub", HubSettings.Defs));
            await LoadStep("Running self-test...", 40, SelfTest.Run);
            await LoadStep("Registering hotkeys...", 60, () =>
            {
                _engine.OwnWindow = new WindowInteropHelper(this).Handle;
                _hotkeys = new HotkeyManager(this);
                RegisterHubHotkeys();
            });
            await LoadStep($"Loading {_macros.Length} macro(s)...", 85, BuildLibrary);
            await LoadStep("Ready", 100, () => { });
            await Task.Delay(250);
            _clock.Start();
            ShowView(LibraryView);
        }
        catch (Exception ex)
        {
            LoaderText.Text = "Startup failed: " + ex.Message;
            LoaderText.Foreground = B("Warn");
        }
    }

    async Task LoadStep(string text, double pct, Action work)
    {
        LoaderText.Text = text;
        work();
        LoadBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            new DoubleAnimation(pct, TimeSpan.FromMilliseconds(170)));
        await Task.Delay(180);
    }

    // ------------------------------------------------------------ hotkeys

    void RegisterHubHotkeys()
    {
        foreach (var id in _hubHotkeys) _hotkeys!.Unregister(id);
        _hubHotkeys.Clear();
        var h = _engine.Hub;
        TryHotkey(_hubHotkeys, h.Str("StartStopKey"), ToggleRun);
        TryHotkey(_hubHotkeys, h.Str("PauseKey"), () => { if (InMacro) _engine.TogglePause(); });
        TryHotkey(_hubHotkeys, h.Str("ExitKey"), Quit);
    }

    void RegisterMacroHotkeys()
    {
        UnregisterMacroHotkeys();
        foreach (var c in _engine.Macro!.Calibrations)
            TryHotkey(_macroHotkeys, _engine.Cfg.Str(c.HotkeySetting), () => RunCalibration(c));
    }

    void UnregisterMacroHotkeys()
    {
        foreach (var id in _macroHotkeys) _hotkeys!.Unregister(id);
        _macroHotkeys.Clear();
    }

    void TryHotkey(List<int> into, string key, Action action)
    {
        try { into.Add(_hotkeys!.Register(key, action)); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Hotkey"); }
    }

    // ------------------------------------------------------------ library

    void BuildLibrary()
    {
        GameList.Children.Clear();
        foreach (var m in _macros)
        {
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = m.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = B("Txt") });
            body.Children.Add(new TextBlock { Text = m.Description, Foreground = B("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) });
            var open = new Button { Content = "Open  →", Style = (Style)FindResource("Flat"), Background = B("Accent") };
            open.Click += (_, _) => OpenMacro(m);
            body.Children.Add(open);
            GameList.Children.Add(new Border { Style = (Style)FindResource("CardBox"), Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14), Child = body });
        }
    }

    void OpenMacro(IGameMacro m)
    {
        if (_engine.State != RunState.Stopped) return;
        _engine.WaitForWorker();
        _engine.Macro = m;
        _engine.Cfg = new SettingsStore(m.Id, m.Settings);
        _engine.Mode = Math.Clamp(_engine.Cfg.Int("Mode"), 0, m.Modes.Length - 1);
        RegisterMacroHotkeys();
        GameTitle.Text = m.Name;
        BuildModeBar();
        RefreshSetup();
        RefreshState();
        RefreshStats();
        var h = _engine.Hub;
        HotkeyText.Text = $"{h.Str("StartStopKey")} start/stop   ·   {h.Str("PauseKey")} pause   ·   {h.Str("ExitKey")} close app\n"
            + string.Join("   ·   ", m.Calibrations.Select(c => $"{_engine.Cfg.Str(c.HotkeySetting)} calibrate {c.Label.ToLower()}"));
        LogText.Text = "Ready. " + m.ModeHelp[_engine.Mode];
        ShowView(MacroView);
    }

    void BackToLibrary()
    {
        _engine.Stop();
        UnregisterMacroHotkeys();
        _engine.Macro = null;
        ShowView(LibraryView);
    }

    // ------------------------------------------------------------ macro panel

    void BuildModeBar()
    {
        ModeBar.Children.Clear();
        _modeButtons.Clear();
        var modes = _engine.Macro!.Modes;
        for (int i = 0; i < modes.Length; i++)
        {
            int mode = i;
            var b = new Button
            {
                Content = modes[i], Style = (Style)FindResource("Flat"),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == modes.Length - 1 ? 0 : 4, 0),
            };
            b.Click += (_, _) => SetMode(mode);
            _modeButtons.Add(b);
            ModeBar.Children.Add(b);
        }
        RefreshModes();
    }

    void SetMode(int mode)
    {
        if (_engine.State != RunState.Stopped) { LogText.Text = "Stop the macro before changing mode."; return; }
        _engine.Mode = mode;
        _engine.Cfg.Set("Mode", mode.ToString());
        RefreshModes();
        RefreshSetup();
        LogText.Text = _engine.Macro!.ModeHelp[mode];
    }

    void RefreshModes()
    {
        for (int i = 0; i < _modeButtons.Count; i++)
            _modeButtons[i].Background = B(i == _engine.Mode ? "Accent" : "Card");
        CountLabel.Text = _engine.Macro!.CounterLabel(_engine.Mode).ToUpper();
    }

    void RefreshSetup()
    {
        SetupList.Children.Clear();
        foreach (var c in _engine.Macro!.Calibrations)
        {
            bool needed = c.ForMode < 0 || c.ForMode == _engine.Mode;
            bool done = _engine.Cfg.Str(c.SettingKey) != "";
            var text = done ? $"✓   {c.Label}" : $"✗   {c.Label}  —  hover it, press {_engine.Cfg.Str(c.HotkeySetting)}";
            if (!needed) text += "   (other mode)";
            SetupList.Children.Add(new Border
            {
                Style = (Style)FindResource("CardBox"), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = B(!needed ? "Muted" : done ? "Good" : "Warn") },
            });
        }
    }

    void RefreshState()
    {
        if (_engine.Macro == null) return;
        var s = _engine.State;
        StatusPill.Background = B(s == RunState.Running ? "Green" : s == RunState.Paused ? "Orange" : "Red");
        StatusText.Text = s.ToString().ToUpper();
        StartBtn.Content = (s == RunState.Stopped ? "▶   Start" : "■   Stop") + $"  ({_engine.Hub.Str("StartStopKey")})";
        StartBtn.Background = B(s == RunState.Stopped ? "Green" : "Red");
        PauseBtn.Content = (s == RunState.Paused ? "Resume" : "Pause") + $"  ({_engine.Hub.Str("PauseKey")})";
        PauseBtn.IsEnabled = s != RunState.Stopped;
        foreach (var b in _modeButtons) b.IsEnabled = s == RunState.Stopped;
    }

    void RefreshStats()
    {
        CountText.Text = _engine.Count.ToString();
        var t = _engine.StartedAt is { } start ? (_engine.StoppedAt ?? DateTime.Now) - start : TimeSpan.Zero;
        TimeText.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    void ToggleRun()
    {
        if (!InMacro) return;
        if (_engine.State == RunState.Stopped) _engine.Start();
        else _engine.Stop();
    }

    void RunCalibration(Calibration c)
    {
        if (!InMacro) return;
        if (_engine.State == RunState.Running) { LogText.Text = "Pause or stop before calibrating."; return; }
        c.Run(_engine);
        RefreshSetup();
    }

    // ------------------------------------------------------------ settings

    void OpenSettings()
    {
        if (_engine.State != RunState.Stopped) { LogText.Text = "Stop the macro before editing settings."; return; }
        _fields.Clear();
        SettingsList.Children.Clear();
        SettingsError.Text = "";
        AddSettings(_engine.Cfg, _engine.Macro!.Settings);
        AddSettings(_engine.Hub, HubSettings.Defs);
        ShowView(SettingsView);
    }

    void AddSettings(SettingsStore store, IEnumerable<SettingDef> defs)
    {
        string? group = null;
        foreach (var d in defs.Where(d => !d.Hidden))
        {
            if (d.Group != group)
            {
                group = d.Group;
                SettingsList.Children.Add(new TextBlock { Text = group.ToUpper(), Style = (Style)FindResource("Caption") });
            }
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(d.Kind == SettingKind.Path ? 130 : 96) });
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            label.Children.Add(new TextBlock { Text = d.Label, Foreground = B("Txt"), TextWrapping = TextWrapping.Wrap });
            if (d.Help != "")
                label.Children.Add(new TextBlock { Text = d.Help, Foreground = B("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap });
            var box = new TextBox { Text = store.Str(d.Key), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(box, 1);
            row.Children.Add(label);
            row.Children.Add(box);
            SettingsList.Children.Add(row);
            _fields.Add((store, d, box));
        }
    }

    void SaveSettings()
    {
        foreach (var (_, d, box) in _fields)
        {
            var err = SettingsStore.Validate(d, box.Text.Trim());
            if (err != null) { SettingsError.Text = $"{d.Label}: {err}"; box.Focus(); return; }
        }
        foreach (var (store, d, box) in _fields) store.SetNoSave(d.Key, box.Text.Trim());
        _engine.Cfg.Save();
        _engine.Hub.Save();
        RegisterHubHotkeys();
        OpenMacro(_engine.Macro!);
        LogText.Text = "Settings saved.";
    }

    // ------------------------------------------------------------ events

    void TitleBar_MouseDown(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) DragMove(); }
    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Close_Click(object s, RoutedEventArgs e) => Quit();
    void Back_Click(object s, RoutedEventArgs e) => BackToLibrary();
    void Start_Click(object s, RoutedEventArgs e) => ToggleRun();
    void Pause_Click(object s, RoutedEventArgs e) => _engine.TogglePause();
    void Settings_Click(object s, RoutedEventArgs e) => OpenSettings();
    void SettingsBack_Click(object s, RoutedEventArgs e) => ShowView(MacroView);
    void SaveSettings_Click(object s, RoutedEventArgs e) => SaveSettings();
    void ResetDefaults_Click(object s, RoutedEventArgs e) { foreach (var (_, d, box) in _fields) box.Text = d.Default; }

    void Quit()
    {
        _engine.Stop();
        Application.Current.Shutdown();
    }
}
