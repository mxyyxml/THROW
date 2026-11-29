using System.Diagnostics;

namespace MacroHub.Macros;

/// Throw Food For Animals (Roblox).
/// Throw: wait for the power meter, click when the cursor reaches the green zone (PERFECT), confirm the throw went
///        out, then walk back to the line by replaying the route recorded for your spawn. The spawn (one of 5 plots)
///        is recognised from a thumbnail taken when the route was recorded; the walk stops the moment the meter shows.
/// Train: stand on the pull-up bar (reps are automatic) and click the purple x2 prompt whenever it shows.
///        Can run while you use the PC: it reads Roblox in the background and only switches to it to click.
public sealed class ThrowFoodForAnimals : IGameMacro
{
    const int Spawns = 5;

    public string Id => "ThrowFoodForAnimals";
    public string Name => "Throw Food For Animals";
    public string Game => "Throw Food For Animals (Roblox)";
    public string Category => "Simulator";
    public string Glyph => "";   // game controller
    public string Description => "PERFECT throws with automatic walk-back from any of the 5 spawns, or AFK training that clicks every x2 bonus.";
    public string[] Modes { get; } = { "Throw", "Train" };
    public string[] ModeHelp { get; } =
    {
        "Calibrate the meter, record the walk-back route for your spawn, stand on the throw line and start.",
        "Stand on the pull-up bar, calibrate the purple x2 prompt, then start. You can keep using your PC.",
    };

    public IReadOnlyList<SettingDef> Settings { get; } = new SettingDef[]
    {
        new("Mode", "State", "Mode", "0", Hidden: true, Max: 1),
        new("Spawn", "State", "Spawn", "0", Hidden: true, Max: Spawns - 1),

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
    };

    public IReadOnlyList<Calibration> Calibrations { get; }

