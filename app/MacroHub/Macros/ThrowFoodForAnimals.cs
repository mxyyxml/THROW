using System.Diagnostics;

namespace MacroHub.Macros;

/// Throw Food For Animals (Roblox).
/// Throw: wait for the power meter, click when the cursor reaches the green zone (PERFECT), confirm the throw went
///        out, then walk back to the line by replaying the route recorded for your spawn. The spawn (one of 5 plots)
///        is recognised from a thumbnail taken when the route was recorded; the walk stops the moment the meter shows.
/// Train: stand on the pull-up bar (reps are automatic) and click the purple x2 prompt whenever it shows.
///        Can run while you use the PC: it reads Roblox in the background and only switches to it to click.
/// Progression: train for a set time → walk to the line → throw N times → (every N cycles) walk to the shop and buy
///        calibrated upgrades in priority order → walk back to the bar → repeat. Every arrival is checked on screen;
///        if one fails the macro pauses instead of walking blind. Routes are recorded per spawn.
public sealed class ThrowFoodForAnimals : IGameMacro
{
    const int Spawns = 5, Slots = 4;

    enum Phase { Training, StoppingTraining, MovingToThrowLine, Throwing, MovingToShop, Upgrading, ReturningToTraining, UpgradingBar }

    public string Id => "ThrowFoodForAnimals";
    public string Name => "Throw Food For Animals";
    public string Game => "Throw Food For Animals (Roblox)";
    public string Category => "Simulator";
    public string Glyph => "";   // game controller
    public string Description => "PERFECT throws with automatic walk-back from any of the 5 spawns, or AFK training that clicks every x2 bonus.";
    public string[] Modes { get; } = { "Throw", "Train", "Progression" };
    public string[] ModeHelp { get; } =
    {
        "Calibrate the meter, record the walk-back route for your spawn, stand on the throw line and start.",
        "Stand on the pull-up bar, calibrate the purple x2 prompt, then start. You can keep using your PC.",
        "Do the setup steps for your spawn, stand at the pull-up bar and start. It trains, throws, upgrades and repeats.",
    };

    public IReadOnlyList<SettingDef> Settings { get; } = BuildSettings();

