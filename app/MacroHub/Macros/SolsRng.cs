using System.Diagnostics;

namespace MacroHub.Macros;

/// Sol's RNG (Roblox). Item collection and the obby the way the community macro (dolphSol) does them: walk set
/// paths. Each route is recorded by you, always starting right after a character reset (Esc → R → Enter, standard
/// Roblox controls), so every replay starts from the same spawn point. Loop: reset → walk to an item spot →
/// press the collect key → next spot; the obby route runs every N minutes for its luck buff.
public sealed class SolsRng : IGameMacro
{
    const int ItemRoutes = 8;

    public string Id => "SolsRng";
    public string Name => "Sol's RNG";
    public string Game => "Roblox";
    public string Category => "RNG";
    public string Glyph => "";   // shuffle: rolling
    public string Description => "Walks your recorded routes to collect items around the map and runs the obby for its luck buff, while you keep rolling.";
    public string[] Modes { get; } = { "Collect" };
    public string[] ModeHelp { get; } =
    {
        "Record a route to each item spot (and the obby), always starting right after a reset. Then turn on the game's auto roll and start.",
    };

    public IReadOnlyList<SettingDef> Settings { get; } = new SettingDef[]
    {
        new("Mode", "State", "Mode", "0", Hidden: true, Max: 0),
        new("CollectKey", "Controls", "Collect key", "E", SettingKind.Key, "Pressed at the end of each item route to pick the item up."),
        new("CollectPresses", "Controls", "Collect presses", "3", Min: 1, Max: 20, Help: "In case the item prompt needs a moment to appear."),
        new("ResetBeforeRoute", "Routes", "Reset before every route", "1", SettingKind.Bool,
            "Esc → R → Enter, so every route starts from spawn. Keep on: routes are only reliable from the spot they were recorded at."),
        new("RespawnMs", "Routes", "Wait for respawn", "6000", Min: 1000, Max: 30000, Unit: "ms"),
        new("BetweenRoutesMs", "Routes", "Pause between routes", "500", Min: 0, Max: 30000, Unit: "ms"),
        new("LoopPauseMs", "Routes", "Pause after a full loop", "30000", Min: 0, Max: 600000, Unit: "ms",
            Help: "Items respawn over time; walking the loop non-stop wastes rolls on nothing."),
        new("ObbyEveryMin", "Obby", "Run the obby every", "0", Min: 0, Max: 240, Unit: "min",
            Help: "0 = never. Set it to the length of the obby's buff so it's renewed as it runs out."),
        new("ObbyRoute", "Calibration", "", "", SettingKind.Text, Hidden: true),
    }.Concat(Enumerable.Range(1, ItemRoutes).Select(i => new SettingDef("Item" + i, "Calibration", "", "", SettingKind.Text, Hidden: true))).ToArray();

    public IReadOnlyList<Calibration> Calibrations { get; }
    public IReadOnlyList<Picker> Pickers { get; } = Array.Empty<Picker>();
    public IReadOnlyList<Preset> Presets { get; } = new Preset[]
    {
        new("Balanced", "The defaults.", new Dictionary<string, string> { ["RespawnMs"] = "6000", ["LoopPauseMs"] = "30000" }),
        new("Slow PC / server", "Longer respawn wait.", new Dictionary<string, string> { ["RespawnMs"] = "10000", ["BetweenRoutesMs"] = "1500" }),
    };

    readonly RouteRecorder _recorder = new();
    string? _recording;   // setting key of the route being recorded

    public SolsRng()
    {
        int[] all = Array.Empty<int>();
        Calibration Route(string key, string label, string help, bool optional) =>
            new(key.ToLower(), label, help, "", all, CalibrationKind.Toggle, e => Toggle(e, key, label),
                c => c.Str(key) != "", optional, () => _recording == key);
        var list = new List<Calibration>
        {
            Route("Item1", "Item route 1",
                "Reset (Esc, R, Enter) and wait to respawn. Click Record, walk to an item spot, stop on it, press F6.", false),
        };
        for (int i = 2; i <= ItemRoutes; i++)
            list.Add(Route("Item" + i, $"Item route {i} (optional)", "Same as route 1, to another item spot.", true));
        list.Add(Route("ObbyRoute", "Obby route (optional)",
            "Reset and wait to respawn. Click Record, walk and jump through the obby to the end, press F6. Set how often in Settings → Obby.", true));
        Calibrations = list;
    }

    void Toggle(Engine e, string key, string label)
    {
        if (!_recorder.Recording)
        {
            _recorder.Start();
            _recording = key;
            e.Log(LogLevel.Info, $"Recording {label}. Walk it in Roblox, then press F6.");
            return;
        }
        var route = _recorder.Stop();
        var target = _recording ?? key;
        _recording = null;
        if (route.Count == 0) { e.Log(LogLevel.Warning, "Nothing recorded: no movement keys were pressed."); return; }
        e.Cfg.Set(target, RouteRecorder.Serialize(route));
        e.Log(LogLevel.Success, $"{label} saved ({RouteRecorder.Describe(route)}).");
    }

