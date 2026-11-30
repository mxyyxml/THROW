using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace MacroHub;

public partial class MainWindow
{
    // working copies of the values on the settings pages; saved only on Save
    Dictionary<string, string> _draft = new(), _appDraft = new();
    bool _building;

    // ------------------------------------------------------------ macro settings page

    void BuildMacroSettings()
    {
        var m = _engine.Macro;
        SettingsList.Children.Clear();
        SettingsError.Text = "";
        if (m == null)
        {
            SettingsSubtitle.Text = "Open a macro from the Library to edit its settings.";
            return;
        }
        SettingsSubtitle.Text = $"{m.Name} — settings are saved per profile.";
        if (_draft.Count == 0 || !MacroSettingsDirty()) _draft = _engine.Cfg.Snapshot();
        FillProfileCombo(ProfileCombo);
        FillPresets(m);
        RenderEditors(SettingsList, m.Settings, _draft, AdvancedToggle.IsChecked == true, UpdateDirty);
        UpdateDirty();
    }

    void FillPresets(IGameMacro m)
    {
        _building = true;
        PresetCombo.Items.Clear();
        PresetCombo.Items.Add("Apply a preset…");
        foreach (var p in m.Presets) PresetCombo.Items.Add(new ComboBoxItem { Content = p.Name, ToolTip = p.Description, Tag = p });
        PresetCombo.SelectedIndex = 0;
        PresetCombo.Visibility = m.Presets.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _building = false;
    }

