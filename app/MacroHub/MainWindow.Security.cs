using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;

namespace MacroHub;

/// Security & privacy page: plain facts about what MacroHub does, verified where it can be, and what isn't protected.
public partial class MainWindow
{
    async Task BuildSecurity()
    {
        SecurityList.Children.Clear();
        bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        Section("What MacroHub can do");
        Row("Keyboard and mouse input", _app.Bool("RequireRobloxFocus")
            ? "Only while Roblox is the focused window. Released on stop, pause, emergency stop and exit."
            : "To whatever window is in front (\"Only send input while Roblox is focused\" is OFF in App settings).",
            _app.Bool("RequireRobloxFocus") ? "Good" : "Warn");
        Row("Screen reading", "Pixels of the Roblox window, to detect the game. Nothing is saved or sent anywhere.", "Good");
        Row("Network", _app.Bool("CheckForUpdates")
            ? "Only GitHub (api.github.com, github.com) over HTTPS, to check for and download updates. No telemetry, no analytics."
            : "None. Update checks are off.", "Good");
        Row("Files", $"Its own data folder only: {Paths.Root}", "Good");
        Row("Administrator rights", admin ? "Running AS ADMINISTRATOR. Not needed; start MacroHub normally unless Roblox runs as admin." : "Not used.", admin ? "Warn" : "Good");
        Row("Game modules", "Built into this exe and checked when MacroHub starts. MacroHub never downloads or runs code that isn't part of an installed update.", "Good");

        Section("This copy");
        Row("Version", AppInfo.Build, "Muted");
        var hashRow = Row("SHA-256 of MacroHub.exe", "Calculating…", "Muted");
        Row("Code signing", "Not signed (that needs a paid certificate). Windows SmartScreen warns about it. Download only from the project's GitHub releases.", "Warn");

        Section("Updates");
        Row("Verification", "Every download is checked against the SHA-256 that GitHub lists for it before anything is replaced. A mismatch is deleted and nothing changes.", "Good");
        Row("Last check", Updater.LastVerification, "Muted");
        Row("Downgrades", "Refused: only a newer build is ever installed.", "Good");
        var rollback = Row("Rollback copy", Updater.CanRollBack ? "Available: the version before the last update (MacroHub.previous.exe)." : "None yet. Kept after the next update.", Updater.CanRollBack ? "Good" : "Muted");
        if (Updater.CanRollBack)
        {
            var btn = new Button { Content = "Go back to the previous version", Style = S("Btn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 4) };
            btn.Click += async (_, _) => await RollBack();
            SecurityList.Children.Add(btn);
        }

        Section("Not protected");
        foreach (var t in new[]
        {
            "Malware already on your PC can change MacroHub, its settings or its updates. MacroHub can't defend against software running with your rights.",
            "If someone takes over the GitHub repository, they could publish a bad update with a matching checksum. Turn off automatic installs in App settings → Updates if that worries you.",
            "Whether a game allows macros is up to the game and Roblox. MacroHub doesn't check that for you.",
        })
            Row("", t, "Warn");

        Section("Security events");
        var events = _log.Entries.Where(e => e.Source is "Updates" or "Hotkeys" or "Security" || e.Message.Contains("Emergency")).TakeLast(10).Reverse().ToList();
        if (events.Count == 0) Row("", "None this session.", "Muted");
        foreach (var e in events) Row(e.TimeText, $"{e.Source}: {e.Message}", e.Level == LogLevel.Error ? "Bad" : e.Level == LogLevel.Warning ? "Warn" : "Muted");

        try { hashRow.Text = await Updater.HashOfSelf(); }
        catch (Exception ex) { hashRow.Text = "Couldn't read: " + ex.Message; }
    }

    async Task RollBack()
    {
        var (c, _) = await Ask("Go back to the previous version", "MacroHub restarts as the version before the last update and won't update itself straight back. Your settings are kept.", new[] { "Go back", "Cancel" });
        if (c != "Go back") return;
        try
        {
            _log.Add(LogLevel.Warning, "Security", "Rolling back to the previous version.");
            Updater.RollBack();
            await ExitApp(force: true);
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Rollback failed", ex.Message); }
    }

    void Section(string title) =>
        SecurityList.Children.Add(new TextBlock { Text = title, Style = S("Section"), Margin = new Thickness(0, SecurityList.Children.Count == 0 ? 0 : 24, 0, 2) });

    /// A label/value row with a coloured status dot; returns the value text so it can be filled in later.
    TextBlock Row(string label, string value, string brush)
    {
        SecurityList.Children.Add(new Border { Style = S("Divider") });
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = label == "" ? new GridLength(0) : new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brush);
        grid.Children.Add(dot);
        var l = new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
        Grid.SetColumn(l, 1);
        grid.Children.Add(l);
        var v = new TextBlock { Text = value, Style = S("MutedText") };
        Grid.SetColumn(v, 2);
        grid.Children.Add(v);
        SecurityList.Children.Add(grid);
        return v;
    }
}