    // ------------------------------------------------------------ stats

    readonly object _lock = new();
    int _loops, _routes, _obbies, _resets;
    string _state = "Idle", _last = "—";
    readonly List<double> _loopSecs = new();
    DateTime _lastObby = DateTime.MinValue;

    public void Reset()
    {
        lock (_lock)
        {
            _loops = _routes = _obbies = _resets = 0;
            _state = "Idle"; _last = "—";
            _loopSecs.Clear();
            _lastObby = DateTime.MinValue;
        }
    }

    public IReadOnlyList<Stat> Stats(int mode)
    {
        lock (_lock) return new Stat[]
        {
            new("State", _state),
            new("Loops", _loops.ToString(), "Full rounds of all recorded item routes"),
            new("Routes walked", _routes.ToString()),
            new("Last route", _last),
            new("Obby runs", _obbies.ToString()),
            new("Resets", _resets.ToString()),
            new("Avg loop", _loopSecs.Count == 0 ? "—" : $"{_loopSecs.Average():0} s"),
        };
    }

    public (string Label, double[] Values) Series(int mode)
    {
        lock (_lock) return ("Seconds per loop (recent)", _loopSecs.TakeLast(30).ToArray());
    }

    public IReadOnlyList<Stat> Summary(SettingsStore c, int mode) => new Stat[]
    {
        new("Item routes recorded", $"{Enumerable.Range(1, ItemRoutes).Count(i => c.Str("Item" + i) != "")} of {ItemRoutes}"),
        new("Obby", c.Int("ObbyEveryMin") == 0 || c.Str("ObbyRoute") == "" ? "Off" : $"every {c.Int("ObbyEveryMin")} min"),
        new("Reset before routes", c.Bool("ResetBeforeRoute") ? "On" : "Off"),
        new("Collect", $"{c.Str("CollectKey")} × {c.Int("CollectPresses")}"),
    };

    public string? CanStart(Engine e, int mode)
    {
        var c = e.Cfg;
        if (_recorder.Recording) return "Finish recording the route first (press F6).";
        if (c.Str("Item1") == "") return "Record item route 1 first (Dashboard → Setup).";
        foreach (var key in Enumerable.Range(1, ItemRoutes).Select(i => "Item" + i).Append("ObbyRoute"))
            try { RouteRecorder.Parse(c.Str(key)); }
            catch (Exception ex) { return $"{key}: {ex.Message}"; }
        return null;
    }

    // ------------------------------------------------------------ loop

    void SetState(string s) { lock (_lock) _state = s; }

    /// One loop: the obby if it's due, then every recorded item route, each from a fresh spawn.
    public void Step(Engine e, int mode)
    {
        var c = e.Cfg;
        var loop = Stopwatch.StartNew();
        if (c.Int("ObbyEveryMin") > 0 && c.Str("ObbyRoute") != "" && DateTime.Now - _lastObby >= TimeSpan.FromMinutes(c.Int("ObbyEveryMin")))
        {
            Walk(e, "ObbyRoute", "Obby");
            lock (_lock) { _obbies++; _lastObby = DateTime.Now; }
        }
        for (int i = 1; i <= ItemRoutes; i++)
        {
            if (c.Str("Item" + i) == "") continue;
            Walk(e, "Item" + i, $"Item route {i}");
            SetState($"Collecting at spot {i}");
            for (int n = 0; n < c.Int("CollectPresses"); n++) { e.Tap(c.Str("CollectKey")); e.Wait(150); }
            e.Wait(c.Int("BetweenRoutesMs"));
        }
        lock (_lock) { _loops++; _loopSecs.Add(loop.Elapsed.TotalSeconds); if (_loopSecs.Count > 50) _loopSecs.RemoveAt(0); }
        SetState("Waiting for items to respawn");
        e.Wait(c.Int("LoopPauseMs"));
    }

    void Walk(Engine e, string key, string label)
    {
        var c = e.Cfg;
        if (c.Bool("ResetBeforeRoute"))
        {
            SetState("Resetting character");
            ResetCharacter(e);
            lock (_lock) _resets++;
            e.Wait(c.Int("RespawnMs"));
        }
        SetState("Walking " + label.ToLower());
        e.PlayRoute(RouteRecorder.Parse(c.Str(key)));
        lock (_lock) { _routes++; _last = $"{label} ({DateTime.Now:HH:mm})"; }
    }

    /// Standard Roblox reset: open the menu, R (reset character), Enter (confirm).
    public static void ResetCharacter(Engine e)
    {
        e.Tap("Escape");
        e.Wait(400);
        e.Tap("R");
        e.Wait(400);
        e.Tap("Return");
    }
}
