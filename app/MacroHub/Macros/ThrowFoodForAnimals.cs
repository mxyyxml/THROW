using System.Diagnostics;

namespace MacroHub.Macros;

/// Throw Food For Animals (Roblox).
/// Throw: walk onto the line, wait for the power meter, click when the cursor hits green (PERFECT), walk back, repeat.
/// Train: stand on the pull-up bar (reps are automatic) and click the 2x bonus pop-up whenever it appears.
public sealed class ThrowFoodForAnimals : IGameMacro
{
    public string Id => "ThrowFoodForAnimals";
    public string Name => "Throw Food For Animals";
    public string Description => "Perfect throws with walk-back to the line, or AFK bar training that clicks every 2x bonus.";
    public string[] Modes { get; } = { "Throw", "Train" };
    public string[] ModeHelp { get; } =
    {
        "Stand on the throw line, show the meter, hover its green zone and press the meter calibrate key.",
        "Stand on the pull-up bar. When a 2x pop-up shows, hover it and press the bonus calibrate key.",
    };

    public IReadOnlyList<SettingDef> Settings { get; } = new SettingDef[]
    {
        new("Mode", "General", "Mode", "0", Hidden: true),
        new("ThrowKey", "Keys", "Throw / click input", "LButton", SettingKind.Key),
        new("StartKey", "Keys", "Key pressed before each throw", "", SettingKind.Key, "Optional. Leave empty if not needed."),
        new("CalibrateMeterKey", "Keys", "Calibrate meter hotkey", "F9", SettingKind.Key),
        new("CalibrateBonusKey", "Keys", "Calibrate 2x bonus hotkey", "F10", SettingKind.Key),

        new("ApproachKey", "Walk back to the line", "Walk key", "s", SettingKind.Key,
            "Held until the meter shows (you're on the line). Empty = don't walk."),
        new("ReturnPath", "Walk back to the line", "Extra walk after each throw", "", SettingKind.Path,
            "Optional fixed steps, e.g. s:1200, a:300, wait:500"),

        new("AfterThrowDelay", "Throw timing", "Wait after each throw (ms)", "2500", Help: "Food flight + catch"),
        new("BetweenThrowsDelay", "Throw timing", "Pause between throws (ms)", "500"),
        new("MeterAppearTimeout", "Throw timing", "Max wait for meter (ms)", "8000", Help: "Includes walking back"),
        new("MeterHitTimeout", "Throw timing", "Max wait for green (ms)", "4000"),
        new("SkipClickInterval", "Throw timing", "Skip-screen click every (ms)", "1000", Help: "Clicks past \"tap to continue\". 0 = off"),
        new("PixelPollMs", "Throw timing", "Meter check interval (ms)", "0", Help: "0 = as fast as possible (best for PERFECT)"),
        new("ColorVariation", "Throw timing", "Meter colour tolerance", "40", Help: "0-255"),
        new("MaxFailures", "Throw timing", "Misses before auto-pause", "5"),
        new("MeterMode", "Throw timing", "Meter detection", "pixel", SettingKind.Choice, "pixel or timed", "pixel|timed"),
        new("TimedClickDelay", "Throw timing", "Timed mode: click after (ms)", "1200"),

        new("TrainPollMs", "Train (2x bonus)", "Scan for pop-up every (ms)", "100"),
        new("BonusHoverMs", "Train (2x bonus)", "Hover before clicking (ms)", "60"),
        new("BonusCooldown", "Train (2x bonus)", "Wait after a click (ms)", "1500", Help: "Pop-ups come every ~4-6 s"),
        new("BonusVariation", "Train (2x bonus)", "Pop-up colour tolerance", "20", Help: "0-255"),
        new("BonusMinPixels", "Train (2x bonus)", "Min pop-up size (pixels)", "40", Help: "Ignores tiny specks of the same colour"),

        new("PixelX", "Calibration", "Meter X", "", SettingKind.Text, Hidden: true),
        new("PixelY", "Calibration", "Meter Y", "", SettingKind.Text, Hidden: true),
        new("PixelColor", "Calibration", "Meter colour", "", SettingKind.Color, Hidden: true),
        new("BonusColor", "Calibration", "2x pop-up colour", "", SettingKind.Color, Hidden: true),
    };

    public IReadOnlyList<Calibration> Calibrations { get; } = new Calibration[]
    {
        new("Meter green zone", "PixelColor", "CalibrateMeterKey", 0, CalibrateMeter),
        new("2x bonus pop-up colour", "BonusColor", "CalibrateBonusKey", 1, CalibrateBonus),
    };

    int _fails;
    DateTime? _lastBonus;
    readonly List<double> _gaps = new();

    public string CounterLabel(int mode) => mode == 0 ? "Throws" : "2x bonuses";

