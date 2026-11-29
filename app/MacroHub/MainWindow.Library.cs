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
        var holder = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(3), Child = seg };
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

    FrameworkElement MacroCard(LoadedMacro lm)
    {
        var m = lm.Macro;
        var stack = new StackPanel();

        var head = new DockPanel();
        var tile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(11) };
        tile.SetResourceReference(Border.BackgroundProperty, m == null ? "Card2" : "AccentSoft");
        var glyph = new TextBlock { Text = m?.Glyph ?? "", Style = S("Icon"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, m == null ? "Bad" : "Accent");
        tile.Child = glyph;
        DockPanel.SetDock(tile, Dock.Left);
        head.Children.Add(tile);
        var titles = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = m?.Name ?? lm.Name, Style = S("H2"), TextTrimming = TextTrimming.CharacterEllipsis });
        titles.Children.Add(new TextBlock { Text = m?.Game ?? "Failed to load", Style = S("MutedText"), FontSize = 12 });
        head.Children.Add(titles);
        stack.Children.Add(head);

        stack.Children.Add(new TextBlock
        {
            Text = m?.Description ?? lm.Error, Style = S("MutedText"), Margin = new Thickness(0, 14, 0, 12), Height = 54,
            TextTrimming = TextTrimming.WordEllipsis,
        });

        if (m != null)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            chips.Children.Add(Chip(m.Category, "Accent"));
            foreach (var mode in m.Modes) chips.Children.Add(Chip(mode, "Muted"));
            stack.Children.Add(chips);
        }

        var foot = new DockPanel();
        var (statusText, statusBrush) = CardStatus(lm);
        var status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, statusBrush);
        status.Children.Add(dot);
        status.Children.Add(new TextBlock { Text = statusText, Style = S("MutedText"), FontSize = 12, Margin = new Thickness(8, 0, 0, 0) });
        var open = new Button { Content = "Open", Style = S("BtnPrimary"), IsEnabled = m != null, MinWidth = 80 };
        if (m != null) open.Click += (_, _) => OpenMacro(m, navigate: true);
        DockPanel.SetDock(open, Dock.Right);
        foot.Children.Add(open);
        foot.Children.Add(status);
        stack.Children.Add(foot);

        return new Border { Style = S("HoverCard"), Width = 320, Margin = new Thickness(0, 0, 16, 16), Child = stack };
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
