using System.Windows;
using System.Windows.Controls;

namespace MacroHub;

public partial class MainWindow
{
    string _category = "All";

    void BuildLibrary()
    {
        // category chips
        var cats = new[] { "All" }.Concat(_macros.Where(m => m.Macro != null).Select(m => m.Macro!.Category).Distinct().OrderBy(c => c)).ToList();
        CategoryBar.Children.Clear();
        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in cats)
        {
            var rb = new RadioButton { Content = c, Style = S("Segment"), GroupName = "cat", IsChecked = c == _category };
            rb.Checked += (_, _) => { _category = c; FillLibrary(); };
            seg.Children.Add(rb);
        }
        var holder = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(3), Child = seg };
        holder.SetResourceReference(Border.BackgroundProperty, "Card");
        CategoryBar.Children.Add(holder);
        FillLibrary();
    }

    void Search_Changed(object s, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        FillLibrary();
    }

    void FillLibrary()
    {
        var q = SearchBox.Text.Trim();
        LibraryList.Children.Clear();
        int shown = 0;
        foreach (var lm in _macros)
        {
            var m = lm.Macro;
            if (m != null && _category != "All" && m.Category != _category) continue;
            var haystack = m == null ? lm.Name : $"{m.Name} {m.Game} {m.Description} {m.Category}";
            if (q.Length > 0 && !haystack.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
            LibraryList.Children.Add(MacroCard(lm));
            shown++;
        }
        LibraryEmpty.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// One list row per macro: name and game, what it does, its modes, its status, Open.
    FrameworkElement MacroCard(LoadedMacro lm)
    {
        var m = lm.Macro;
        var row = new Grid { Margin = new Thickness(0, 12, 0, 12) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tile = Monogram(m?.Name ?? lm.Name, 32);
        tile.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(tile);

        var text = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        title.Inlines.Add(new System.Windows.Documents.Run(m?.Name ?? lm.Name) { FontWeight = FontWeights.SemiBold });
        var sub = new System.Windows.Documents.Run("   " + (m == null ? "Failed to load" : $"{m.Game} · {string.Join(", ", m.Modes)}"));
        sub.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Muted");
        title.Inlines.Add(sub);
        text.Children.Add(title);
        text.Children.Add(new TextBlock { Text = m?.Description ?? lm.Error, Style = S("MutedText"), Margin = new Thickness(0, 4, 0, 0) });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var (statusText, statusBrush) = CardStatus(lm);
        var status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, statusBrush);
        status.Children.Add(dot);
        status.Children.Add(new TextBlock { Text = statusText, Style = S("MutedText"), Margin = new Thickness(8, 0, 0, 0) });
        Grid.SetColumn(status, 2);
        row.Children.Add(status);

        var open = new Button { Content = _engine.Macro == m && m != null ? "Dashboard" : "Open", Style = S("BtnPrimary"), IsEnabled = m != null, MinWidth = 96, VerticalAlignment = VerticalAlignment.Center };
        if (m != null) open.Click += (_, _) => OpenMacro(m, navigate: true);
        Grid.SetColumn(open, 3);
        row.Children.Add(open);

        // the open game gets a thin accent edge, not a bright block
        var holder = new Border { Child = row, Padding = new Thickness(10, 0, 0, 0), BorderThickness = new Thickness(2, 0, 0, 0) };
        holder.SetResourceReference(Border.BorderBrushProperty, _engine.Macro == m && m != null ? "Accent" : "Bg");
        var item = new StackPanel();
        item.Children.Add(holder);
        item.Children.Add(new Border { Style = S("Divider") });
        return item;
    }

    /// The game's placeholder image: its initials on a quiet tile. One shape and style for every game.
    FrameworkElement Monogram(string name, double size)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray())).Where(w => w.Length > 0).ToList();
        var initials = words.Count >= 2 ? $"{words[0][0]}{words[1][0]}".ToUpper() : words.Count == 1 ? words[0][..Math.Min(2, words[0].Length)] : "?";
        var t = new TextBlock { Text = initials, FontSize = size * 0.4, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Child = t };
        b.SetResourceReference(Border.BackgroundProperty, "Card2");
        b.SetResourceReference(Border.BorderBrushProperty, "Line");
        return b;
    }

    FrameworkElement Chip(string text, string brush)
    {
        var t = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return new Border { Style = S("Chip"), Child = t, Margin = new Thickness(0, 0, 6, 6) };
    }

    (string, string) CardStatus(LoadedMacro lm)
    {
        if (lm.Macro == null) return ("Unavailable", "Bad");
        if (_engine.Macro == lm.Macro && _engine.State == RunState.Running) return ("Running", "Green");
        if (_engine.Macro == lm.Macro && _engine.State == RunState.Paused) return ("Paused", "Orange");
        if (_engine.Macro == lm.Macro) return ("Open", "Accent");
        return ("Ready", "Muted");
    }

    /// Opens a macro: loads its active profile, binds its hotkeys and shows the dashboard.
    void OpenMacro(IGameMacro m, bool navigate)
    {
        if (_engine.Macro == m) { if (navigate) Navigate(NavDashboard); return; }
        if (Capturing) { Notify(LogLevel.Warning, "Calibrating", "Finish or cancel the current calibration (or recording) first."); return; }
        if (_engine.State != RunState.Stopped)
        {
            Notify(LogLevel.Warning, "Macro running", $"Stop {_engine.Macro!.Name} before opening another macro.");
            return;
        }
        try
        {
            _engine.WaitForWorker();
            _profiles = new ProfileManager(m.Id, m.Settings);
            var name = _app.Get("Profile." + m.Id, "Default");
            _engine.Cfg = _profiles.Open(name);
            _profileName = System.IO.Path.GetFileNameWithoutExtension(_engine.Cfg.FilePath);
            _engine.Macro = m;
            _engine.Mode = Math.Clamp(_engine.Cfg.Int("Mode"), 0, m.Modes.Length - 1);
            _app.Set("LastMacro", m.Id);
            RegisterHotkeys();
            _dashBuiltFor = null;
            _log.Add(LogLevel.Info, m.Name, $"Opened with profile '{_profileName}'.");
            OnStateChanged();
            if (navigate) Navigate(NavDashboard);
            else if (_page == DashboardPage) RefreshDashboard();
        }
        catch (Exception ex)
        {
            _engine.Macro = null;
            Notify(LogLevel.Error, "Couldn't open macro", $"{m.Name}: {ex.Message}");
        }
    }
}