    public IReadOnlyList<Picker> Pickers { get; } = new Picker[]
    {
        new("Spawn", "Spawn", new[] { "1", "2", "3", "4", "5" }, 0,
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

    public ThrowFoodForAnimals()
    {
        Calibrations = new Calibration[]
        {
            new("meter", "Meter green zone",
                "Stand on the throw line so the meter shows. Hover the middle of the green zone where the moving cursor ISN'T, then capture.",
                "CalibrateMeterKey", 0, CalibrationKind.CaptureAtCursor, CalibrateMeter, c => c.Str("PixelColor") != ""),
            new("frame", "Meter frame (optional)",
                "Hover a part of the meter that never changes colour (its outline or background), then capture. Makes throw detection stricter.",
                "", 0, CalibrationKind.CaptureAtCursor, CalibrateFrame, c => c.Str("FrameColor") != "", Optional: true),
            new("route", "Walk-back route",
                "Stand where you spawn after a throw. Start recording, click into Roblox, walk to the throw line, then stop recording.",
                "RecordRouteKey", 0, CalibrationKind.Toggle, ToggleRecording,
                c => c.Str(RouteKey(c)) != "" || c.Str("ReturnPath") != "", IsActive: () => _recorder.Recording),
            new("bonus", "Purple x2 prompt",
                "Stand on the pull-up bar. When the purple x2 prompt shows, hover its purple area, then capture.",
                "CalibrateBonusKey", 1, CalibrationKind.CaptureAtCursor, CalibrateBonus, c => c.Str("BonusColor") != ""),
        };
    }

    static string RouteKey(SettingsStore c) => "Route" + Math.Clamp(c.Int("Spawn"), 0, Spawns - 1);

    public string? CanStart(Engine e, int mode)
    {
        var c = e.Cfg;
        if (_recorder.Recording) return "Finish recording the route first.";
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
        }
    }

    public void Step(Engine e, int mode)
    {
        e.AllowBackground = mode == 1 && e.Cfg.Bool("BackgroundMode");
        if (mode == 0) ThrowStep(e);
        else TrainStep(e);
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
            return mode == 0 ? ("Seconds per throw (recent)", _cycles.ToArray()) : ("Seconds between x2 prompts (recent)", _gaps.ToArray());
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
        return new Stat[]
        {
            new("Background", c.Bool("BackgroundMode") ? "On — keep using your PC" : "Off — Roblox must stay in front"),
            new("Look every", c.Str("TrainPollMs") + " ms"),
            new("Wait after click", c.Str("BonusCooldown") + " ms"),
        };
    }

    // ------------------------------------------------------------ calibration (UI thread)

    static void CalibrateMeter(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.SetNoSave("PixelX", p.X.ToString());
        e.Cfg.SetNoSave("PixelY", p.Y.ToString());
        e.Cfg.Set("PixelColor", Screen.ToHex(color));
        e.Log(LogLevel.Success, $"Meter green zone saved ({p.X},{p.Y} {Screen.ToHex(color)}).");
    }

    static void CalibrateFrame(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.SetNoSave("FrameX", p.X.ToString());
        e.Cfg.SetNoSave("FrameY", p.Y.ToString());
        e.Cfg.Set("FrameColor", Screen.ToHex(color));
        e.Log(LogLevel.Success, $"Meter frame saved ({p.X},{p.Y} {Screen.ToHex(color)}).");
    }

    static void CalibrateBonus(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.Set("BonusColor", Screen.ToHex(color));
        e.Log(LogLevel.Success, $"x2 prompt colour saved ({Screen.ToHex(color)}).");
    }

    void ToggleRecording(Engine e)
    {
        var c = e.Cfg;
        int spawn = c.Int("Spawn");
        if (!_recorder.Recording)
        {
            var print = Fingerprint.CaptureRoblox(e);   // what spawn N looks like, for auto-detect
            c.SetNoSave("Print" + spawn, Fingerprint.Encode(print));
            _recorder.Start();
            e.Log(LogLevel.Info, $"Recording the route for spawn {spawn + 1}. Click into Roblox, walk to the throw line, then stop recording."
                + (print.Length == 0 ? " (Roblox wasn't visible, so this spawn can't be auto-detected.)" : ""));
            return;
        }
        var route = _recorder.Stop();
        if (route.Count == 0) { e.Log(LogLevel.Warning, "Nothing recorded: no movement keys were pressed. Try again."); return; }
        c.Set("Route" + spawn, RouteRecorder.Serialize(route));
        e.Log(LogLevel.Success, $"Route for spawn {spawn + 1} saved ({RouteRecorder.Describe(route)}).");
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
        e.Wait(c.Int("BetweenThrowsDelay"));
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
        e.Wait(c.Int("AfterThrowDelay"));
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
            if (MeterVisible(e) || (HasFrame(e) && FrameVisible(e))) goneSince = -1;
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
        e.Wait(c.Int("RouteStartDelay"));
        int spawn = PickSpawn(e);
        var route = RouteRecorder.Parse(c.Str("Route" + spawn));
        lock (_statLock) { _walks++; _lastSpawn = spawn; }
        if (route.Count == 0) { e.RunPath(c.Str("ReturnPath")); return; }

        bool pixel = c.Str("MeterMode") == "pixel";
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
                    if (pixel && MeterVisible(e)) return;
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

    static bool FrameVisible(Engine e)
    {
        var c = e.Cfg;
        return Screen.Match(Screen.Pixel(int.Parse(c.Str("FrameX")), int.Parse(c.Str("FrameY"))),
            Screen.ParseColor(c.Str("FrameColor")), c.Int("ColorVariation"));
    }

    /// want=true: wait until the meter shows (green point visible, and the frame too if calibrated).
    /// want=false: wait until the moving cursor covers the green point while the meter is still up.
    /// skipEvery > 0 also clicks every skipEvery ms to get past "tap to skip/continue" screens.
    static bool WaitPixel(Engine e, bool want, int timeout, int skipEvery)
    {
        var c = e.Cfg;
        int poll = c.Int("PixelPollMs");
        bool frame = HasFrame(e);
        var sw = Stopwatch.StartNew();
        long nextSkip = skipEvery;
        while (sw.ElapsedMilliseconds < timeout)
        {
            e.CheckState();
            bool green = MeterVisible(e);
            if (want ? green && (!frame || FrameVisible(e)) : !green && (!frame || FrameVisible(e))) return true;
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
                    e.Wait(c.Int("BonusCooldown"));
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
            e.Wait(c.Int("BonusCooldown"));
        }
        e.Wait(c.Int("TrainPollMs"));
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
        if (e.AllowBackground)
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
            e.Wait(e.Cfg.Int("BonusHoverMs"));
            e.Tap(e.Cfg.Str("ThrowKey"));
        }
        if (e.AllowBackground && !Native.ForegroundIs(e.Hub.Str("RobloxProcess"))) e.FocusBorrow(hwnd, Do);
        else Do();
    }
}
