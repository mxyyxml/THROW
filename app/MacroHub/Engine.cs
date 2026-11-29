using System.Diagnostics;
using System.Text.RegularExpressions;

namespace MacroHub;

public enum RunState { Stopped, Running, Paused }

sealed class StopException : Exception { }

/// A calibration the user does with a hotkey: hover something in game, press the key.
public sealed record Calibration(string Label, string SettingKey, string HotkeySetting, int ForMode, Action<Engine> Run);

/// What every game macro provides. Step() runs one loop iteration on the worker thread.
public interface IGameMacro
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    string[] Modes { get; }
    string[] ModeHelp { get; }
    IReadOnlyList<SettingDef> Settings { get; }
    IReadOnlyList<Calibration> Calibrations { get; }
    string CounterLabel(int mode);
    string? CanStart(Engine e, int mode);
    void Reset();
    void Step(Engine e, int mode);
}

/// Runs the active macro on a background thread. Stop/pause take effect within ~10 ms,
/// held keys are always released, and nothing is sent while Roblox isn't focused.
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
    public int Count { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? StoppedAt { get; private set; }
    public IntPtr OwnWindow { get; set; }

    public event Action? StateChanged;
    public event Action<string>? Message;
    public event Action? CountChanged;

    public bool Start()
    {
        if (_state != RunState.Stopped || Macro == null) return false;
        var err = Macro.CanStart(this, Mode);
        if (err != null) { Msg(err); return false; }
        WaitForWorker();
        Macro.Reset();
        Count = 0; StartedAt = DateTime.Now; StoppedAt = null;
        CountChanged?.Invoke();
        SetState(RunState.Running, "Running. Click into Roblox if it isn't focused.");
        var macro = Macro;
        _worker = new Thread(() => Loop(macro)) { IsBackground = true, Name = "macro" };
        _worker.Start();
        return true;
    }

    public void Stop(string msg = "Stopped.")
    {
        if (_state == RunState.Stopped) return;
        SetState(RunState.Stopped, msg);
        ReleaseAll();
    }

    public void WaitForWorker() => _worker?.Join(1000);

    public void TogglePause()
    {
        if (_state == RunState.Running) SetState(RunState.Paused, "Paused. Press " + Hub.Str("PauseKey") + " to resume.");
        else if (_state == RunState.Paused) SetState(RunState.Running, "Resumed.");
    }

    public void AutoPause(string msg) => SetState(RunState.Paused, msg);

    void SetState(RunState s, string? msg)
    {
        _state = s;
        if (s == RunState.Stopped) StoppedAt = DateTime.Now;
        StateChanged?.Invoke();
        if (msg != null) Msg(msg);
    }

    public void Msg(string m) => Message?.Invoke(m);

    public void AddCount(string m)
    {
        Count++;
        CountChanged?.Invoke();
        Msg(m);
    }

    void Loop(IGameMacro macro)
    {
        try { while (true) macro.Step(this, Mode); }
        catch (StopException) { }
        catch (Exception e) { SetState(RunState.Stopped, "Error: " + e.Message); }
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
        while (true)
        {
            Thread.Sleep(50);
            if (_state == RunState.Stopped) throw new StopException();
            if (_state == RunState.Running && RobloxFocused()) break;
            if (_state == RunState.Running && !told) { Msg("Waiting for the Roblox window to be focused..."); told = true; }
        }
        foreach (var k in keys) Input.Down(k);
    }

    public bool RobloxFocused() => Hub.Int("RequireRobloxFocus") == 0 || Native.ForegroundIs(Hub.Str("RobloxProcess"));

    public (int L, int T, int W, int H)? RobloxClientRect()
    {
        var hwnd = Native.FindProcessWindow(Hub.Str("RobloxProcess"));
        if (hwnd == IntPtr.Zero) return null;
        Native.GetClientRect(hwnd, out var r);
        var p = new Native.POINT();
        Native.ClientToScreen(hwnd, ref p);
        return (p.X, p.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    public Native.RECT OwnWindowRect()
    {
        Native.GetWindowRect(OwnWindow, out var r);
        return r;
    }

    public void Tap(string key)
    {
        if (Hub.Int("NudgeMouse") == 1 && Input.IsMouse(key)) { Input.MoveBy(1, 0); Input.MoveBy(-1, 0); }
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
