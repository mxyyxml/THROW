using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MacroHub;

public partial class MainWindow
{
    ProfileManager? _profiles;
    string _profileName = "Default";
    (IGameMacro, int)? _dashBuiltFor;
    readonly List<(Picker Picker, List<RadioButton> Buttons)> _pickerButtons = new();
    bool _suppressProfileEvents;

    void RefreshDashboard()
    {
        var m = _engine.Macro;
        DashEmpty.Visibility = m == null ? Visibility.Visible : Visibility.Collapsed;
        DashContent.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible;
        if (m == null) return;
        if (_dashBuiltFor != (m, _engine.Mode))
        {
            DashIcon.Content = Monogram(m.Name, 40);
            DashTitle.Text = m.Name;
            DashGame.Text = m.Game;
            BuildModeBar();
            BuildSetup();
            _dashBuiltFor = (m, _engine.Mode);
        }
        FillProfileCombo(DashProfileCombo);
        RefreshStatusCard();
        RefreshLive();
        RefreshRecent();
    }

    void FillProfileCombo(ComboBox combo)
    {
        if (_profiles == null) return;
        _suppressProfileEvents = true;
        combo.Items.Clear();
        foreach (var n in _profiles.Names) combo.Items.Add(n);
        combo.SelectedItem = _profileName;
        combo.IsEnabled = _engine.State == RunState.Stopped;
        _suppressProfileEvents = false;
    }

