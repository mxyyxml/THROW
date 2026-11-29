using System.Diagnostics;
using System.Text.RegularExpressions;

namespace MacroHub;

public enum RunState { Stopped, Running, Paused }

sealed class StopException : Exception { }

public enum CalibrationKind { CaptureAtCursor, Toggle }

/// A setup step. CaptureAtCursor: the user hovers something and it is captured (after a countdown, or on the
/// hotkey). Toggle: press once to start (e.g. recording a route) and again to finish.
public sealed record Calibration(string Id, string Label, string Instructions, string HotkeySetting, int[] ForModes,
    CalibrationKind Kind, Action<Engine> Run, Func<SettingsStore, bool> IsDone, bool Optional = false, Func<bool>? IsActive = null);

/// A row of buttons that picks one value of a setting (e.g. which spawn you're on).
public sealed record Picker(string Label, string SettingKey, string[] Options, int[] ForModes, string Help = "");

/// A real, tracked number shown on the dashboard.
public sealed record Stat(string Label, string Value, string Hint = "", double? Progress = null);

/// Named set of setting values the user can apply in Settings.
public sealed record Preset(string Name, string Description, IReadOnlyDictionary<string, string> Values);

/// What every game macro provides. Step() runs one loop iteration on the worker thread.
public interface IGameMacro
{
    string Id { get; }
    string Name { get; }
    string Game { get; }
    string Category { get; }
    string Glyph { get; }            // Segoe icon glyph for the library card
    string Description { get; }
    string[] Modes { get; }
    string[] ModeHelp { get; }
    IReadOnlyList<SettingDef> Settings { get; }
    IReadOnlyList<Calibration> Calibrations { get; }
    IReadOnlyList<Picker> Pickers { get; }
    IReadOnlyList<Preset> Presets { get; }
    string? CanStart(Engine e, int mode);
    void Reset();
    void Step(Engine e, int mode);
    IReadOnlyList<Stat> Stats(int mode);
    IReadOnlyList<Stat> Summary(SettingsStore c, int mode);
    (string Label, double[] Values) Series(int mode);
}

/// Runs the active macro on one background thread. Stop/pause take effect within ~10 ms, held keys are
/// always released, and nothing is sent while Roblox isn't focused (unless a step allows background work).
public sealed class Engine
{
    volatile RunState _state = RunState.Stopped;
    Thread? _worker;
    readonly object _lock = new();
    readonly List<string> _held = new();

    public RunState State => _state;
    public IGameMacro? Macro { get; set; }
    public SettingsStore Cfg { get; set; } = null!;
    public SettingsStore Hub { get; set; } = null!;
    public int Mode { get; set; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? StoppedAt { get; private set; }

    /// Status display only: the macro is blocked because Roblox isn't the focused window.
    public bool WaitingForFocus { get; private set; }

    /// Status display only: why the last run stopped, if it was an error (cleared on Start).
    public string? LastError { get; private set; }
    public IntPtr OwnWindow { get; set; }

    /// Set by a macro step that can work while Roblox is in the background (it borrows focus to click).
    public bool AllowBackground { get; set; }

    public event Action? StateChanged;
    public event Action<LogLevel, string>? Logged;

    public bool IsWorkerAlive => _worker?.IsAlive == true;

    public bool Start()
    {
        if (_state != RunState.Stopped || Macro == null) return false;
        var err = Macro.CanStart(this, Mode);
        if (err != null) { Log(LogLevel.Warning, err); return false; }
        if (!WaitForWorker()) { Log(LogLevel.Error, "The previous run is still finishing. Try again in a moment."); return false; }
        LastError = null;
        Macro.Reset();
        AllowBackground = false;
        StartedAt = DateTime.Now; StoppedAt = null;
        SetState(RunState.Running, LogLevel.Success, $"Started ({Macro.Modes[Mode]} mode).");
        var macro = Macro;
        _worker = new Thread(() => Loop(macro)) { IsBackground = true, Name = "macro", Priority = ThreadPriority.AboveNormal };
        _worker.Start();
        return true;
    }

    public void Stop(string msg = "Stopped.")
    {
        if (_state == RunState.Stopped) return;
        SetState(RunState.Stopped, LogLevel.Info, msg);
        ReleaseAll();
    }

    /// Stops and lets go of every key and mouse button the macro could have pressed.
    public void EmergencyStop()
    {
        if (_state != RunState.Stopped) SetState(RunState.Stopped, LogLevel.Warning, "Emergency stop.");
        ReleaseAll();
        foreach (var k in new[] { "W", "A", "S", "D", "Space", "LeftShift", "Up", "Down", "Left", "Right", "LButton", "RButton", "MButton" })
            if (Input.IsDown(k)) Input.Up(k);
    }

    public async Task Restart()
    {
        Stop("Restarting...");
        await Task.Run(() => WaitForWorker());
        Start();
    }

    public bool WaitForWorker() => _worker == null || _worker.Join(2000);

    public void TogglePause()
    {
        if (_state == RunState.Running) SetState(RunState.Paused, LogLevel.Info, "Paused.");
        else if (_state == RunState.Paused) SetState(RunState.Running, LogLevel.Info, "Resumed.");
    }

    public void AutoPause(string msg) => SetState(RunState.Paused, LogLevel.Warning, msg);

    void SetState(RunState s, LogLevel level, string msg)
    {
        _state = s;
        if (s == RunState.Stopped) StoppedAt = DateTime.Now;
        StateChanged?.Invoke();
        Log(level, msg);
    }

    public void Log(LogLevel level, string m) => Logged?.Invoke(level, m);
    public void Msg(string m) => Log(LogLevel.Info, m);

    void Loop(IGameMacro macro)
    {
        try { while (true) macro.Step(this, Mode); }
        catch (StopException) { }
        catch (Exception e)
        {
            LastError = e.Message;
            Log(LogLevel.Error, $"{e.GetType().Name}: {e.Message}");
            if (_state != RunState.Stopped) SetState(RunState.Stopped, LogLevel.Error, "Stopped because of an error.");
        }
        finally { ReleaseAll(); }
    }

    // ------------------------------------------------------------ API for macros

    public void Wait(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            CheckState();
            Thread.Sleep((int)Math.Clamp(ms - sw.ElapsedMilliseconds, 1, 10));
        }
        CheckState();
    }