    void Preset_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_building || PresetCombo.SelectedItem is not ComboBoxItem { Tag: Preset p }) return;
        foreach (var (k, v) in p.Values) _draft[k] = v;
        BuildMacroSettingsKeepDraft();
        Notify(LogLevel.Info, "Preset applied", $"'{p.Name}' filled in. Review and click Save.", logIt: false);
    }

    void BuildMacroSettingsKeepDraft()
    {
        RenderEditors(SettingsList, _engine.Macro!.Settings, _draft, AdvancedToggle.IsChecked == true, UpdateDirty);
        FillPresets(_engine.Macro!);
        UpdateDirty();
    }

    void Advanced_Changed(object s, RoutedEventArgs e) { if (_engine.Macro != null && _page == SettingsPage) BuildMacroSettingsKeepDraft(); }

    bool MacroSettingsDirty()
    {
        if (_engine.Macro == null || _draft.Count == 0) return false;
        var saved = _engine.Cfg.Snapshot();
        return _engine.Macro.Settings.Where(d => !d.Hidden).Any(d => _draft.GetValueOrDefault(d.Key, "") != saved.GetValueOrDefault(d.Key, ""));
    }

    void UpdateDirty() => DirtyText.Visibility = MacroSettingsDirty() ? Visibility.Visible : Visibility.Collapsed;

    bool SaveMacroSettings()
    {
        var m = _engine.Macro;
        if (m == null) return true;
        if (_engine.State != RunState.Stopped) { SettingsError.Text = "Stop the macro before saving settings."; return false; }
        foreach (var d in m.Settings.Where(d => !d.Hidden))
            if (SettingsStore.Validate(d, _draft.GetValueOrDefault(d.Key, "")) is { } err)
            {
                SettingsError.Text = $"{d.Label}: {err}";
                if (d.Advanced && AdvancedToggle.IsChecked != true) AdvancedToggle.IsChecked = true;
                return false;
            }
        // a calibration hotkey on the same key as a global one would never fire (Windows gives a key to one hotkey)
        var global = new[] { "StartStopKey", "PauseKey", "EmergencyKey", "CaptureKey" }.Select(_app.Str).Where(k => k != "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hotkeys = m.Settings.Where(d => d.Kind == SettingKind.Hotkey && _draft.GetValueOrDefault(d.Key, "") != "").ToList();
        foreach (var d in hotkeys)
            if (global.Contains(_draft[d.Key]) || hotkeys.Count(o => o.Key != d.Key && _draft[o.Key].Equals(_draft[d.Key], StringComparison.OrdinalIgnoreCase)) > 0)
            {
                SettingsError.Text = $"{d.Label}: {_draft[d.Key]} is already used by another hotkey.";
                return false;
            }
        foreach (var d in m.Settings.Where(d => !d.Hidden)) _engine.Cfg.SetNoSave(d.Key, _draft[d.Key]);
        try { _engine.Cfg.Save(); }
        catch (Exception ex) { SettingsError.Text = "Couldn't save: " + ex.Message; return false; }
        SettingsError.Text = "";
        RegisterHotkeys();
        _dashBuiltFor = null;
        UpdateDirty();
        _log.Add(LogLevel.Success, m.Name, $"Settings saved to profile '{_profileName}'.");
        Notify(LogLevel.Success, "Saved", $"Profile '{_profileName}' updated.", logIt: false);
        return true;
    }

    void RevertMacroSettings()
    {
        if (_engine.Macro == null) return;
        _draft = _engine.Cfg.Snapshot();
        if (_page == SettingsPage) BuildMacroSettingsKeepDraft();
    }

    void Save_Click(object s, RoutedEventArgs e) => SaveMacroSettings();
    void Revert_Click(object s, RoutedEventArgs e) => RevertMacroSettings();

    void ResetDefaults_Click(object s, RoutedEventArgs e)
    {
        if (_engine.Macro == null) return;
        foreach (var d in _engine.Macro.Settings.Where(d => !d.Hidden)) _draft[d.Key] = d.Default;
        BuildMacroSettingsKeepDraft();
    }

    // ------------------------------------------------------------ profiles

    async void Profile_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_suppressProfileEvents || ProfileCombo.SelectedItem is not string name || name == _profileName) return;
        await SwitchProfile(name);
    }

    async void NewProfile_Click(object s, RoutedEventArgs e)
    {
        if (_profiles == null) return;
        var (c, name) = await Ask("New profile", "A copy of the current profile (including its calibration) under a new name.",
            new[] { "Create", "Cancel" }, _profileName + " copy", n => ProfileManager.NameError(n) ?? (_profiles.Names.Contains(n, StringComparer.OrdinalIgnoreCase) ? "That name is taken." : null));
        if (c != "Create") return;
        try
        {
            var values = _engine.Cfg.Snapshot();
            foreach (var d in _engine.Macro!.Settings.Where(d => !d.Hidden)) values[d.Key] = _draft.GetValueOrDefault(d.Key, values.GetValueOrDefault(d.Key, d.Default));
            _profiles.Create(name, values);
            _draft.Clear();
            await SwitchProfile(name);
            Notify(LogLevel.Success, "Profile created", $"Now using '{name}'.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Couldn't create profile", ex.Message); }
    }

    async void RenameProfile_Click(object s, RoutedEventArgs e)
    {
        if (_profiles == null || _engine.State != RunState.Stopped) return;
        var (c, name) = await Ask("Rename profile", $"New name for '{_profileName}':", new[] { "Rename", "Cancel" }, _profileName,
            n => n == _profileName ? "That's the current name." : ProfileManager.NameError(n));
        if (c != "Rename") return;
        try
        {
            _profiles.Rename(_profileName, name);
            _engine.Cfg = _profiles.Open(name);
            _profileName = name;
            _app.Set("Profile." + _engine.Macro!.Id, name);
            FillProfileCombo(ProfileCombo);
            Notify(LogLevel.Success, "Profile renamed", $"Now called '{name}'.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Couldn't rename profile", ex.Message); }
    }

    async void DeleteProfile_Click(object s, RoutedEventArgs e)
    {
        if (_profiles == null || _engine.State != RunState.Stopped) return;
        var (c, _) = await Ask("Delete profile", $"Delete '{_profileName}' and its calibration? This can't be undone.", new[] { "Delete", "Cancel" });
        if (c != "Delete") return;
        try
        {
            var old = _profileName;
            _profiles.Delete(old);
            _draft.Clear();
            await SwitchProfile(_profiles.Names[0]);
            Notify(LogLevel.Success, "Profile deleted", $"'{old}' was deleted.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Couldn't delete profile", ex.Message); }
    }

    void Import_Click(object s, RoutedEventArgs e)
    {
        if (_engine.Macro == null) return;
        var dlg = new OpenFileDialog { Filter = "MacroHub settings (*.json)|*.json", Title = "Import settings" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var values = ProfileManager.Import(dlg.FileName, _engine.Macro.Settings, out var rejected);
            foreach (var (k, v) in values) _draft[k] = v;
            // calibration in the file is applied straight away; the rest waits for Save like any edit
            foreach (var d in _engine.Macro.Settings.Where(d => d.Hidden && values.ContainsKey(d.Key))) _engine.Cfg.SetNoSave(d.Key, values[d.Key]);
            _engine.Cfg.Save();
            BuildMacroSettingsKeepDraft();
            Notify(LogLevel.Success, "Imported", rejected.Count == 0 ? "Review the values and click Save." : $"Skipped invalid values: {string.Join(", ", rejected)}. Review and click Save.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Import failed", ex.Message); }
    }

    void Export_Click(object s, RoutedEventArgs e)
    {
        if (_engine.Macro == null) return;
        var dlg = new SaveFileDialog { Filter = "MacroHub settings (*.json)|*.json", FileName = $"{_engine.Macro.Id}-{_profileName}.json", Title = "Export settings" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            ProfileManager.Export(_engine.Cfg, dlg.FileName);
            Notify(LogLevel.Success, "Exported", MacroSettingsDirty() ? "Saved values exported. Your unsaved changes weren't included." : "Profile exported.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Export failed", ex.Message); }
    }

    // ------------------------------------------------------------ app settings page

    void BuildAppSettings()
    {
        if (_appDraft.Count == 0 || !AppSettingsDirty()) _appDraft = _app.Snapshot();
        RenderEditors(AppSettingsList, AppSettings.Defs, _appDraft, AppAdvancedToggle.IsChecked == true,
            () => AppDirtyText.Visibility = AppSettingsDirty() ? Visibility.Visible : Visibility.Collapsed);
        AppDirtyText.Visibility = AppSettingsDirty() ? Visibility.Visible : Visibility.Collapsed;
        AppSettingsError.Text = "";
    }

    void AppAdvanced_Changed(object s, RoutedEventArgs e) { if (_page == AppPage) BuildAppSettings(); }

    bool AppSettingsDirty()
    {
        if (_appDraft.Count == 0) return false;
        var saved = _app.Snapshot();
        return AppSettings.Defs.Where(d => !d.Hidden).Any(d => _appDraft.GetValueOrDefault(d.Key, "") != saved.GetValueOrDefault(d.Key, ""));
    }

    bool SaveAppSettings()
    {
        foreach (var d in AppSettings.Defs.Where(d => !d.Hidden))
            if (SettingsStore.Validate(d, _appDraft.GetValueOrDefault(d.Key, "")) is { } err) { AppSettingsError.Text = $"{d.Label}: {err}"; return false; }
        var keys = new[] { _appDraft["StartStopKey"], _appDraft["PauseKey"], _appDraft["EmergencyKey"], _appDraft["CaptureKey"] }.Where(k => k != "").ToArray();
        if (keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() < keys.Length) { AppSettingsError.Text = "Each global hotkey needs a different key."; return false; }
        foreach (var d in AppSettings.Defs.Where(d => !d.Hidden)) _app.SetNoSave(d.Key, _appDraft[d.Key]);
        try { _app.Save(); }
        catch (Exception ex) { AppSettingsError.Text = "Couldn't save: " + ex.Message; return false; }
        Theme.Apply(_app);
        _log.ToFile = _app.Bool("LogToFile");
        RegisterHotkeys();
        OnStateChanged();
        _dashBuiltFor = null;
        AppDirtyText.Visibility = Visibility.Collapsed;
        AppSettingsError.Text = "";
        Notify(LogLevel.Success, "Saved", "App settings updated.");
        return true;
    }

    void RevertAppSettings()
    {
        _appDraft = _app.Snapshot();
        if (_page == AppPage) BuildAppSettings();
    }

    void AppSave_Click(object s, RoutedEventArgs e) => SaveAppSettings();
    void AppRevert_Click(object s, RoutedEventArgs e) => RevertAppSettings();

    // ------------------------------------------------------------ editors

    /// One card per group, one row per setting, with the right control for its kind.
    void RenderEditors(Panel host, IReadOnlyList<SettingDef> defs, Dictionary<string, string> draft, bool advanced, Action changed)
    {
        host.Children.Clear();
        foreach (var group in defs.Where(d => !d.Hidden && (advanced || !d.Advanced)).GroupBy(d => d.Group))
        {
            // a section: heading, then rows separated by hairlines; no box around it
            var list = new StackPanel { Margin = new Thickness(0, 0, 0, 28) };
            list.Children.Add(new TextBlock { Text = group.Key, Style = S("Section"), Margin = new Thickness(0, 0, 0, 2) });
            foreach (var d in group)
            {
                list.Children.Add(new Border { Style = S("Divider") });
                list.Children.Add(SettingRow(d, draft, changed));
            }
            host.Children.Add(list);
        }
    }

    FrameworkElement SettingRow(SettingDef d, Dictionary<string, string> draft, Action changed)
    {
        var row = new Grid { Margin = new Thickness(0, 10, 0, 10), ToolTip = d.Help == "" ? null : d.Help };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = d.Label, FontWeight = FontWeights.SemiBold });
        if (d.Advanced) title.Children.Add(Chip("Advanced", "Muted"));
        label.Children.Add(title);
        if (d.Help != "") label.Children.Add(new TextBlock { Text = d.Help, Style = S("MutedText"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
        row.Children.Add(label);

        var editor = Editor(d, draft, changed);
        Grid.SetColumn(editor, 1);
        row.Children.Add(editor);
        return row;
    }

    FrameworkElement Editor(SettingDef d, Dictionary<string, string> draft, Action changed)
    {
        string value = draft.GetValueOrDefault(d.Key, d.Default);
        void Set(string v) { draft[d.Key] = v; changed(); }

        switch (d.Kind)
        {
            case SettingKind.Bool:
            {
                var t = new CheckBox { Style = S("Toggle"), IsChecked = value == "1", VerticalAlignment = VerticalAlignment.Center };
                t.Checked += (_, _) => Set("1");
                t.Unchecked += (_, _) => Set("0");
                return t;
            }
            case SettingKind.Choice:
            {
                var cb = new ComboBox { Width = 180 };
                foreach (var o in d.Options.Split('|')) cb.Items.Add(o);
                cb.SelectedItem = value;
                cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string v) Set(v); };
                return cb;
            }
            case SettingKind.Int:
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                int step = d.Max - d.Min <= 300 ? 1 : d.Max - d.Min <= 3000 ? 10 : 50;
                var slider = new Slider { Width = 200, Minimum = d.Min, Maximum = d.Max, SmallChange = step, LargeChange = step * 10, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
                var box = new TextBox { Width = 76, Margin = new Thickness(12, 0, 0, 0), Text = value, HorizontalContentAlignment = HorizontalAlignment.Right };
                bool sync = false;
                if (int.TryParse(value, out var iv)) slider.Value = Math.Clamp(iv, d.Min, d.Max);
                slider.ValueChanged += (_, _) =>
                {
                    if (sync) return;
                    sync = true; box.Text = ((int)slider.Value).ToString(); sync = false;
                    Set(box.Text);
                };
                box.TextChanged += (_, _) =>
                {
                    if (sync) return;
                    Set(box.Text.Trim());
                    if (int.TryParse(box.Text, out var v) && v >= d.Min && v <= d.Max) { sync = true; slider.Value = v; sync = false; }
                };
                panel.Children.Add(slider);
                panel.Children.Add(box);
                panel.Children.Add(new TextBlock { Text = d.Unit, Style = S("MutedText"), Width = 28, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                return panel;
            }
            case SettingKind.Key:
            case SettingKind.Hotkey:
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                var btn = new Button { Style = S("Btn"), MinWidth = 140, ToolTip = "Click, then press the key or mouse button to use" };
                void ShowKey(string v) => btn.Content = KeyContent(v);
                ShowKey(value);
                btn.Click += (_, _) => BeginKeyCapture(btn, d, v => { Set(v); ShowKey(v); }, () => ShowKey(draft.GetValueOrDefault(d.Key, "")));
                panel.Children.Add(btn);
                if (d.Default == "")
                {
                    var clear = new Button { Content = "", Style = S("BtnGhost"), FontFamily = (System.Windows.Media.FontFamily)FindResource("Icons"), FontSize = 11, Width = 34, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Clear" };
                    System.Windows.Automation.AutomationProperties.SetName(clear, "Clear " + d.Label);
                    clear.Click += (_, _) => { Set(""); ShowKey(""); };
                    panel.Children.Add(clear);
                }
                return panel;
            }
            case SettingKind.Color:
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                var swatch = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
                swatch.SetResourceReference(Border.BorderBrushProperty, "Line");
                var box = new TextBox { Width = 100, Text = value };
                void Paint() => swatch.Background = Screen.TryParseColor(box.Text, out var c)
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)) : null;
                Paint();
                box.TextChanged += (_, _) => { Set(box.Text.Trim()); Paint(); };
                panel.Children.Add(swatch);
                panel.Children.Add(box);
                return panel;
            }
            default:
            {
                var box = new TextBox { Width = d.Kind == SettingKind.Path ? 300 : 220, Text = value };
                box.TextChanged += (_, _) => Set(box.Text);
                return box;
            }
        }
    }

    static object KeyContent(string v) => v == "" ? "None" : v;

    // ------------------------------------------------------------ key capture

    (Button Btn, SettingDef Def, Action<string> Done, Action Cancel)? _capture;

    void BeginKeyCapture(Button btn, SettingDef d, Action<string> done, Action cancel)
    {
        if (_capture != null) EndKeyCapture(null);
        SuspendHotkeys();   // otherwise pressing e.g. F6 would start the macro instead of being captured
        _capture = (btn, d, done, cancel);
        btn.Content = d.Kind == SettingKind.Key ? "Press a key, or click here with a mouse button" : "Press a key…  (Esc cancels)";
        btn.SetResourceReference(Button.BorderBrushProperty, "Accent");
        Keyboard.Focus(this);
    }

    void OnCaptureKey(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { EndKeyCapture(null); return; }
        if ((key == Key.Back || key == Key.Delete) && _capture!.Value.Def.Default == "") { EndKeyCapture(""); return; }
        var name = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
        if (!Input.TryVk(name, out _)) return;   // e.g. a modifier-only combination; keep waiting
        if (_capture!.Value.Def.Kind == SettingKind.Hotkey && SettingsStore.Validate(_capture.Value.Def, name) is { } err)
        {
            SettingsError.Text = AppSettingsError.Text = $"{_capture.Value.Def.Label}: {err}";   // e.g. F12: keep waiting for another key
            return;
        }
        EndKeyCapture(name);
    }

    /// A mouse button is only taken for an input setting (e.g. the throw button), and only when the click is ON the
    /// capture button. Any other click cancels the capture and goes through normally, so clicking elsewhere can never
    /// turn a setting into "LButton" (which, as a global hotkey, fired on every click).
    void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_capture is not { } c) return;
        bool onButton = e.OriginalSource is DependencyObject d && IsInside(d, c.Btn);
        if (c.Def.Kind == SettingKind.Key && onButton)
        {
            e.Handled = true;
            EndKeyCapture(e.ChangedButton switch { MouseButton.Left => "LButton", MouseButton.Right => "RButton", MouseButton.Middle => "MButton", _ => null });
            return;
        }
        EndKeyCapture(null);
        if (onButton) e.Handled = true;   // clicking the button again just cancels
    }

    static bool IsInside(DependencyObject d, DependencyObject parent)
    {
        for (var x = d; x != null; x = x is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x == parent) return true;
        return false;
    }

    void EndKeyCapture(string? key)
    {
        if (_capture is not { } c) return;
        _capture = null;
        c.Btn.BorderBrush = System.Windows.Media.Brushes.Transparent;
        if (key == null) c.Cancel(); else c.Done(key);
        RegisterHotkeys();
    }
}