    async void DashProfile_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_suppressProfileEvents || DashProfileCombo.SelectedItem is not string name || name == _profileName) return;
        await SwitchProfile(name);
    }

    async Task SwitchProfile(string name)
    {
        if (_engine.State != RunState.Stopped) { Notify(LogLevel.Warning, "Macro running", "Stop the macro before switching profiles."); return; }
        if (_page == SettingsPage && MacroSettingsDirty())
        {
            var (c, _) = await Ask("Unsaved changes", "Switching profiles discards your unsaved changes.", new[] { "Discard and switch", "Cancel" });
            if (c != "Discard and switch") { FillProfileCombo(ProfileCombo); FillProfileCombo(DashProfileCombo); return; }
        }
        _engine.Cfg = _profiles!.Open(name);
        _profileName = name;
        _app.Set("Profile." + _engine.Macro!.Id, name);
        _engine.Mode = Math.Clamp(_engine.Cfg.Int("Mode"), 0, _engine.Macro.Modes.Length - 1);
        RegisterHotkeys();
        _dashBuiltFor = null;
        _log.Add(LogLevel.Info, _engine.Macro.Name, $"Switched to profile '{name}'.");
        if (_page == DashboardPage) RefreshDashboard();
        if (_page == SettingsPage) BuildMacroSettings();
    }

    // ------------------------------------------------------------ status + controls

    void RefreshStatusCard()
    {
        var m = _engine.Macro;
        if (m == null) return;
        var s = _engine.State;
        bool stopped = s == RunState.Stopped;
        // one word for what's happening, one muted colour per state; the pulse only while it's actually acting
        var (status, dot) = Capturing ? ("Calibrating", "Accent")
            : s == RunState.Running && _engine.WaitingForFocus ? ("Waiting for Roblox", "Orange")
            : s == RunState.Running ? ("Running", "Green")
            : s == RunState.Paused ? ("Paused", "Orange")
            : _engine.LastError != null ? ("Stopped after an error", "Bad")
            : ("Stopped", "Muted");
        StatusText.Text = status;
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, dot);
        StatusDot.ToolTip = status == "Stopped after an error" ? _engine.LastError : null;
        Theme.Pulse(StatusDot, s == RunState.Running && !_engine.WaitingForFocus);
        // no accidental starts: Start only works once setup is complete (the reason shows on hover)
        var blocked = stopped ? m.CanStart(_engine, _engine.Mode) : null;
        StartBtn.IsEnabled = blocked == null;
        StartBtn.ToolTip = blocked;
        StartIcon.Text = stopped ? "" : "";
        StartText.Text = stopped ? "Start" : "Stop";
        StartBtn.Style = S(stopped ? "BtnPrimary" : "BtnDanger");
        PauseBtn.IsEnabled = !stopped;
        PauseIcon.Text = s == RunState.Paused ? "" : "";
        PauseText.Text = s == RunState.Paused ? "Resume" : "Pause";
        RestartBtn.IsEnabled = !stopped;
        foreach (var rb in ModeBarButtons()) rb.IsEnabled = stopped;
        DashProfileCombo.IsEnabled = stopped;
        HotkeyHint.Text = $"{_app.Str("StartStopKey")} start / stop    {_app.Str("PauseKey")} pause    {_app.Str("EmergencyKey")} emergency stop";
        RefreshSessionLine();
    }

    void RefreshSessionLine()
    {
        var m = _engine.Macro!;
        var t = _engine.StartedAt is { } start ? (_engine.StoppedAt ?? DateTime.Now) - start : TimeSpan.Zero;
        var time = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        StatusSub.Text = $"{m.Modes[_engine.Mode]} mode  ·  {time}";
    }

    IEnumerable<RadioButton> ModeBarButtons() =>
        ModeBar.Children.OfType<Border>().SelectMany(b => ((StackPanel)b.Child).Children.OfType<RadioButton>());

    void BuildModeBar()
    {
        ModeBar.Children.Clear();
        var m = _engine.Macro!;
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < m.Modes.Length; i++)
        {
            int mode = i;
            var rb = new RadioButton { Content = m.Modes[i], Style = S("Segment"), GroupName = "mode", IsChecked = i == _engine.Mode };
            rb.Checked += (_, _) => SetMode(mode);
            seg.Children.Add(rb);
        }
        var holder = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(3), Child = seg };
        holder.SetResourceReference(Border.BackgroundProperty, "Bg");
        ModeBar.Children.Add(holder);
    }

    void SetMode(int mode)
    {
        if (_engine.Mode == mode) return;
        if (_engine.State != RunState.Stopped) { BuildModeBar(); return; }
        _engine.Mode = mode;
        _engine.Cfg.Set("Mode", mode.ToString());
        _dashBuiltFor = null;
        RefreshDashboard();
    }

    // ------------------------------------------------------------ setup (pickers + calibration)

    void BuildSetup()
    {
        var m = _engine.Macro!;
        var c = _engine.Cfg;
        PickerPanel.Children.Clear();
        _pickerButtons.Clear();
        foreach (var p in m.Pickers.Where(p => p.ForModes.Length == 0 || p.ForModes.Contains(_engine.Mode)))
        {
            var label = new TextBlock { Text = p.Label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), ToolTip = p.Help };
            PickerPanel.Children.Add(label);
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            var buttons = new List<RadioButton>();
            for (int i = 0; i < p.Options.Length; i++)
            {
                int value = i;
                var rb = new RadioButton { Content = p.Options[i], Style = S("Segment"), GroupName = "pick" + p.SettingKey, IsChecked = c.Int(p.SettingKey) == i, ToolTip = p.Help };
                rb.Checked += (_, _) =>
                {
                    if (_engine.Cfg.Int(p.SettingKey) == value) return;
                    _engine.Cfg.Set(p.SettingKey, value.ToString());
                    BuildCalibrations();
                    RefreshLive();
                };
                seg.Children.Add(rb);
                buttons.Add(rb);
            }
            var holder = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(3), Child = seg, HorizontalAlignment = HorizontalAlignment.Left };
            holder.SetResourceReference(Border.BackgroundProperty, "Bg");
            PickerPanel.Children.Add(holder);
            if (p.Help != "") PickerPanel.Children.Add(new TextBlock { Text = p.Help, Style = S("MutedText"), FontSize = 12, Margin = new Thickness(0, 6, 0, 4) });
            _pickerButtons.Add((p, buttons));
        }
        BuildCalibrations();
    }

    void BuildCalibrations()
    {
        var m = _engine.Macro!;
        var c = _engine.Cfg;
        CalibList.Children.Clear();
        var relevant = m.Calibrations.Where(k => k.ForModes.Length == 0 || k.ForModes.Contains(_engine.Mode)).ToList();
        int required = relevant.Count(k => !k.Optional), done = relevant.Count(k => !k.Optional && k.IsDone(c));
        SetupProgress.Value = required == 0 ? 1 : (double)done / required;
        SetupProgressText.Text = done == required ? "Ready" : $"{done} of {required}";

        // onboarding: show only the first required step that isn't done, with its full instructions
        _nextStep = relevant.FirstOrDefault(k => !k.Optional && !k.IsDone(c));
        NextStep.Visibility = _nextStep == null ? Visibility.Collapsed : Visibility.Visible;
        if (_nextStep != null)
        {
            NextStepTitle.Text = "Next step: " + _nextStep.Label;
            NextStepText.Text = _nextStep.Instructions;
            NextStepBtn.Content = _nextStep.Kind == CalibrationKind.Toggle ? (_nextStep.IsActive?.Invoke() == true ? "Stop recording" : "Record") : "Calibrate";
        }

        // the list: one compact line per step, instructions on hover
        foreach (var k in relevant)
        {
            bool isDone = k.IsDone(c), active = k.IsActive?.Invoke() == true;
            var hotkey = k.HotkeySetting != "" ? c.Str(k.HotkeySetting) : "";
            var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock { Text = active ? "" : isDone ? "" : "", Style = S("Icon"), FontSize = 12, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) };
            icon.SetResourceReference(TextBlock.ForegroundProperty, active ? "Red" : isDone ? "Good" : k.Optional ? "Muted" : "Warn");
            row.Children.Add(icon);

            // name, then the how-to in plain words right under it (not hidden in a tooltip)
            var label = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var name = new TextBlock { Text = k.Label, TextWrapping = TextWrapping.Wrap };
            if (k.Optional && !isDone) name.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            label.Children.Add(name);
            if (!isDone && k != _nextStep)   // the next step's how-to is already in the box above; done steps need none
            label.Children.Add(new TextBlock
            {
                Text = k.Instructions + (k.Kind == CalibrationKind.Toggle
                        ? $" Click Record, walk it, press {CaptureKey} to finish."
                        : $" Click Calibrate, hover it in the game, press {CaptureKey}.")
                    + (hotkey != "" ? $" Shortcut: just hover and press {hotkey}." : ""),
                Style = S("MutedText"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
            });
            Grid.SetColumn(label, 1);
            row.Children.Add(label);

            string btnText = k.Kind == CalibrationKind.Toggle ? (active ? "Stop" : isDone ? "Re-record" : "Record") : (isDone ? "Redo" : "Calibrate");
            var btn = new Button { Content = btnText, Style = S(active ? "BtnDanger" : "BtnGhost"), Height = 28, Padding = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            if (!active) btn.SetResourceReference(Button.ForegroundProperty, isDone ? "Muted" : "Accent");
            btn.Click += (_, _) => RunCalibration(k, fromHotkey: false);
            Grid.SetColumn(btn, 2);
            row.Children.Add(btn);
            CalibList.Children.Add(row);
        }
    }

    Calibration? _nextStep;

    void NextStep_Click(object s, RoutedEventArgs e) { if (_nextStep != null) RunCalibration(_nextStep, fromHotkey: false); }

    // ---- capture key: Calibrate arms a step, the capture key (default F12) captures it under the mouse, no time limit
    Calibration? _armed;
    CountdownOverlay? _armedOverlay;

    string CaptureKey => _app.Str("StartStopKey");

    bool Capturing => _armed != null || _engine.Macro?.Calibrations.Any(c => c.IsActive?.Invoke() == true) == true;

    void Arm(Calibration k)
    {
        Disarm();
        _armed = k;
        _armedOverlay = CountdownOverlay.Waiting(k.Label, k.Instructions, CaptureKey, Disarm);
        RefreshStatusCard();
    }

    void Disarm()
    {
        _armedOverlay?.Close();
        _armedOverlay = null;
        _armed = null;
        if (_engine.Macro != null) RefreshStatusCard();
    }

    /// The capture key: captures the armed step, or stops a route recording.
    void OnCaptureKey()
    {
        if (_engine.Macro == null) return;
        if (_armed is { } k) { Disarm(); RunCalibration(k, fromHotkey: true); return; }
        if (_engine.Macro.Calibrations.FirstOrDefault(c => c.IsActive?.Invoke() == true) is { } rec) { RunCalibration(rec, fromHotkey: true); return; }
        Notify(LogLevel.Info, "Nothing to capture", "Click Calibrate on a setup step first, then hover it and press " + CaptureKey + ".", logIt: false);
    }

    /// Runs a setup step. From the dashboard a capture is armed and waits for the capture key;
    /// from a hotkey it captures right away.
    void RunCalibration(Calibration k, bool fromHotkey)
    {
        if (_engine.Macro == null) return;
        if (_engine.State == RunState.Running) { Notify(LogLevel.Warning, "Macro running", "Pause or stop the macro before calibrating."); return; }
        try
        {
            if (k.Kind == CalibrationKind.Toggle)
            {
                bool wasActive = k.IsActive?.Invoke() == true;
                k.Run(_engine);
                if (!wasActive && k.IsActive?.Invoke() == true) ShowRecordingOverlay(k);
                else CloseRecordingOverlay(save: false);
            }
            else
            {
                if (!fromHotkey) { Arm(k); return; }
                k.Run(_engine);
                Notify(LogLevel.Success, "Calibrated", k.Label + " saved.", logIt: false);
            }
        }
        catch (Exception ex)
        {
            Notify(LogLevel.Error, "Calibration failed", ex.Message);
        }
        BuildCalibrations();
        RefreshLive();
    }

    CountdownOverlay? _recordingOverlay;

    void ShowRecordingOverlay(Calibration k)
    {
        CloseRecordingOverlay(save: false);
        var key = k.HotkeySetting != "" ? _engine.Cfg.Str(k.HotkeySetting) : "";
        _recordingOverlay = CountdownOverlay.Recording(k.Label,
            $"Walk the route in Roblox, then press {CaptureKey}{(key != "" ? $" (or {key})" : "")} or click Stop.",
            () => RunCalibration(k, fromHotkey: true));
    }

    void CloseRecordingOverlay(bool save)
    {
        Disarm();
        _recordingOverlay?.Close();
        _recordingOverlay = null;
    }

    // ------------------------------------------------------------ live values (1 s tick while visible)

    void RefreshLive()
    {
        var m = _engine.Macro;
        if (m == null) return;
        RefreshSessionLine();

        StatsPanel.Children.Clear();
        // a dense label/value list with dividers; a thin bar under values that have progress
        bool first = true;
        foreach (var st in m.Stats(_engine.Mode))
        {
            if (!first) StatsPanel.Children.Add(new Border { Style = S("Divider") });
            first = false;
            var row = new StackPanel { Margin = new Thickness(0, 7, 0, 7), ToolTip = st.Hint == "" ? null : st.Hint };
            var line = new DockPanel();
            var value = new TextBlock { Text = st.Value, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(value, Dock.Right);
            line.Children.Add(value);
            line.Children.Add(new TextBlock { Text = st.Label, Style = S("MutedText") });
            row.Children.Add(line);
            if (st.Progress is { } progress)
                row.Children.Add(new ProgressBar { Height = 3, Maximum = 1, Value = Math.Clamp(progress, 0, 1), Margin = new Thickness(0, 6, 0, 0) });
            StatsPanel.Children.Add(row);
        }

        SummaryList.Children.Clear();
        foreach (var st in m.Summary(_engine.Cfg, _engine.Mode))
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var v = new TextBlock { Text = st.Value, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, MaxWidth = 200 };
            DockPanel.SetDock(v, Dock.Right);
            row.Children.Add(v);
            row.Children.Add(new TextBlock { Text = st.Label, Style = S("MutedText") });
            SummaryList.Children.Add(row);
        }

        // keep pickers in sync (auto spawn detection can change the spawn while running)
        foreach (var (p, buttons) in _pickerButtons)
        {
            int v = _engine.Cfg.Int(p.SettingKey);
            if (v >= 0 && v < buttons.Count && buttons[v].IsChecked != true) buttons[v].IsChecked = true;
            foreach (var b in buttons) b.IsEnabled = _engine.State == RunState.Stopped;
        }

        DrawChart();
    }

    void RefreshRecent()
    {
        var m = _engine.Macro;
        if (m == null) return;
        RecentList.Children.Clear();
        var items = _log.Entries.Where(e => e.Source == m.Name).TakeLast(6).Reverse().ToList();
        if (items.Count == 0)
        {
            RecentList.Children.Add(new TextBlock { Text = "Nothing yet.", Style = S("MutedText") });
            return;
        }
        foreach (var e in items)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var time = new TextBlock { Text = e.TimeText, Style = S("MutedText"), FontFamily = new FontFamily("Consolas"), Width = 70 };
            DockPanel.SetDock(time, Dock.Left);
            row.Children.Add(time);
            var msg = new TextBlock { Text = e.Message, TextWrapping = TextWrapping.Wrap };
            msg.SetResourceReference(TextBlock.ForegroundProperty, e.Level switch { LogLevel.Warning => "Warn", LogLevel.Error => "Bad", LogLevel.Success => "Good", _ => "Txt" });
            row.Children.Add(msg);
            RecentList.Children.Add(row);
        }
    }

    void Chart_SizeChanged(object s, SizeChangedEventArgs e) => DrawChart();

    /// Sparkline of a real tracked series (e.g. seconds per throw).
    void DrawChart()
    {
        var m = _engine.Macro;
        ChartCanvas.Children.Clear();
        if (m == null) return;
        var (label, values) = m.Series(_engine.Mode);
        ChartTitle.Text = label;
        ChartTitle.Visibility = ChartBox.Visibility = values.Length < 2 ? Visibility.Collapsed : Visibility.Visible;   // no empty chart
        ChartEmpty.Visibility = Visibility.Collapsed;
        double w = ChartCanvas.ActualWidth, h = ChartCanvas.ActualHeight;
        if (values.Length < 2 || w <= 0 || h <= 0) return;

        double min = values.Min(), max = values.Max();
        if (max - min < 0.001) { max += 0.5; min -= 0.5; }
        var pts = new PointCollection();
        for (int i = 0; i < values.Length; i++)
            pts.Add(new Point(i * w / (values.Length - 1), h - 6 - (values[i] - min) / (max - min) * (h - 18)));

        var area = new PointCollection(pts) { new Point(w, h), new Point(0, h) };
        var accent = ((SolidColorBrush)B("Accent")).Color;
        ChartCanvas.Children.Add(new Polygon
        {
            Points = area,
            Fill = new LinearGradientBrush(Color.FromArgb(90, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B), 90),
        });
        var line = new Polyline { Points = pts, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        line.SetResourceReference(Shape.StrokeProperty, "Accent");
        ChartCanvas.Children.Add(line);
        var avg = new TextBlock { Text = $"avg {values.Average():0.0} s · last {values[^1]:0.0} s", Style = S("MutedText"), FontSize = 11 };
        Canvas.SetRight(avg, 0);
        Canvas.SetTop(avg, 0);
        ChartCanvas.Children.Add(avg);
    }
}