    static SettingDef[] BuildSettings() => new SettingDef[]
    {
        new("Mode", "State", "Mode", "0", Hidden: true, Max: 2),
        new("Spawn", "State", "Spawn", "0", Hidden: true, Max: Spawns - 1),

        new("Speed", "Speed", "Speed profile", "Balanced", SettingKind.Choice,
            "Scales every 'wait after' delay below. Balanced = as set. Fast = 70 %. Maximum = 50 % (best on a smooth game; watch the first cycles). Safety timeouts are never shortened.",
            "Balanced|Fast|Maximum"),
        new("ThrowKey", "Controls", "Throw / click button", "LButton", SettingKind.Key,
            "What stops the power meter and clicks the x2 prompt. The game uses the left mouse button."),
        new("StartKey", "Controls", "Key before each throw", "", SettingKind.Key,
            "Optional. Leave empty unless your setup needs a key to bring up the meter.", Advanced: true),
        new("CalibrateMeterKey", "Controls", "Calibrate meter hotkey", "F9", SettingKind.Key),
        new("RecordRouteKey", "Controls", "Record route hotkey", "F11", SettingKind.Key),
        new("CalibrateBonusKey", "Controls", "Calibrate x2 prompt hotkey", "F10", SettingKind.Key),

        new("AutoDetectSpawn", "Walk back", "Recognise my spawn automatically", "1", SettingKind.Bool,
            "Compares the view with the thumbnails saved when you recorded each route. Off = always use the spawn picked on the dashboard."),
        new("SpawnMatchMin", "Walk back", "Spawn match needed", "80", Min: 50, Max: 99, Unit: "%",
            Help: "How similar the view must be to a saved spawn. Lower it if your spawn isn't recognised.", Advanced: true),
        new("RouteStartDelay", "Walk back", "Wait before walking back", "1500", Min: 0, Max: 10000, Unit: "ms",
            Help: "Time after the throw until you're back at your spawn and can move."),
        new("ApproachKey", "Walk back", "Fallback walk key", "", SettingKind.Key,
            "Held after the route until the meter shows. Leave empty unless your route sometimes stops short.", Advanced: true),
        new("ReturnPath", "Walk back", "Fixed walk (no recorded route)", "", SettingKind.Path,
            "Used only when the spawn has no recorded route, e.g. s:1200, a:300, wait:500", Advanced: true),

        new("AfterThrowDelay", "Throw timing", "Wait after a throw", "2500", Min: 200, Max: 15000, Unit: "ms",
            Help: "Food flight and the catch."),
        new("BetweenThrowsDelay", "Throw timing", "Pause between throws", "300", Min: 0, Max: 10000, Unit: "ms"),
        new("MeterAppearTimeout", "Throw timing", "Max wait for the meter", "6000", Min: 1000, Max: 30000, Unit: "ms"),
        new("MeterHitTimeout", "Throw timing", "Max wait for green", "4000", Min: 500, Max: 15000, Unit: "ms"),
        new("ConfirmThrowMs", "Throw timing", "Throw confirmation window", "1200", Min: 0, Max: 5000, Unit: "ms",
            Help: "After clicking, the meter should disappear within this time. If it doesn't, the click is retried. 0 = don't check.", Advanced: true),
        new("SkipClickInterval", "Throw timing", "Click past \"tap to continue\" every", "1000", Min: 0, Max: 10000, Unit: "ms",
            Help: "While waiting for the meter. 0 = off.", Advanced: true),
        new("PixelPollMs", "Throw timing", "Meter check interval", "0", Min: 0, Max: 50, Unit: "ms",
            Help: "0 = as fast as possible, the best for PERFECT.", Advanced: true),
        new("ColorVariation", "Throw timing", "Meter colour tolerance", "40", Min: 0, Max: 255,
            Help: "Raise if the meter isn't seen; lower if it triggers too early.", Advanced: true),
        new("MaxFailures", "Throw timing", "Misses before auto-pause", "5", Min: 1, Max: 50),
        new("MeterMode", "Throw timing", "Meter detection", "pixel", SettingKind.Choice,
            "Pixel watches the meter (recommended). Timed clicks after a fixed delay.", "pixel|timed", Advanced: true),
        new("TimedClickDelay", "Throw timing", "Timed mode: click after", "1200", Min: 100, Max: 10000, Unit: "ms", Advanced: true),

        new("BackgroundMode", "Training", "Let me use my PC while training", "1", SettingKind.Bool,
            "Reads Roblox even behind other windows and only switches to it for ~0.2 s to click. Don't minimize Roblox."),
        new("TrainPollMs", "Training", "Look for the prompt every", "150", Min: 50, Max: 2000, Unit: "ms"),
        new("BonusCooldown", "Training", "Wait after a click", "1500", Min: 0, Max: 10000, Unit: "ms",
            Help: "Prompts come every 4-6 s, so a short wait avoids double clicks."),
        new("BonusHoverMs", "Training", "Hover before clicking", "60", Min: 0, Max: 1000, Unit: "ms", Advanced: true),
        new("BonusVariation", "Training", "Prompt colour tolerance", "20", Min: 0, Max: 255, Advanced: true),
        new("BonusMinPixels", "Training", "Smallest prompt size", "40", Min: 1, Max: 5000, Unit: "px",
            Help: "Ignores specks of the same colour elsewhere on screen.", Advanced: true),

        new("TrainMinutes", "Progression", "Training time per cycle", "5", Min: 1, Max: 240, Unit: "min"),
        new("ThrowsPerCycle", "Progression", "Throws per cycle", "20", Min: 1, Max: 500),
        new("ThrowPhaseMinutes", "Progression", "Max throwing time per cycle", "10", Min: 1, Max: 120, Unit: "min",
            Help: "Throwing ends at whichever comes first: the throw count or this time."),
        new("RetryDelayMs", "Progression", "Wait after a failed throw", "1500", Min: 0, Max: 30000, Unit: "ms"),
        new("FailureAction", "Progression", "When throws keep failing", "Pause", SettingKind.Choice,
            "Pause = stop and notify you (safe: you may not be on the line). Continue = go on to upgrades and training.", "Pause|Continue"),
        new("PhasePauseMs", "Progression", "Pause between phases", "1000", Min: 0, Max: 30000, Unit: "ms"),
        new("AutoUpgrade", "Progression", "Buy upgrades automatically", "1", SettingKind.Bool),
        new("UpgradeEveryCycles", "Progression", "Visit the shop every", "1", Min: 1, Max: 50, Unit: "cycles"),
        new("UpgradeOrder", "Progression", "Upgrade priority", "1,2,3,4", SettingKind.Text,
            "Buy-button slots to try, most important first, e.g. 2,1. Leave a slot out to never buy it."),
        new("MaxPurchasesPerVisit", "Progression", "Max purchases per shop visit", "3", Min: 1, Max: 20),
        new("EquipAfterBuy", "Progression", "Click again after buying (Equip)", "1", SettingKind.Bool,
            "The game needs EQUIP after buying food. Turn off if your slot's button doesn't become Equip."),
        new("StartTrainingKey", "Progression", "Start-training key", "E", SettingKind.Key,
            "Pressed at the pull-up bar if training isn't running yet. Empty = don't press anything.", Advanced: true),
        new("ShopKey", "Progression", "Open-shop key", "E", SettingKind.Key, "Pressed at the shop to open it.", Advanced: true),
        new("AutoBarUpgrade", "Progression", "Buy the next pull-up bar automatically", "1", SettingKind.Bool,
            "On upgrade cycles, at the bar before training. Needs the bar menu calibrated (Dashboard → Setup)."),
        new("BarShopKey", "Progression", "Open-bar-menu key", "E", SettingKind.Key,
            "Pressed at the bar to open the bar menu, unless you calibrated an on-screen button for it.", Advanced: true),
        new("ArrivalTimeoutMs", "Progression", "Max wait for a screen to appear", "5000", Min: 1000, Max: 30000, Unit: "ms",
            Help: "How long to wait for training, the meter or the shop to show before pausing.", Advanced: true),

        new("PixelX", "Calibration", "Meter X", "", SettingKind.Text, Hidden: true),
        new("PixelY", "Calibration", "Meter Y", "", SettingKind.Text, Hidden: true),
        new("PixelColor", "Calibration", "Meter colour", "", SettingKind.Color, Hidden: true),
        new("FrameX", "Calibration", "Meter frame X", "", SettingKind.Text, Hidden: true),
        new("FrameY", "Calibration", "Meter frame Y", "", SettingKind.Text, Hidden: true),
        new("FrameColor", "Calibration", "Meter frame colour", "", SettingKind.Color, Hidden: true),
        new("BonusColor", "Calibration", "x2 prompt colour", "", SettingKind.Color, Hidden: true),
        new("Route0", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Route1", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Route2", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Route3", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Route4", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Print0", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Print1", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Print2", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Print3", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("Print4", "Calibration", "", "", SettingKind.Text, Hidden: true),
    }
    // screen points (X, Y, colour) for training/shop checks and buy buttons, and the 3 progression routes per spawn
    .Concat(new[] { "Stop", "Shop", "Close", "BarOpen", "BarWin", "BarClose", "BarBuy" }.Concat(Enumerable.Range(1, Slots).Select(i => "Slot" + i))
        .SelectMany(p => new[] { new SettingDef(p + "X", "Calibration", "", "", SettingKind.Text, Hidden: true),
                                 new SettingDef(p + "Y", "Calibration", "", "", SettingKind.Text, Hidden: true),
                                 new SettingDef(p + "Color", "Calibration", "", "", SettingKind.Color, Hidden: true) }))
    .Concat(RouteNames.SelectMany(r => Enumerable.Range(0, Spawns).Select(i => new SettingDef(r + i, "Calibration", "", "", SettingKind.Text, Hidden: true))))
    .ToArray();

    static readonly string[] RouteNames = { "BarToLine", "LineToShop", "ShopToBar" };

    public IReadOnlyList<Calibration> Calibrations { get; }

    public IReadOnlyList<Picker> Pickers { get; } = new Picker[]
    {
        new("Spawn", "Spawn", new[] { "1", "2", "3", "4", "5" }, new[] { 0, 2 },
            "Each server puts you at one of 5 plots. Record a route once per plot; with auto-detect on, the right one is picked for you."),
    };

    public IReadOnlyList<Preset> Presets { get; } = new Preset[]
    {
        new("Balanced", "The defaults.", new Dictionary<string, string>
            { ["AfterThrowDelay"] = "2500", ["RouteStartDelay"] = "1500", ["BetweenThrowsDelay"] = "300", ["TrainPollMs"] = "150", ["BonusCooldown"] = "1500" }),
        new("Laggy PC / server", "Longer waits so nothing runs ahead of the game.", new Dictionary<string, string>
            { ["AfterThrowDelay"] = "4000", ["RouteStartDelay"] = "2500", ["BetweenThrowsDelay"] = "800", ["MeterAppearTimeout"] = "9000", ["TrainPollMs"] = "250", ["BonusCooldown"] = "2000" }),
        new("Fast", "Shorter waits for a smooth game. Watch the first few throws.", new Dictionary<string, string>
            { ["AfterThrowDelay"] = "1800", ["RouteStartDelay"] = "1000", ["BetweenThrowsDelay"] = "150", ["TrainPollMs"] = "100", ["BonusCooldown"] = "1200" }),
    };

    readonly RouteRecorder _recorder = new();
    readonly object _statLock = new();
    int _fails, _throws, _misses, _retries, _bonuses, _bonusMisses, _walks, _lastSpawn = -1, _lastMatch;
    DateTime? _lastBonus, _cycleStart;
    readonly List<double> _gaps = new(), _cycles = new();

    string? _recordingRoute;   // setting prefix of the route being recorded ("Route", "BarToLine", ...)

    public ThrowFoodForAnimals()
    {
        int[] throwModes = { 0, 2 }, progression = { 2 };
        var list = new List<Calibration>
        {
            new("meter", "Meter green zone",
                "Stand on the throw line so the meter shows. Hover the middle of the green zone where the moving cursor ISN'T, then capture.",
                "CalibrateMeterKey", throwModes, CalibrationKind.CaptureAtCursor, CalibrateMeter, c => c.Str("PixelColor") != ""),
            new("frame", "Meter frame (optional)",
                "Hover a part of the meter that never changes colour (its outline or background), then capture. Makes throw detection stricter.",
                "", throwModes, CalibrationKind.CaptureAtCursor, CalibrateFrame, c => c.Str("FrameColor") != "", Optional: true),
            Route("route", "Route", "Walk-back route (this spawn)",
                "Stand where you spawn after a throw. Start recording, click into Roblox, walk to the throw line, then stop recording.",
                throwModes, "RecordRouteKey", fingerprint: true, extraDone: c => c.Str("ReturnPath") != ""),
            new("bonus", "Purple x2 prompt",
                "Stand on the pull-up bar. When the purple x2 prompt shows, hover its purple area, then capture.",
                "CalibrateBonusKey", new[] { 1, 2 }, CalibrationKind.CaptureAtCursor, CalibrateBonus, c => c.Str("BonusColor") != ""),
            Point("stop", "Stop", "Training STOP button",
                "While training on the pull-up bar, hover the STOP button, then capture. Used to see that training runs and to stop it.", progression),
            Route("bartoline", "BarToLine", "Route: bar → throw line (this spawn)",
                "Stand at your pull-up bar. Start recording, walk to the throw line, then stop.", progression),
            Route("linetoshop", "LineToShop", "Route: throw line → shop (this spawn)",
                "Stand on the throw line. Start recording, walk to the Food Shop (where its prompt appears), then stop.", progression),
            Route("shoptobar", "ShopToBar", "Route: shop → bar (this spawn)",
                "Stand at the Food Shop. Start recording, walk back to your pull-up bar, then stop.", progression),
            Point("shop", "Shop", "Shop window",
                "Open the shop and hover a part of its window that's always there (e.g. its title bar), then capture.", progression),
            Point("close", "Close", "Shop close button",
                "With the shop open, hover its close (X) button, then capture.", progression),
        };
        for (int i = 1; i <= Slots; i++)
            list.Add(Point("slot" + i, "Slot" + i, $"Food Shop buy button {i} (optional)",
                $"Open the shop and hover the buy button you want as upgrade {i} while it shows as buyable, then capture. Priority is set in Settings → Upgrade priority.",
                progression, optional: true));
        list.Add(Point("barbuy", "BarBuy", "Next bar: buy button (optional)",
            "Open the bar menu and hover the buy button of the next bar while it shows as buyable, then capture. Leave out to skip bar upgrades.", progression, optional: true));
        list.Add(Point("barwin", "BarWin", "Bar menu window (optional)",
            "With the bar menu open, hover a part of it that's always there (e.g. its title), then capture.", progression, optional: true));
        list.Add(Point("barclose", "BarClose", "Bar menu close button (optional)",
            "With the bar menu open, hover its close (X) button, then capture.", progression, optional: true));
        list.Add(Point("baropen", "BarOpen", "Bar menu open button (optional)",
            "Only if the bar menu opens from an on-screen button: hover that button, then capture. Otherwise the open-bar-menu key is pressed at the bar.", progression, optional: true));
        Calibrations = list;
    }

    Calibration Point(string id, string prefix, string label, string help, int[] modes, bool optional = false) =>
        new(id, label, help, "", modes, CalibrationKind.CaptureAtCursor, e => CapturePoint(e, prefix, label), c => c.Str(prefix + "Color") != "", optional);

    Calibration Route(string id, string prefix, string label, string help, int[] modes, string hotkey = "", bool fingerprint = false, Func<SettingsStore, bool>? extraDone = null) =>
        new(id, label, help, hotkey, modes, CalibrationKind.Toggle, e => ToggleRecording(e, prefix, fingerprint),
            c => c.Str(prefix + SpawnIndex(c)) != "" || extraDone?.Invoke(c) == true, IsActive: () => _recordingRoute == prefix);

    /// A "wait after" delay scaled by the speed profile. Timeouts and the timed-click delay are not scaled.
    static int W(SettingsStore c, string key) =>
        (int)(c.Int(key) * (c.Str("Speed") switch { "Fast" => 0.7, "Maximum" => 0.5, _ => 1.0 }));

    static int SpawnIndex(SettingsStore c) => Math.Clamp(c.Int("Spawn"), 0, Spawns - 1);
    static string RouteKey(SettingsStore c) => "Route" + SpawnIndex(c);

    static void CapturePoint(Engine e, string prefix, string label)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.SetNoSave(prefix + "X", p.X.ToString());
        e.Cfg.SetNoSave(prefix + "Y", p.Y.ToString());
        e.Cfg.Set(prefix + "Color", Screen.ToHex(color));
        e.Log(LogLevel.Success, $"{label} saved ({p.X},{p.Y} {Screen.ToHex(color)}).");
    }