    /// Throws when stopped. While paused or Roblox is unfocused it lets go of held keys,
    /// waits, then presses them again so a walk carries on where it was.
    public void CheckState()
    {
        if (_state == RunState.Stopped) throw new StopException();
        if (_state == RunState.Running && RobloxFocused()) return;
        string[] keys;
        lock (_lock) keys = _held.ToArray();
        foreach (var k in keys) Input.Up(k);
        bool told = false;
        try
        {
            while (true)
            {
                Thread.Sleep(50);
                if (_state == RunState.Stopped) throw new StopException();
                if (_state == RunState.Running && RobloxFocused()) break;
                WaitingForFocus = _state == RunState.Running;
                if (WaitingForFocus && !told) { Log(LogLevel.Warning, "Waiting for the Roblox window to be focused..."); told = true; }
            }
        }
        finally { WaitingForFocus = false; }
        foreach (var k in keys) Input.Down(k);
    }

    public bool RobloxFocused() =>
        AllowBackground || !Hub.Bool("RequireRobloxFocus") || Native.ForegroundIs(Hub.Str("RobloxProcess"));

    public IntPtr RobloxWindow() => Native.FindProcessWindow(Hub.Str("RobloxProcess"));

    /// Brings Roblox to the front, runs the action, then gives focus and the cursor back.
    public void FocusBorrow(IntPtr roblox, Action action)
    {
        var prev = Native.GetForegroundWindow();
        Native.GetCursorPos(out var cursor);
        Native.ForceForeground(roblox);
        Thread.Sleep(80);   // let Roblox take focus before input arrives
        try { action(); }
        finally
        {
            Thread.Sleep(30);
            if (prev != IntPtr.Zero && prev != roblox) Native.ForceForeground(prev);
            Native.SetCursorPos(cursor.X, cursor.Y);
        }
    }

    /// Calibration helper: saves the cursor position and the colour under it as {prefix}X / Y / Color.
    public void CaptureCursorPoint(string prefix, string label)
    {
        Native.GetCursorPos(out var p);
        var color = Screen.Pixel(p.X, p.Y);
        Cfg.SetNoSave(prefix + "X", p.X.ToString());
        Cfg.SetNoSave(prefix + "Y", p.Y.ToString());
        Cfg.Set(prefix + "Color", Screen.ToHex(color));
        Log(LogLevel.Success, $"{label} saved ({p.X},{p.Y} {Screen.ToHex(color)}).");
    }

