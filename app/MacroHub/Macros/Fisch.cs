using System.Diagnostics;

namespace MacroHub.Macros;

/// Fisch (Roblox). One cycle: cast (hold, release) → wait for the bite, clicking SHAKE buttons → reel minigame
/// (keep the dark-grey fish line inside the white control bar: hold = bar moves right, release = it drifts left)
/// → result from the progress bar → repeat. Mechanics per fisch.wiki (Sept–Nov 2026).
/// Everything on screen is calibrated by the user; nothing assumes a resolution.
public sealed class Fisch : IGameMacro
{
    public string Id => "Fisch";
    public string Name => "Fisch";
    public string Game => "Roblox";
    public string Category => "Fishing";
    public string Glyph => "";   // flag/marker-style glyph: the bobber
    public string Description => "Casts, clicks SHAKE, and plays the reel minigame by tracking the fish and the control bar.";
    public string[] Modes { get; } = { "Fish" };
    public string[] ModeHelp { get; } =
    {
        "Equip your rod, stand facing water, do the setup steps (start a reel to calibrate it), then start.",
    };

    public IReadOnlyList<SettingDef> Settings { get; } = new SettingDef[]
    {
        new("Mode", "State", "Mode", "0", Hidden: true, Max: 0),

        new("ThrowKey", "Controls", "Cast / reel button", "LButton", SettingKind.Key,
            "Held to charge the cast and to push the control bar right while reeling."),
        new("EquipKey", "Controls", "Rod hotbar key", "", SettingKind.Key,
            "Pressed once at start to equip the rod (e.g. 1). Empty = the rod is already in hand."),

        new("CastHoldMs", "Cast", "Hold the cast for", "600", Min: 100, Max: 3000, Unit: "ms",
            Help: "A fixed hold gives the same cast every time. Cast power only changes distance, not luck."),

        new("BiteTimeoutMs", "Bite", "Give up waiting for a bite after", "40000", Min: 5000, Max: 180000, Unit: "ms",
            Help: "Then it reels in and casts again."),
        new("ShakeScanMs", "Bite", "Look for SHAKE every", "60", Min: 20, Max: 1000, Unit: "ms", Advanced: true),
        new("ShakeMinPixels", "Bite", "Smallest SHAKE button", "150", Min: 10, Max: 20000, Unit: "px",
            Help: "Ignores specks of the same colour.", Advanced: true),
        new("ShakeVariation", "Bite", "SHAKE colour tolerance", "6", Min: 0, Max: 255, Advanced: true),

        new("PredictMs", "Reel", "Look ahead", "150", Min: 0, Max: 500, Unit: "ms",
            Help: "Steers where the fish and bar are heading, not where they are. Raise for erratic fish, lower if the bar overshoots."),
        new("DeadZone", "Reel", "Dead zone", "2", Min: 0, Max: 20, Unit: "%",
            Help: "How far off-centre the fish may be before the macro reacts. Lower = busier but tighter."),
        new("ColorVariation", "Reel", "Reel colour tolerance", "15", Min: 0, Max: 255, Advanced: true),
        new("EndFrames", "Reel", "Frames without the bar = reel over", "12", Min: 3, Max: 120, Advanced: true),
        new("MaxReelMs", "Reel", "Max reel time", "90000", Min: 5000, Max: 600000, Unit: "ms", Advanced: true),
        new("AfterCatchMs", "Reel", "Wait after a catch", "1500", Min: 0, Max: 15000, Unit: "ms",
            Help: "Catch pop-up and animation."),

        new("ReelLeftX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ReelLeftY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ReelLeftColor", "Calibration", "", "", SettingKind.Color, Hidden: true),
        new("ReelRightX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ReelRightY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ReelRightColor", "Calibration", "", "", SettingKind.Color, Hidden: true),
        new("FishX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("FishY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("FishColor", "Calibration", "", "#434B5B", SettingKind.Color, Hidden: true),   // default: value published by the DeepFish macro
        new("BarX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("BarY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("BarColor", "Calibration", "", "#F1F1F1", SettingKind.Color, Hidden: true),   // default: value published by the DeepFish macro
        new("ProgX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ProgY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ProgColor", "Calibration", "", "", SettingKind.Color, Hidden: true),
        new("ShakeX", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ShakeY", "Calibration", "", "", SettingKind.Text, Hidden: true),
        new("ShakeColor", "Calibration", "", "#FFFFFF", SettingKind.Color, Hidden: true),   // SHAKE is plain white (DeepFish)
    };

    public IReadOnlyList<Calibration> Calibrations { get; }
    public IReadOnlyList<Picker> Pickers { get; } = Array.Empty<Picker>();

    public IReadOnlyList<Preset> Presets { get; } = new Preset[]
    {
        new("Balanced", "The defaults.", new Dictionary<string, string> { ["PredictMs"] = "150", ["DeadZone"] = "2" }),
        new("Erratic fish", "Looks further ahead for fish that change direction often.", new Dictionary<string, string> { ["PredictMs"] = "220", ["DeadZone"] = "1" }),
        new("Small control bar", "Tighter steering for low-Control rods.", new Dictionary<string, string> { ["PredictMs"] = "170", ["DeadZone"] = "0" }),
        new("Calm fish", "Less busy steering for high-Resilience rods.", new Dictionary<string, string> { ["PredictMs"] = "100", ["DeadZone"] = "4" }),
    };

    public Fisch()
    {
        int[] all = Array.Empty<int>();
        Calibration Point(string id, string prefix, string label, string help, bool optional = false) =>
            new(id, label, help, "", all, CalibrationKind.CaptureAtCursor, e => e.CaptureCursorPoint(prefix, label), c => c.Str(prefix + "Color") != "", optional);
        Calibrations = new[]
        {
            Point("left", "ReelLeft", "Reel track: left end (optional)",
                "Found automatically (30–70% across, 85.5% down the Roblox window). Only if the reel isn't detected: during a reel, hover the LEFT end of the bar's track.", optional: true),
            Point("right", "ReelRight", "Reel track: right end (optional)",
                "Only together with the left end: during a reel, hover the RIGHT end of the track.", optional: true),
            Point("bar", "Bar", "Control bar colour",
                "Preset to the game's white (#F1F1F1). Recapture only if the bar isn't seen: during a reel, hover the white bar."),
            Point("fish", "Fish", "Fish line colour",
                "Preset to the game's grey (#434B5B). Recapture only if the fish isn't seen: during a reel, hover the fish line."),
            Point("prog", "Prog", "Progress bar (optional)",
                "During a reel, hover the FILLED part of the small progress bar below, then capture. Needed to tell catches from lost fish."),
            Point("shake", "Shake", "SHAKE button colour",
                "Preset to white. Recapture only if SHAKE isn't clicked: while waiting for a bite, hover the button."),
        };
    }

    // ------------------------------------------------------------ detection + steering (pure, unit-tested)

    /// One reading of the reel strip: positions as fractions of the track (0 = left end, 1 = right end).
    public readonly record struct ReelFrame(double? Fish, double BarLeft, double BarRight)
    {
        public bool HasBar => BarRight > BarLeft;
        public bool FishInBar => HasBar && Fish is { } f && f >= BarLeft && f <= BarRight;
    }

    /// Finds the fish line (mean x of fish-coloured pixels) and the control bar (first..last bar-coloured pixel)
    /// in one captured row. The fish line sits on top of the bar, so the bar's ends are what matter.
    public static ReelFrame DetectReel(int[] row, int width, int fishColor, int barColor, int tol)
    {
        long fishSum = 0; int fishN = 0, barL = -1, barR = -1;
        for (int x = 0; x < width; x++)
        {
            int p = row[x] & 0xFFFFFF;
            if (Screen.Match(p, barColor, tol)) { if (barL < 0) barL = x; barR = x; }
            else if (Screen.Match(p, fishColor, tol)) { fishSum += x; fishN++; }
        }
        double d = Math.Max(1, width - 1);
        return new ReelFrame(fishN == 0 ? null : fishSum / (double)fishN / d, barL < 0 ? 0 : barL / d, barR < 0 ? 0 : barR / d);
    }

    /// Fraction of a captured row in the progress colour.
    public static double ProgressFraction(int[] row, int width, int color, int tol)
    {
        int n = 0;
        for (int x = 0; x < width; x++) if (Screen.Match(row[x] & 0xFFFFFF, color, tol)) n++;
        return width == 0 ? 0 : n / (double)width;
    }

    /// Hold-or-release decision. Steers on the predicted gap between fish and bar centre (both extrapolated by
    /// their measured speed), with a dead zone as hysteresis. Tuned in a physics simulation (tests).
    public sealed class ReelController
    {
        public double DeadZone = 0.02, PredictSecs = 0.15;
        double? _lastFish, _lastCenter;
        double _fishVel, _barVel;
        long _lastMs;
        bool _hold;

        public bool Decide(ReelFrame f, long nowMs)
        {
            if (f.Fish is not { } fish || !f.HasBar) return _hold;
            double center = (f.BarLeft + f.BarRight) / 2;
            if (_lastFish is { } lf && _lastCenter is { } lc && nowMs > _lastMs)
            {
                double dt = (nowMs - _lastMs) / 1000.0;
                _fishVel = 0.6 * _fishVel + 0.4 * (fish - lf) / dt;
                _barVel = 0.6 * _barVel + 0.4 * (center - lc) / dt;
            }
            _lastFish = fish; _lastCenter = center; _lastMs = nowMs;
            double err = (fish + _fishVel * PredictSecs) - (center + _barVel * PredictSecs);
            if (err > DeadZone) _hold = true;
            else if (err < -DeadZone) _hold = false;
            return _hold;
        }
    }

    // ------------------------------------------------------------ stats

    readonly object _lock = new();
    int _casts, _catches, _lost, _unknown, _perfect, _shakes, _missedShakes, _noBite;
    readonly List<double> _reelSecs = new(), _cycleSecs = new();
    string _state = "Idle", _live = "—";
    bool _equipped;

    public void Reset()
    {
        lock (_lock)
        {
            _casts = _catches = _lost = _unknown = _perfect = _shakes = _missedShakes = _noBite = 0;
            _reelSecs.Clear(); _cycleSecs.Clear();
            _state = "Idle"; _live = "—";
            _equipped = false;
        }
    }

    void SetState(string s) { lock (_lock) _state = s; }

    public IReadOnlyList<Stat> Stats(int mode)
    {
        lock (_lock)
        {
            int decided = _catches + _lost;
            return new Stat[]
            {
                new("State", _state),
                new("Live reel reading", _live, "Fish and bar position as fractions of the track, and the button"),
                new("Casts", _casts.ToString()),
                new("Catches", _catches.ToString(), "Progress bar seen full at the end (needs the progress calibration)"),
                new("Lost fish", _lost.ToString(), "Progress bar seen empty at the end"),
                new("Success rate", decided == 0 ? "—" : $"{_catches * 100 / decided}%", "Catches ÷ (catches + lost); unknown results not counted"),
                new("Result unknown", _unknown.ToString(), "Reel ended but the progress bar wasn't readable or isn't calibrated"),
                new("Perfect (as detected)", _perfect.ToString(), "Fish never seen outside the bar during the reel. Based on MacroHub's readings, not the game's"),
                new("SHAKE clicks", _shakes.ToString()),
                new("Missed SHAKEs", _missedShakes.ToString(), "Button still in the same place after two clicks"),
                new("No bite", _noBite.ToString(), "Casts that timed out waiting"),
                new("Avg reel", _reelSecs.Count == 0 ? "—" : $"{_reelSecs.Average():0.0} s"),
                new("Avg cycle", _cycleSecs.Count == 0 ? "—" : $"{_cycleSecs.Average():0.0} s", "Cast to next cast"),
            };
        }
    }

    public (string Label, double[] Values) Series(int mode)
    {
        lock (_lock) return ("Seconds per reel (recent)", _reelSecs.TakeLast(30).ToArray());
    }

    public IReadOnlyList<Stat> Summary(SettingsStore c, int mode) => new Stat[]
    {
        new("Cast", $"hold {c.Int("CastHoldMs")} ms"),
        new("Steering", $"look ahead {c.Int("PredictMs")} ms, dead zone {c.Int("DeadZone")}%"),
        new("SHAKE", c.Str("ShakeColor") != "" ? "clicked when seen" : "off (not calibrated)"),
        new("Catch / lost", c.Str("ProgColor") != "" ? "from the progress bar" : "unknown (calibrate the progress bar)"),
    };

    public string? CanStart(Engine e, int mode)
    {
        var c = e.Cfg;
        if ((c.Str("ReelLeftColor") == "") != (c.Str("ReelRightColor") == ""))
            return "Calibrate both reel track ends, or neither (then they're found automatically).";
        if (c.Str("ReelLeftColor") != "" && int.Parse(c.Str("ReelRightX")) - int.Parse(c.Str("ReelLeftX")) < 40)
            return "The reel track's right end must be well to the right of its left end. Recalibrate both ends.";
        return null;
    }

    // ------------------------------------------------------------ the fishing cycle

    public void Step(Engine e, int mode)
    {
        var c = e.Cfg;
        var cycle = Stopwatch.StartNew();
        if (!_equipped && c.Str("EquipKey") != "")
        {
            SetState("Equipping rod");
            e.Tap(c.Str("EquipKey"));
            e.Wait(600);
        }
        _equipped = true;

        SetState("Casting");
        e.HoldFor(c.Str("ThrowKey"), c.Int("CastHoldMs"));
        lock (_lock) _casts++;

        SetState("Waiting for a bite");
        if (!WaitForBite(e))
        {
            lock (_lock) _noBite++;
            e.Log(LogLevel.Warning, "No bite in time; reeling in and casting again.");
            e.Tap(c.Str("ThrowKey"));   // a click while idle on the line reels it back in
            e.Wait(1500);
            return;
        }

        SetState("Reeling");
        Reel(e);
        lock (_lock) { _cycleSecs.Add(cycle.Elapsed.TotalSeconds); if (_cycleSecs.Count > 50) _cycleSecs.RemoveAt(0); }
        SetState("After catch");
        e.Wait(c.Int("AfterCatchMs"));
    }

    /// The reel strip: the calibrated ends, or else the position other Fisch macros use (DeepFish):
    /// 30.2–69.9 % across and 85.5 % down the Roblox window, which follows any resolution.
    static (int X0, int Y, int W) Track(Engine e)
    {
        var c = e.Cfg;
        if (c.Str("ReelLeftColor") != "")
        {
            int x0 = int.Parse(c.Str("ReelLeftX")), x1 = int.Parse(c.Str("ReelRightX"));
            return (x0, (int.Parse(c.Str("ReelLeftY")) + int.Parse(c.Str("ReelRightY"))) / 2, x1 - x0 + 1);
        }
        var r = e.RobloxClientRect() ?? throw new InvalidOperationException("Roblox isn't running.");
        return AutoTrack(r.L, r.T, r.W, r.H);
    }

    public static (int X0, int Y, int W) AutoTrack(int left, int top, int w, int h) =>
        (left + (int)(w * 0.302), top + (int)(h * 0.855), Math.Max(1, (int)(w * 0.699) - (int)(w * 0.302)));

    ReelFrame ReadReel(Engine e, int[] row)
    {
        var c = e.Cfg;
        var (x0, y, w) = Track(e);
        Screen.Capture(x0, y, w, 1, row);
        return DetectReel(row, w, Screen.ParseColor(c.Str("FishColor")), Screen.ParseColor(c.Str("BarColor")), c.Int("ColorVariation"));
    }

    /// Waits until the reel minigame shows (control bar seen on the track), clicking SHAKE buttons meanwhile.
    bool WaitForBite(Engine e)
    {
        var c = e.Cfg;
        var row = new int[Track(e).W];
        bool shake = c.Str("ShakeColor") != "";
        int shakeColor = shake ? Screen.ParseColor(c.Str("ShakeColor")) : 0;
        (int X, int Y)? lastClick = null;
        int sameSpot = 0;
        var sw = Stopwatch.StartNew();
        long nextShake = 0;
        while (sw.ElapsedMilliseconds < c.Int("BiteTimeoutMs"))
        {
            e.CheckState();
            if (ReadReel(e, row).HasBar) return true;
            if (shake && sw.ElapsedMilliseconds >= nextShake)
            {
                nextShake = sw.ElapsedMilliseconds + c.Int("ShakeScanMs");
                if (e.FindInRoblox(shakeColor, c.Int("ShakeVariation"), c.Int("ShakeMinPixels"), (0.21, 0.79, 0.07, 0.88)) is { } p)
                {
                    // the button jumps after each click; still in the same place twice = the click didn't land
                    bool same = lastClick is { } l && Math.Abs(l.X - p.X) < 25 && Math.Abs(l.Y - p.Y) < 25;
                    sameSpot = same ? sameSpot + 1 : 0;
                    if (sameSpot >= 2) { lock (_lock) _missedShakes++; sameSpot = 0; }
                    Input.MoveTo(p.X, p.Y);
                    e.Tap(c.Str("ThrowKey"));
                    lastClick = p;
                    lock (_lock) _shakes++;
                    continue;
                }
            }
            Thread.Sleep(5);
        }
        return false;
    }

    /// Steers until the control bar has been gone for EndFrames readings, then reads the result.
    void Reel(Engine e)
    {
        var c = e.Cfg;
        var key = c.Str("ThrowKey");
        var ctl = new ReelController { DeadZone = c.Int("DeadZone") / 100.0, PredictSecs = c.Int("PredictMs") / 1000.0 };
        var (x0, _, w) = Track(e);
        var row = new int[w];
        bool progressKnown = c.Str("ProgColor") != "";
        var progRow = new int[w];
        double lastProgress = -1;
        int missing = 0, frames = 0, outside = 0;
        bool holding = false;
        var sw = Stopwatch.StartNew();
        try
        {
            while (sw.ElapsedMilliseconds < c.Int("MaxReelMs"))
            {
                e.CheckState();
                var f = ReadReel(e, row);
                if (!f.HasBar)
                {
                    if (++missing >= c.Int("EndFrames")) break;
                    continue;
                }
                if (missing == 0 && progressKnown)   // read progress while the reel is still up
                {
                    Screen.Capture(x0, int.Parse(c.Str("ProgY")), w, 1, progRow);
                    lastProgress = ProgressFraction(progRow, w, Screen.ParseColor(c.Str("ProgColor")), c.Int("ColorVariation"));
                }
                missing = 0;
                frames++;
                if (f.Fish != null && !f.FishInBar) outside++;
                bool hold = ctl.Decide(f, sw.ElapsedMilliseconds);
                if (hold != holding)
                {
                    if (hold) e.HoldDown(key); else e.HoldUp(key);
                    holding = hold;
                }
                lock (_lock) _live = $"fish {(f.Fish is { } fx ? $"{fx:P0}" : "?")} · bar {f.BarLeft:P0}–{f.BarRight:P0} · {(hold ? "holding" : "released")}";
            }
        }
        finally
        {
            if (holding) e.HoldUp(key);
        }

        double secs = sw.Elapsed.TotalSeconds;
        lock (_lock)
        {
            _reelSecs.Add(secs);
            if (_reelSecs.Count > 50) _reelSecs.RemoveAt(0);
            _live = "—";
            if (sw.ElapsedMilliseconds >= c.Int("MaxReelMs")) { _unknown++; }
            else if (lastProgress >= 0.85) { _catches++; if (frames > 0 && outside == 0) _perfect++; }
            else if (lastProgress >= 0 && lastProgress <= 0.15) _lost++;
            else _unknown++;
        }
        string result = lastProgress < 0 ? "result unknown (progress bar not calibrated)"
            : lastProgress >= 0.85 ? (outside == 0 ? "caught (no misses seen)" : "caught")
            : lastProgress <= 0.15 ? "lost" : $"result unknown (progress last seen at {lastProgress:P0})";
        e.Log(lastProgress <= 0.15 && lastProgress >= 0 ? LogLevel.Warning : LogLevel.Info,
            $"Reel finished in {secs:0.0} s: {result}. Fish outside the bar in {outside} of {frames} readings.");
    }
}