    /// Slot numbers from "2,1,4" (valid, distinct, in order).
    public static List<int> ParseOrder(string s)
    {
        var order = new List<int>();
        foreach (var part in s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var n) || n < 1 || n > Slots) throw new FormatException($"'{part}' isn't a slot number 1-{Slots}.");
            if (!order.Contains(n)) order.Add(n);
        }
        return order;
    }

    public string? CanStart(Engine e, int mode)
    {
        var c = e.Cfg;
        if (_recorder.Recording) return "Finish recording the route first.";
        if (mode == 2)
        {
            if (c.Str("PixelColor") == "") return "Calibrate the meter green zone first (Dashboard → Setup).";
            if (c.Str("StopColor") == "") return "Calibrate the training STOP button first (Dashboard → Setup).";
            int s = SpawnIndex(c);
            foreach (var r in new[] { "Route", "BarToLine", "LineToShop", "ShopToBar" })
            {
                if (c.Str(r + s) == "") return $"Record every route for spawn {s + 1} first (Dashboard → Setup).";
                try { RouteRecorder.Parse(c.Str(r + s)); }
                catch (Exception ex) { return $"Spawn {s + 1}: {ex.Message}"; }
            }
            if (c.Bool("AutoBarUpgrade") && c.Str("BarBuyColor") != "" && (c.Str("BarWinColor") == "" || c.Str("BarCloseColor") == ""))
                return "Calibrate the bar menu window and close button too, or remove the bar buy button.";
            if (c.Bool("AutoUpgrade"))
            {
                if (c.Str("ShopColor") == "" || c.Str("CloseColor") == "") return "Calibrate the shop window and its close button, or turn off automatic upgrades.";
                try { if (!ParseOrder(c.Str("UpgradeOrder")).Any(n => c.Str($"Slot{n}Color") != "")) return "Calibrate at least one upgrade buy button that's in the upgrade priority."; }
                catch (FormatException ex) { return "Upgrade priority: " + ex.Message; }
            }
            return null;
        }
        if (mode == 0)
        {
            if (c.Str("MeterMode") == "pixel" && c.Str("PixelColor") == "")
                return "Calibrate the meter green zone first (Dashboard → Setup).";
            bool anyRoute = Enumerable.Range(0, Spawns).Any(i => c.Str("Route" + i) != "");
            if (!anyRoute && c.Str("ReturnPath") == "" && c.Str("ApproachKey") == "")
                return "Record a walk-back route first (Dashboard → Setup), so the macro can get back to the line.";
            for (int i = 0; i < Spawns; i++)
                try { RouteRecorder.Parse(c.Str("Route" + i)); }
                catch (Exception ex) { return $"Spawn {i + 1}: {ex.Message}"; }
        }
        else if (c.Str("BonusColor") == "")
            return "Calibrate the purple x2 prompt first (Dashboard → Setup).";
        return null;
    }

    public void Reset()
    {
        lock (_statLock)
        {
            _fails = _throws = _misses = _retries = _bonuses = _bonusMisses = _walks = 0;
            _lastSpawn = -1; _lastMatch = 0;
            _lastBonus = null; _cycleStart = null;
            _gaps.Clear(); _cycles.Clear();
            _phase = Phase.Training; _cycle = 1; _cycleOk = _totalFailed = _purchases = 0; _trainedSecs = 0; _shopDone = false; _bars = 0; _cycleBegan = DateTime.Now; _cycleSecs.Clear();
            _phaseStart = _trainStart = DateTime.Now; _lastUpgrade = "—";
        }
    }

    public void Step(Engine e, int mode)
    {
        e.AllowBackground = mode == 1 && e.Cfg.Bool("BackgroundMode");
        if (mode == 0) ThrowStep(e);
        else if (mode == 1) TrainStep(e);
        else ProgressionStep(e);
    }

    // ------------------------------------------------------------ dashboard

    public IReadOnlyList<Stat> Stats(int mode)
    {
        lock (_statLock)
        {
            if (mode == 0)
            {
                int attempts = _throws + _misses;
                return new Stat[]
                {
                    new("Throws", _throws.ToString(), "Throws sent and confirmed"),
                    new("Success rate", attempts == 0 ? "—" : $"{_throws * 100 / attempts}%", "Throws ÷ (throws + meter misses)"),
                    new("Meter misses", _misses.ToString(), "Meter didn't show or green was never reached in time"),
                    new("Click retries", _retries.ToString(), "Clicks the game didn't take, sent again"),
                    new("Walk-backs", _walks.ToString(), "Routes replayed back to the line"),
                    new("Spawn", _lastSpawn < 0 ? "—" : $"{_lastSpawn + 1}" + (_lastMatch > 0 ? $" ({_lastMatch}% match)" : ""), "Spawn used for the last walk-back"),
                };
            }
            if (mode == 2) return ProgressionStats();
            return new Stat[]
            {
                new("x2 bonuses", _bonuses.ToString(), "Prompts clicked"),
                new("Missed", _bonusMisses.ToString(), "Prompts still showing after two clicks"),
                new("Avg gap", _gaps.Count == 0 ? "—" : $"{_gaps.Average():0.0} s", "Measured time between prompts"),
                new("Last bonus", _lastBonus is { } t ? $"{(DateTime.Now - t).TotalSeconds:0} s ago" : "—"),
            };
        }
    }

    public (string Label, double[] Values) Series(int mode)
    {
        lock (_statLock)
            return mode == 1 ? ("Seconds between x2 prompts (recent)", _gaps.ToArray()) : ("Seconds per throw (recent)", _cycles.ToArray());
    }

    public IReadOnlyList<Stat> Summary(SettingsStore c, int mode)
    {
        if (mode == 0)
        {
            int routes = Enumerable.Range(0, Spawns).Count(i => c.Str("Route" + i) != "");
            return new Stat[]
            {
                new("Throw button", c.Str("ThrowKey")),
                new("Spawn", c.Bool("AutoDetectSpawn") ? $"Auto (picked: {c.Int("Spawn") + 1})" : $"{c.Int("Spawn") + 1}"),
                new("Routes recorded", $"{routes} of {Spawns}"),
                new("Wait after throw", c.Str("AfterThrowDelay") + " ms"),
                new("Meter detection", c.Str("MeterMode") == "pixel" ? (c.Str("FrameColor") != "" ? "Pixel + frame check" : "Pixel") : "Timed"),
            };
        }
        if (mode == 2)
        {
            int s = SpawnIndex(c);
            return new Stat[]
            {
                new("Cycle", $"Train {c.Int("TrainMinutes")} min → {c.Int("ThrowsPerCycle")} throws (max {c.Int("ThrowPhaseMinutes")} min)"),
                new("Spawn", $"{s + 1} — routes {new[] { "Route", "BarToLine", "LineToShop", "ShopToBar" }.Count(r => c.Str(r + s) != "")} of 4"),
                new("Upgrades", c.Bool("AutoUpgrade") ? $"every {c.Int("UpgradeEveryCycles")} cycle(s), order {c.Str("UpgradeOrder")}" : "Off"),
                new("If throws keep failing", c.Str("FailureAction")),
            };
        }
        return new Stat[]
        {
            new("Background", c.Bool("BackgroundMode") ? "On — keep using your PC" : "Off — Roblox must stay in front"),
            new("Look every", c.Str("TrainPollMs") + " ms"),
            new("Wait after click", c.Str("BonusCooldown") + " ms"),
        };
    }

    // ------------------------------------------------------------ calibration (UI thread)

    static void CalibrateMeter(Engine e) => CapturePoint(e, "Pixel", "Meter green zone");
    static void CalibrateFrame(Engine e) => CapturePoint(e, "Frame", "Meter frame");

    static void CalibrateBonus(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.Set("BonusColor", Screen.ToHex(color));
        e.Log(LogLevel.Success, $"x2 prompt colour saved ({Screen.ToHex(color)}).");
    }

    /// Starts or stops recording route `prefix` for the current spawn. Only the walk-back route takes a
    /// fingerprint, because that's where you stand right after spawning.
    void ToggleRecording(Engine e, string prefix, bool fingerprint)
    {
        var c = e.Cfg;
        int spawn = SpawnIndex(c);
        if (!_recorder.Recording)
        {
            var note = "";
            if (fingerprint)
            {
                var print = Fingerprint.CaptureRoblox(e);   // what spawn N looks like, for auto-detect
                c.SetNoSave("Print" + spawn, Fingerprint.Encode(print));
                if (print.Length == 0) note = " (Roblox wasn't visible, so this spawn can't be auto-detected.)";
            }
            _recorder.Start();
            _recordingRoute = prefix;
            e.Log(LogLevel.Info, $"Recording {prefix} for spawn {spawn + 1}. Click into Roblox, walk the route, then stop recording.{note}");
            return;
        }
        var route = _recorder.Stop();
        var key = (_recordingRoute ?? prefix) + spawn;
        _recordingRoute = null;
        if (route.Count == 0) { e.Log(LogLevel.Warning, "Nothing recorded: no movement keys were pressed. Try again."); return; }
        c.Set(key, RouteRecorder.Serialize(route));
        e.Log(LogLevel.Success, $"{key[..^1]} for spawn {spawn + 1} saved ({RouteRecorder.Describe(route)}).");
    }

    // ------------------------------------------------------------ throw mode

    void ThrowStep(Engine e)
    {
        var c = e.Cfg;
        _cycleStart ??= DateTime.Now;
        if (Throw(e))
        {
            lock (_statLock)
            {
                _throws++; _fails = 0;
                _cycles.Add((DateTime.Now - _cycleStart.Value).TotalSeconds);
                if (_cycles.Count > 30) _cycles.RemoveAt(0);
            }
            _cycleStart = null;
            e.Log(LogLevel.Info, $"Throw {_throws} done. Walking back...");
            WalkBack(e);
        }
        else
        {
            lock (_statLock) { _misses++; _fails++; }
            e.Log(LogLevel.Warning, $"Meter not seen in time ({_fails}/{c.Int("MaxFailures")}).");
            if (_fails >= c.Int("MaxFailures"))
            {
                _fails = 0;
                e.AutoPause("Paused after too many misses. Check the spawn, its route and the meter calibration, then resume.");
            }
            else if (_fails == 2)
                WalkBack(e);   // maybe we're not on the line: try the walk once more before giving up
        }
        e.Wait(W(c, "BetweenThrowsDelay"));
    }

    /// True if a throw went out; false if the meter never showed or the cursor never reached green.
    bool Throw(Engine e)
    {
        var c = e.Cfg;
        if (c.Str("StartKey") != "") e.Tap(c.Str("StartKey"));
        if (c.Str("MeterMode") == "timed")
        {
            e.Wait(c.Int("TimedClickDelay"));
            e.Tap(c.Str("ThrowKey"));
        }
        else
        {
            if (!WaitForMeter(e) || !WaitPixel(e, false, c.Int("MeterHitTimeout"), 0)) return false;
            e.Tap(c.Str("ThrowKey"));
            if (c.Int("ConfirmThrowMs") > 0 && !MeterGone(e, c.Int("ConfirmThrowMs")))
            {
                lock (_statLock) _retries++;
                e.Log(LogLevel.Warning, "The click didn't register; trying again on the next green.");
                if (!WaitPixel(e, false, c.Int("MeterHitTimeout"), 0)) return false;
                e.Tap(c.Str("ThrowKey"));
            }
        }
        e.Wait(W(c, "AfterThrowDelay"));
        return true;
    }

    /// True once the meter has been gone for a moment (the throw went out).
    bool MeterGone(Engine e, int timeout)
    {
        var sw = Stopwatch.StartNew();
        long goneSince = -1;
        while (sw.ElapsedMilliseconds < timeout)
        {
            e.CheckState();
            var (green, frameOk) = ReadMeter(e);
            if (green || (HasFrame(e) && frameOk)) goneSince = -1;
            else if (goneSince < 0) goneSince = sw.ElapsedMilliseconds;
            else if (sw.ElapsedMilliseconds - goneSince > 250) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    /// Replays the route for the current spawn, stopping the moment the meter shows (we're on the line).
    void WalkBack(Engine e)
    {
        var c = e.Cfg;
        e.Wait(W(c, "RouteStartDelay"));
        int spawn = PickSpawn(e);
        var route = RouteRecorder.Parse(c.Str("Route" + spawn));
        lock (_statLock) { _walks++; _lastSpawn = spawn; }
        if (route.Count == 0) { e.RunPath(c.Str("ReturnPath")); return; }
        bool pixel = c.Str("MeterMode") == "pixel";
        ReplayRoute(e, route, pixel ? () => MeterVisible(e) : null);
    }

    /// Plays recorded key presses with their timing; stops early as soon as `arrived` is true.
    static void ReplayRoute(Engine e, List<RouteEvent> route, Func<bool>? arrived)
    {
        var held = new HashSet<string>();
        var sw = Stopwatch.StartNew();
        long pausedMs = 0;
        try
        {
            foreach (var ev in route)
            {
                while (sw.ElapsedMilliseconds - pausedMs < ev.Ms)
                {
                    long before = sw.ElapsedMilliseconds;
                    e.CheckState();   // blocks while paused / unfocused: don't count that time
                    pausedMs += Math.Max(0, sw.ElapsedMilliseconds - before - 5);
                    if (arrived?.Invoke() == true) return;
                    Thread.Sleep(2);
                }
                if (ev.Down) { e.HoldDown(ev.Key); held.Add(ev.Key); }
                else if (held.Remove(ev.Key)) e.HoldUp(ev.Key);
            }
        }
        finally
        {
            foreach (var k in held) e.HoldUp(k);
        }
    }

    /// The spawn whose saved thumbnail matches the current view best, if auto-detect is on and it's a good match;
    /// otherwise the spawn picked on the dashboard. Never replays a route for a spawn we don't recognise.
    int PickSpawn(Engine e)
    {
        var c = e.Cfg;
        int chosen = Math.Clamp(c.Int("Spawn"), 0, Spawns - 1);
        if (!c.Bool("AutoDetectSpawn")) return chosen;
        var now = Fingerprint.CaptureRoblox(e);
        if (now.Length == 0) return chosen;
        int best = -1, bestScore = 0;
        for (int i = 0; i < Spawns; i++)
        {
            if (c.Str("Route" + i) == "") continue;
            int score = Fingerprint.Similarity(now, Fingerprint.Decode(c.Str("Print" + i)));
            if (score > bestScore) { best = i; bestScore = score; }
        }
        lock (_statLock) _lastMatch = bestScore;
        if (best >= 0 && bestScore >= c.Int("SpawnMatchMin"))
        {
            if (best != chosen)
            {
                c.Set("Spawn", best.ToString());
                e.Log(LogLevel.Info, $"Recognised spawn {best + 1} ({bestScore}% match).");
            }
            return best;
        }
        e.Log(LogLevel.Warning, $"Couldn't recognise the spawn (best match {bestScore}%). Using spawn {chosen + 1}.");
        return chosen;
    }

    /// Holds the fallback walk key (if set) until the meter shows.
    bool WaitForMeter(Engine e)
    {
        var key = e.Cfg.Str("ApproachKey");
        if (key != "") e.HoldDown(key);
        try { return WaitPixel(e, true, e.Cfg.Int("MeterAppearTimeout"), e.Cfg.Int("SkipClickInterval")); }
        finally { if (key != "") e.HoldUp(key); }
    }

    static bool MeterVisible(Engine e)
    {
        var c = e.Cfg;
        return Screen.Match(Screen.Pixel(int.Parse(c.Str("PixelX")), int.Parse(c.Str("PixelY"))),
            Screen.ParseColor(c.Str("PixelColor")), c.Int("ColorVariation"));
    }

    static bool HasFrame(Engine e) => e.Cfg.Str("FrameColor") != "";

    /// Green point and (if calibrated) frame point in ONE screen capture: every capture costs about one display
    /// refresh (~17 ms measured in CI), so reading them separately halved the meter check rate.
    /// Frame is true when no frame is calibrated.
    static (bool Green, bool Frame) ReadMeter(Engine e)
    {
        var c = e.Cfg;
        int tol = c.Int("ColorVariation");
        int gx = int.Parse(c.Str("PixelX")), gy = int.Parse(c.Str("PixelY")), gc = Screen.ParseColor(c.Str("PixelColor"));
        if (c.Str("FrameColor") == "") return (Screen.Match(Screen.Pixel(gx, gy), gc, tol), true);
        int fx = int.Parse(c.Str("FrameX")), fy = int.Parse(c.Str("FrameY")), fc = Screen.ParseColor(c.Str("FrameColor"));
        int x0 = Math.Min(gx, fx), y0 = Math.Min(gy, fy), w = Math.Abs(gx - fx) + 1, h = Math.Abs(gy - fy) + 1;
        var buf = Screen.Capture(x0, y0, w, h, Screen.Buffer(w * h));
        return (Screen.Match(buf[(gy - y0) * w + gx - x0] & 0xFFFFFF, gc, tol), Screen.Match(buf[(fy - y0) * w + fx - x0] & 0xFFFFFF, fc, tol));
    }

    /// want=true: wait until the meter shows (green point visible, and the frame too if calibrated).
    /// want=false: wait until the moving cursor covers the green point while the meter is still up.
    /// skipEvery > 0 also clicks every skipEvery ms to get past "tap to skip/continue" screens.
    static bool WaitPixel(Engine e, bool want, int timeout, int skipEvery)
    {
        var c = e.Cfg;
        int poll = c.Int("PixelPollMs");
        var sw = Stopwatch.StartNew();
        long nextSkip = skipEvery;
        while (sw.ElapsedMilliseconds < timeout)
        {
            e.CheckState();
            var (green, frameOk) = ReadMeter(e);
            if (frameOk && green == want) return true;
            if (skipEvery > 0 && sw.ElapsedMilliseconds >= nextSkip)
            {
                e.Tap(c.Str("ThrowKey"));
                nextSkip = sw.ElapsedMilliseconds + skipEvery;
            }
            if (poll > 0) Thread.Sleep(poll); else Thread.Yield();
        }
        return false;
    }

    // ------------------------------------------------------------ train mode

    void TrainStep(Engine e)
    {
        var c = e.Cfg;
        var hwnd = e.RobloxWindow();
        if (hwnd == IntPtr.Zero) throw new InvalidOperationException("Roblox isn't running.");
        if (Native.IsIconic(hwnd))
        {
            e.Log(LogLevel.Warning, "Roblox is minimized and pauses itself. Restore it; it can sit behind other windows.");
            e.Wait(3000);
            return;
        }

        var hit = FindPrompt(e, hwnd);
        if (hit is { } p)
        {
            e.CheckState();
            Click(e, hwnd, p.X, p.Y);
            e.Wait(300);
            if (FindPrompt(e, hwnd) is { } again && Math.Abs(again.X - p.X) < 40 && Math.Abs(again.Y - p.Y) < 40)
            {
                Click(e, hwnd, again.X, again.Y);   // still there: the first click didn't land
                e.Wait(300);
                if (FindPrompt(e, hwnd) is { } stuck && Math.Abs(stuck.X - p.X) < 40 && Math.Abs(stuck.Y - p.Y) < 40)
                {
                    lock (_statLock) _bonusMisses++;
                    e.Log(LogLevel.Warning, "A x2 prompt didn't react to two clicks. If this keeps happening, recalibrate it.");
                    e.Wait(W(c, "BonusCooldown"));
                    return;
                }
            }
            string note;
            lock (_statLock)
            {
                _bonuses++;
                var now = DateTime.Now;
                note = "";
                if (_lastBonus is { } last)
                {
                    _gaps.Add((now - last).TotalSeconds);
                    if (_gaps.Count > 30) _gaps.RemoveAt(0);
                    note = $" ({_gaps[^1]:0.0} s after the last one)";
                }
                _lastBonus = now;
            }
            e.Log(LogLevel.Info, $"Clicked x2 bonus #{_bonuses}{note}.");
            e.Wait(W(c, "BonusCooldown"));
        }
        e.Wait(W(c, "TrainPollMs"));
    }

    /// Screen position of the x2 prompt, or null.
    static (int X, int Y)? FindPrompt(Engine e, IntPtr hwnd)
    {
        var c = e.Cfg;
        Native.GetClientRect(hwnd, out var cr);
        int w = cr.Right - cr.Left, h = cr.Bottom - cr.Top;
        if (w <= 0 || h <= 0) return null;
        var origin = new Native.POINT();
        Native.ClientToScreen(hwnd, ref origin);
        var buf = Screen.Buffer(w * h);
        Func<int, int, bool> skip = (_, _) => false;
        // PrintWindow makes DirectX games flicker, so only use it while Roblox is actually behind another window
        if (e.AllowBackground && !Native.ForegroundIs(e.Hub.Str("RobloxProcess")))
        {
            if (!Screen.CaptureWindow(hwnd, w, h, buf))
                throw new InvalidOperationException("Can't read Roblox in the background on this PC. Turn off \"Let me use my PC while training\".");
        }
        else
        {
            Screen.Capture(origin.X, origin.Y, w, h, buf);
            var own = e.OwnWindowRect();
            skip = (x, y) => origin.X + x >= own.Left && origin.X + x < own.Right && origin.Y + y >= own.Top && origin.Y + y < own.Bottom;
        }
        var hit = Screen.FindBlob(buf, w, h, Screen.ParseColor(c.Str("BonusColor")), c.Int("BonusVariation"), c.Int("BonusMinPixels"), skip);
        return hit is { } p ? (origin.X + p.X, origin.Y + p.Y) : null;
    }

    static void Click(Engine e, IntPtr hwnd, int x, int y)
    {
        void Do()
        {
            Input.MoveTo(x, y);
            e.Wait(W(e.Cfg, "BonusHoverMs"));
            e.Tap(e.Cfg.Str("ThrowKey"));
        }
        if (e.AllowBackground && !Native.ForegroundIs(e.Hub.Str("RobloxProcess"))) e.FocusBorrow(hwnd, Do);
        else Do();
    }

    // ------------------------------------------------------------ progression mode
    // One phase runs per Step(), so stop/pause act within ~10 ms and the dashboard updates between phases.
    // A phase returns the next phase, or its own phase after AutoPause, so resuming retries it. Every phase
    // first checks whether it's already done, so after "walk there yourself and resume" nothing is replayed blindly.

    Phase _phase;
    int _cycle = 1, _cycleOk, _totalFailed, _purchases;
    DateTime _phaseStart = DateTime.Now, _trainStart = DateTime.Now;
    double _trainedSecs;
    int _bars;
    DateTime _cycleBegan = DateTime.Now;
    readonly List<double> _cycleSecs = new();
    string _lastUpgrade = "—";
    bool _shopDone;
    (int TrainSecs, int ThrowTarget, int ThrowMaxSecs, int Every, bool Upgrades) _plan = (300, 20, 600, 1, true);

    static string Describe(Phase p) => p switch
    {
        Phase.Training => "Training",
        Phase.StoppingTraining => "Stopping training",
        Phase.MovingToThrowLine => "Walking to the throw line",
        Phase.Throwing => "Throwing",
        Phase.MovingToShop => "Walking to the shop",
        Phase.Upgrading => "Buying upgrades",
        Phase.UpgradingBar => "Upgrading the bar",
        _ => "Walking back to the bar",
    };

    bool UpgradeThisCycle => _plan.Upgrades && _cycle % _plan.Every == 0;

    void ProgressionStep(Engine e)
    {
        var c = e.Cfg;
        _plan = (c.Int("TrainMinutes") * 60, c.Int("ThrowsPerCycle"), c.Int("ThrowPhaseMinutes") * 60, c.Int("UpgradeEveryCycles"), c.Bool("AutoUpgrade"));
        var prev = _phase;
        var next = prev switch
        {
            Phase.Training => Train(e),
            Phase.StoppingTraining => StopTraining(e),
            Phase.MovingToThrowLine => GoToLine(e),
            Phase.Throwing => ThrowOnce(e),
            Phase.MovingToShop => GoToShop(e),
            Phase.Upgrading => BuyUpgrades(e),
            Phase.UpgradingBar => UpgradeBar(e),
            _ => ReturnToBar(e),
        };
        if (next == prev) return;
        lock (_statLock)
        {
            if (prev == Phase.Training) _trainedSecs += (DateTime.Now - _trainStart).TotalSeconds;
            if (next == Phase.Training)
            {
                _cycleSecs.Add((DateTime.Now - _cycleBegan).TotalSeconds);
                _cycleBegan = DateTime.Now;
                _cycle++;
                _cycleOk = 0;
                _trainStart = DateTime.Now;
            }
            if (next is Phase.Upgrading or Phase.UpgradingBar) _shopDone = false;
            _phase = next;
            _phaseStart = DateTime.Now;
        }
        e.Log(LogLevel.Info, $"Cycle {_cycle}: {Describe(next)}.");
        e.Wait(W(c, "PhasePauseMs"));
    }

    Phase Pause(Engine e, string msg)
    {
        e.AutoPause(msg);
        return _phase;
    }

    // ---- screen checks (a calibrated point showing its calibrated colour)

    static bool PointVisible(Engine e, string p)
    {
        var c = e.Cfg;
        if (c.Str(p + "Color") == "") return false;
        return Screen.Match(Screen.Pixel(int.Parse(c.Str(p + "X")), int.Parse(c.Str(p + "Y"))), Screen.ParseColor(c.Str(p + "Color")), c.Int("ColorVariation"));
    }

    static bool WaitFor(Engine e, Func<bool> condition, int timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeout)
        {
            e.CheckState();
            if (condition()) return true;
            Thread.Sleep(10);
        }
        return condition();
    }

    static void ClickPoint(Engine e, string p)
    {
        Input.MoveTo(int.Parse(e.Cfg.Str(p + "X")), int.Parse(e.Cfg.Str(p + "Y")));
        e.Wait(60);
        e.Tap(e.Cfg.Str("ThrowKey"));
    }

    static List<RouteEvent> RouteFor(Engine e, string name) => RouteRecorder.Parse(e.Cfg.Str(name + SpawnIndex(e.Cfg)));

    // ---- phases

    /// At the bar: make sure training runs, then train for the set time (clicking x2 prompts if calibrated).
    Phase Train(Engine e)
    {
        var c = e.Cfg;
        if (!EnsureTraining(e))
            return Pause(e, $"Training didn't start, so you're probably not at the pull-up bar (spawn {SpawnIndex(c) + 1}). Walk there and resume.");
        var lastCheck = DateTime.Now;
        while ((DateTime.Now - _trainStart).TotalSeconds < _plan.TrainSecs)
        {
            if (c.Str("BonusColor") != "") TrainStep(e);   // looks for and clicks the x2 prompt, waits the poll interval
            else e.Wait(W(c, "TrainPollMs"));
            if ((DateTime.Now - lastCheck).TotalSeconds >= 10)
            {
                lastCheck = DateTime.Now;
                if (!EnsureTraining(e)) return Pause(e, "Training stopped unexpectedly and couldn't be restarted. Check the game and resume.");
            }
        }
        return Phase.StoppingTraining;
    }

    bool EnsureTraining(Engine e)
    {
        var c = e.Cfg;
        if (PointVisible(e, "Stop")) return true;
        if (c.Str("StartTrainingKey") == "") return WaitFor(e, () => PointVisible(e, "Stop"), c.Int("ArrivalTimeoutMs"));
        for (int i = 0; i < 2; i++)
        {
            e.Tap(c.Str("StartTrainingKey"));
            if (WaitFor(e, () => PointVisible(e, "Stop"), c.Int("ArrivalTimeoutMs"))) return true;
        }
        return false;
    }

    Phase StopTraining(Engine e)
    {
        for (int i = 0; i < 2 && PointVisible(e, "Stop"); i++)
        {
            ClickPoint(e, "Stop");
            if (WaitFor(e, () => !PointVisible(e, "Stop"), 3000)) break;
        }
        return PointVisible(e, "Stop") ? Pause(e, "Couldn't stop training (the STOP button didn't react). Stop it yourself and resume.") : Phase.MovingToThrowLine;
    }

    Phase GoToLine(Engine e)
    {
        if (!MeterVisible(e)) ReplayRoute(e, RouteFor(e, "BarToLine"), () => MeterVisible(e));
        if (!WaitForMeter(e))
            return Pause(e, $"Didn't reach the throw line from the bar (spawn {SpawnIndex(e.Cfg) + 1}). Walk onto the line yourself and resume.");
        return Phase.Throwing;
    }

    /// One throw per call. Ends on the throw target or the time limit; repeated failures pause or move on (setting).
    Phase ThrowOnce(Engine e)
    {
        var c = e.Cfg;
        if (_cycleOk >= _plan.ThrowTarget || (DateTime.Now - _phaseStart).TotalSeconds >= _plan.ThrowMaxSecs)
            return Phase.MovingToShop;
        bool ok = Throw(e);
        lock (_statLock)
        {
            if (ok) { _cycleOk++; _throws++; _fails = 0; }
            else { _totalFailed++; _misses++; _fails++; }
        }
        if (ok)
        {
            e.Log(LogLevel.Info, $"Throw {_cycleOk}/{_plan.ThrowTarget} done.");
            WalkBack(e);
            return Phase.Throwing;
        }
        e.Log(LogLevel.Warning, $"Throw failed ({_fails}/{c.Int("MaxFailures")} in a row).");
        e.Wait(W(c, "RetryDelayMs"));
        if (_fails == 2) WalkBack(e);   // maybe knocked off the line: walk back once before giving up
        if (_fails < c.Int("MaxFailures")) return Phase.Throwing;
        _fails = 0;
        if (c.Str("FailureAction") == "Continue")
        {
            e.Log(LogLevel.Warning, "Too many failed throws; moving on with the cycle.");
            return Phase.MovingToShop;
        }
        return Pause(e, "Paused after too many failed throws. Check that you're on the throw line and the meter calibration, then resume.");
    }

    /// The shop is on the way from the line back to the bar, so this walk happens every cycle;
    /// the shop is only opened on upgrade cycles.
    Phase GoToShop(Engine e)
    {
        var c = e.Cfg;
        if (UpgradeThisCycle && PointVisible(e, "Shop")) return Phase.Upgrading;
        ReplayRoute(e, RouteFor(e, "LineToShop"), null);
        if (!UpgradeThisCycle) return Phase.ReturningToTraining;
        for (int i = 0; i < 2; i++)
        {
            e.Tap(c.Str("ShopKey"));
            if (WaitFor(e, () => PointVisible(e, "Shop"), c.Int("ArrivalTimeoutMs"))) return Phase.Upgrading;
        }
        return Pause(e, $"The shop didn't open, so you're probably not at it (spawn {SpawnIndex(c) + 1}). Open the shop yourself and resume.");
    }

    /// Tries each slot in priority order once per visit: skipped if its button isn't in its "buyable" colour,
    /// counted only if the button changes after the click. Never retries a slot within the same visit.
    Phase BuyUpgrades(Engine e)
    {
        var c = e.Cfg;
        if (!_shopDone)
        {
            int bought = 0;
            foreach (int n in ParseOrder(c.Str("UpgradeOrder")))
            {
                if (bought >= c.Int("MaxPurchasesPerVisit")) break;
                var slot = "Slot" + n;
                if (c.Str(slot + "Color") == "") continue;
                if (!TryBuy(e, slot, $"food shop upgrade {n}")) continue;
                bought++;
                if (c.Bool("EquipAfterBuy")) { e.Wait(500); ClickPoint(e, slot); }
                e.Wait(400);
            }
            _shopDone = true;
            if (bought == 0) e.Log(LogLevel.Info, "No upgrades bought this visit.");
        }
        return CloseMenu(e, "Shop", "Close") ? Phase.ReturningToTraining : Pause(e, "Couldn't close the shop. Close it yourself and resume.");
    }

    /// Clicks a buy button if it shows its "buyable" colour; counts it only if the button changes afterwards.
    bool TryBuy(Engine e, string point, string label)
    {
        if (!PointVisible(e, point)) { e.Log(LogLevel.Info, $"{label}: not buyable right now, skipped."); return false; }
        ClickPoint(e, point);
        if (!WaitFor(e, () => !PointVisible(e, point), 1500))
        {
            e.Log(LogLevel.Warning, $"{label}: the button didn't change after clicking, so it's not counted. Skipped for this visit.");
            return false;
        }
        lock (_statLock) { _purchases++; if (point == "BarBuy") _bars++; _lastUpgrade = $"{label} ({DateTime.Now:HH:mm})"; }
        e.Log(LogLevel.Success, $"Bought {label}.");
        return true;
    }

    static bool CloseMenu(Engine e, string window, string close)
    {
        for (int i = 0; i < 2 && PointVisible(e, window); i++)
        {
            ClickPoint(e, close);
            WaitFor(e, () => !PointVisible(e, window), 3000);
        }
        return !PointVisible(e, window);
    }

    bool BarUpgradeThisCycle(SettingsStore c) => UpgradeThisCycle && c.Bool("AutoBarUpgrade") && c.Str("BarBuyColor") != "";

    /// Walks back to the bar; Train() then confirms arrival by starting training.
    Phase ReturnToBar(Engine e)
    {
        if (!PointVisible(e, "Stop")) ReplayRoute(e, RouteFor(e, "ShopToBar"), null);
        return BarUpgradeThisCycle(e.Cfg) ? Phase.UpgradingBar : Phase.Training;
    }

    /// At the bar: open the bar menu (on-screen button if calibrated, else the key), buy the next bar
    /// if it's buyable (it replaces the old one by itself), close the menu, then train.
    Phase UpgradeBar(Engine e)
    {
        var c = e.Cfg;
        if (!_shopDone)
        {
            for (int i = 0; i < 2 && !PointVisible(e, "BarWin"); i++)
            {
                if (c.Str("BarOpenColor") != "") ClickPoint(e, "BarOpen");
                else if (c.Str("BarShopKey") != "") e.Tap(c.Str("BarShopKey"));
                WaitFor(e, () => PointVisible(e, "BarWin"), c.Int("ArrivalTimeoutMs"));
            }
            if (!PointVisible(e, "BarWin"))
                return Pause(e, $"The bar menu didn't open, so you're probably not at the bar (spawn {SpawnIndex(c) + 1}). Open it yourself and resume.");
            TryBuy(e, "BarBuy", "next bar");
            _shopDone = true;
        }
        return CloseMenu(e, "BarWin", "BarClose") ? Phase.Training : Pause(e, "Couldn't close the bar menu. Close it yourself and resume.");
    }

    IReadOnlyList<Stat> ProgressionStats()   // called under _statLock
    {
        var now = DateTime.Now;
        double trained = (now - _trainStart).TotalSeconds;
        bool training = _phase == Phase.Training;
        double avgThrow = _cycles.Count > 0 ? _cycles.Average() : 20;
        int throwsLeft = Math.Max(0, _plan.ThrowTarget - _cycleOk);
        string eta;
        if (!_plan.Upgrades) eta = "Off";
        else if (_phase is Phase.MovingToShop or Phase.Upgrading or Phase.UpgradingBar) eta = "Now";
        else
        {
            // rest of this cycle, plus whole cycles until the next upgrade cycle
            double secs = (training ? Math.Max(0, _plan.TrainSecs - trained) : 0) + throwsLeft * avgThrow;
            int skip = (_plan.Every - _cycle % _plan.Every) % _plan.Every;
            secs += skip * (_plan.TrainSecs + _plan.ThrowTarget * avgThrow);
            eta = "≈ " + Clock(secs);
        }
        return new Stat[]
        {
            new("Phase", Describe(_phase), "What the macro is doing now"),
            new("Training left", training ? Clock(Math.Max(0, _plan.TrainSecs - trained)) : "—", "Time left in this training phase",
                training ? trained / _plan.TrainSecs : null),
            new("Throwing", $"{_cycleOk} / {_plan.ThrowTarget}", "Successful throws this cycle", (double)_cycleOk / _plan.ThrowTarget),
            new("Successful throws", _throws.ToString(), "All cycles"),
            new("Failed throws", _totalFailed.ToString(), "All cycles"),
            new("Cycle", _cycle.ToString()),
            new("Upgrades bought", _purchases.ToString(), "Purchases confirmed by the button changing"),
            new("Bars bought", _bars.ToString(), "Pull-up bar purchases confirmed by the button changing"),
            new("Avg cycle", _cycleSecs.Count == 0 ? "—" : Clock(_cycleSecs.Average()), "Measured over completed cycles"),
            new("Last upgrade", _lastUpgrade),
            new("Next shop visit", eta, "Estimate from the training time and your measured time per throw"),
            new("Time trained", Clock(_trainedSecs + (training ? trained : 0)), "All cycles"),
        };
    }

    static string Clock(double secs)
    {
        var t = TimeSpan.FromSeconds(secs);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }
}