    /// Screen rectangle of the Roblox window's game area, or null if it isn't open (or is minimized).
    public (int L, int T, int W, int H)? RobloxClientRect()
    {
        var hwnd = RobloxWindow();
        if (hwnd == IntPtr.Zero || Native.IsIconic(hwnd)) return null;
        Native.GetClientRect(hwnd, out var cr);
        var o = new Native.POINT();
        Native.ClientToScreen(hwnd, ref o);
        return cr.Right - cr.Left <= 0 || cr.Bottom - cr.Top <= 0 ? null : (o.X, o.Y, cr.Right - cr.Left, cr.Bottom - cr.Top);
    }

    /// Screen position of a patch of this colour in the Roblox window (ignoring MacroHub's own window), or null.
    /// `area` limits the search to fractions of the window (left, right, top, bottom).
    public (int X, int Y)? FindInRoblox(int color, int tol, int minPixels, (double L, double R, double T, double B)? area = null)
    {
        if (RobloxClientRect() is not { } r) return null;
        var (fl, fr, ft, fb) = area ?? (0, 1, 0, 1);
        var o = new Native.POINT { X = r.L + (int)(r.W * fl), Y = r.T + (int)(r.H * ft) };
        int w = (int)(r.W * (fr - fl)), h = (int)(r.H * (fb - ft));
        if (w <= 0 || h <= 0) return null;
        var buf = Screen.Capture(o.X, o.Y, w, h, Screen.Buffer(w * h));
        var own = OwnWindowRect();
        var hit = Screen.FindBlob(buf, w, h, color, tol, minPixels,
            (x, y) => o.X + x >= own.Left && o.X + x < own.Right && o.Y + y >= own.Top && o.Y + y < own.Bottom);
        return hit is { } p ? (o.X + p.X, o.Y + p.Y) : null;
    }

    public Native.RECT OwnWindowRect()
    {
        Native.GetWindowRect(OwnWindow, out var r);
        return r;
    }

    public void Tap(string key)
    {
        if (Hub.Bool("NudgeMouse") && Input.IsMouse(key)) { Input.MoveBy(1, 0); Input.MoveBy(-1, 0); }
        Input.Down(key);
        Thread.Sleep(Hub.Int("KeyHoldMs"));   // plain sleep: the key must always come back up
        Input.Up(key);
    }

    public void HoldDown(string key)
    {
        lock (_lock) _held.Add(key);
        Input.Down(key);
    }

    public void HoldUp(string key)
    {
        Input.Up(key);
        lock (_lock) _held.Remove(key);
    }

    public int HeldCount { get { lock (_lock) return _held.Count; } }

    public void HoldFor(string key, int ms)
    {
        HoldDown(key);
        try { Wait(ms); }
        finally { HoldUp(key); }
    }

    public void ReleaseAll()
    {
        string[] keys;
        lock (_lock) { keys = _held.ToArray(); _held.Clear(); }
        foreach (var k in keys) Input.Up(k);
        if (Input.IsDown("LButton")) Input.Up("LButton");
    }

    /// Plays recorded key presses with their timing; stops early as soon as `arrived` is true.
    public void PlayRoute(List<RouteEvent> route, Func<bool>? arrived = null)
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
                    CheckState();   // blocks while paused / unfocused: don't count that time
                    pausedMs += Math.Max(0, sw.ElapsedMilliseconds - before - 5);
                    if (arrived?.Invoke() == true) return;
                    Thread.Sleep(2);
                }
                if (ev.Down) { HoldDown(ev.Key); held.Add(ev.Key); }
                else if (held.Remove(ev.Key)) HoldUp(ev.Key);
            }
        }
        finally
        {
            foreach (var k in held) HoldUp(k);
        }
    }

    /// "s:1200, a:300, wait:500" -> steps. "wait" only pauses.
    public static List<(string Key, int Ms)> ParsePath(string s)
    {
        var steps = new List<(string Key, int Ms)>();
        foreach (var raw in s.Split(','))
        {
            var item = raw.Trim();
            if (item.Length == 0) continue;
            var m = Regex.Match(item, @"^(\w+)\s*:\s*(\d{1,7})$");
            if (!m.Success || !(m.Groups[1].Value.Equals("wait", StringComparison.OrdinalIgnoreCase) || Input.TryVk(m.Groups[1].Value, out _)))
                throw new FormatException($"Bad walk step '{item}'. Use key:ms, e.g. s:1200");
            steps.Add((m.Groups[1].Value, int.Parse(m.Groups[2].Value)));
        }
        return steps;
    }

    public void RunPath(string path)
    {
        foreach (var (key, ms) in ParsePath(path))
            if (key.Equals("wait", StringComparison.OrdinalIgnoreCase)) Wait(ms);
            else HoldFor(key, ms);
    }
}