    public string? CanStart(Engine e, int mode)
    {
        var c = e.Cfg;
        if (mode == 0 && c.Str("MeterMode") == "pixel" && c.Str("PixelColor") == "")
            return $"Calibrate first: show the meter, hover its green zone, press {c.Str("CalibrateMeterKey")}.";
        if (mode == 1 && c.Str("BonusColor") == "")
            return $"Calibrate first: hover a 2x pop-up when it shows, press {c.Str("CalibrateBonusKey")}.";
        return null;
    }

    public void Reset() { _fails = 0; _lastBonus = null; _gaps.Clear(); }

    public void Step(Engine e, int mode)
    {
        if (mode == 0) ThrowStep(e);
        else TrainStep(e);
    }

    // ------------------------------------------------------------ calibration

    static void CalibrateMeter(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.SetNoSave("PixelX", p.X.ToString());
        e.Cfg.SetNoSave("PixelY", p.Y.ToString());
        e.Cfg.Set("PixelColor", Screen.ToHex(color));
        e.Msg($"Meter point {p.X},{p.Y} colour {Screen.ToHex(color)} saved.");
    }

    static void CalibrateBonus(Engine e)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        e.Cfg.Set("BonusColor", Screen.ToHex(color));
        e.Msg($"2x pop-up colour {Screen.ToHex(color)} saved.");
    }

    // ------------------------------------------------------------ throw mode

    void ThrowStep(Engine e)
    {
        var c = e.Cfg;
        if (Throw(e))
        {
            _fails = 0;
            e.AddCount("Throw done. Walking back to the line...");
            e.RunPath(c.Str("ReturnPath"));
        }
        else
        {
            _fails++;
            e.Msg($"Meter not seen in time ({_fails}/{c.Int("MaxFailures")}). Retrying.");
            if (_fails >= c.Int("MaxFailures"))
            {
                _fails = 0;
                e.AutoPause("Too many misses. Check the meter calibration and the walk key, then resume.");
            }
        }
        e.Wait(c.Int("BetweenThrowsDelay"));
    }

    /// True if a throw was sent; false if the meter never showed or the cursor never reached green.
    bool Throw(Engine e)
    {
        var c = e.Cfg;
        if (c.Str("StartKey") != "") e.Tap(c.Str("StartKey"));
        if (c.Str("MeterMode") == "timed")
            e.Wait(c.Int("TimedClickDelay"));
        else if (!WaitForMeter(e) || !WaitPixel(e, false, c.Int("MeterHitTimeout"), 0))
            return false;   // second wait: the moving cursor covers the green point
        e.Tap(c.Str("ThrowKey"));
        e.Wait(c.Int("AfterThrowDelay"));
        return true;
    }

    /// Holds the walk key until the meter shows, i.e. until we're standing on the line.
    bool WaitForMeter(Engine e)
    {
        var key = e.Cfg.Str("ApproachKey");
        if (key != "") e.HoldDown(key);
        try { return WaitPixel(e, true, e.Cfg.Int("MeterAppearTimeout"), e.Cfg.Int("SkipClickInterval")); }
        finally { if (key != "") e.HoldUp(key); }
    }

    /// Waits until the calibrated pixel matches (want=true) or stops matching (want=false).
    /// skipEvery > 0 also clicks every skipEvery ms to get past "tap to skip/continue" screens.
    static bool WaitPixel(Engine e, bool want, int timeout, int skipEvery)
    {
        var c = e.Cfg;
        int x = int.Parse(c.Str("PixelX")), y = int.Parse(c.Str("PixelY"));
        int target = Screen.ParseColor(c.Str("PixelColor")), tol = c.Int("ColorVariation"), poll = c.Int("PixelPollMs");
        var sw = Stopwatch.StartNew();
        long nextSkip = skipEvery;
        while (sw.ElapsedMilliseconds < timeout)
        {
            e.CheckState();
            if (Screen.Match(Screen.Pixel(x, y), target, tol) == want) return true;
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
        var r = e.RobloxClientRect() ?? throw new InvalidOperationException("Roblox window not found.");
        var hit = Screen.FindBlob(r.L, r.T, r.W, r.H, Screen.ParseColor(c.Str("BonusColor")),
            c.Int("BonusVariation"), c.Int("BonusMinPixels"), e.OwnWindowRect());
        if (hit is { } p)
        {
            e.CheckState();
            Input.MoveTo(p.X, p.Y);
            e.Wait(c.Int("BonusHoverMs"));
            e.Tap(c.Str("ThrowKey"));
            e.AddCount("Clicked the 2x bonus" + TimingNote() + ".");
            e.Wait(c.Int("BonusCooldown"));
        }
        e.Wait(c.Int("TrainPollMs"));
    }

    /// Measures how often pop-ups really appear, e.g. " (5.1 s since last, avg 4.9 s)".
    string TimingNote()
    {
        var now = DateTime.Now;
        string note = "";
        if (_lastBonus is { } last)
        {
            _gaps.Add((now - last).TotalSeconds);
            if (_gaps.Count > 20) _gaps.RemoveAt(0);
            note = $" ({_gaps[^1]:0.0} s since last, avg {_gaps.Average():0.0} s)";
        }
        _lastBonus = now;
        return note;
    }
}
