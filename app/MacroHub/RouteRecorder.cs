using System.Runtime.InteropServices;
using System.Windows.Input;

namespace MacroHub;

/// One movement key going down or up, at Ms after the first key press of the route.
public readonly record struct RouteEvent(string Key, bool Down, int Ms);

/// Records the movement keys you press while you walk a route (low-level keyboard hook, real keys only).
/// Must be started/stopped on the UI thread, which pumps the messages the hook needs.
public sealed class RouteRecorder
{
    static readonly HashSet<Key> Movement = new()
    {
        Key.W, Key.A, Key.S, Key.D, Key.Space, Key.LeftShift, Key.Up, Key.Down, Key.Left, Key.Right,
    };

    readonly List<RouteEvent> _events = new();
    readonly HashSet<Key> _down = new();
    readonly Native.LowLevelKeyboardProc _proc;   // kept in a field so the GC doesn't collect the callback
    IntPtr _hook;
    long _startTick = -1;

    public RouteRecorder() => _proc = Hook;

    public bool Recording => _hook != IntPtr.Zero;

    public void Start()
    {
        _events.Clear(); _down.Clear(); _startTick = -1;
        _hook = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, Native.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new InvalidOperationException("Couldn't start recording (keyboard hook refused).");
    }

    /// Stops and returns the route, releasing any key still held at the end.
    public List<RouteEvent> Stop()
    {
        if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        int end = _startTick < 0 ? 0 : (int)(Environment.TickCount64 - _startTick);
        foreach (var k in _down) _events.Add(new(k.ToString(), false, end));
        _down.Clear();
        return new List<RouteEvent>(_events);
    }

    IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            var key = KeyInterop.KeyFromVirtualKey((int)info.vkCode);
            bool injected = (info.flags & 0x10) != 0;
            int msg = wParam.ToInt32();
            bool down = msg is 0x0100 or 0x0104, up = msg is 0x0101 or 0x0105;   // WM_(SYS)KEYDOWN / UP
            if (!injected && Movement.Contains(key) && (down || up))
            {
                if (down && _down.Add(key))   // ignore auto-repeat
                {
                    if (_startTick < 0) _startTick = Environment.TickCount64;
                    _events.Add(new(key.ToString(), true, Elapsed()));
                }
                else if (up && _down.Remove(key))
                    _events.Add(new(key.ToString(), false, Elapsed()));
            }
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }

    int Elapsed() => (int)(Environment.TickCount64 - _startTick);

    // "W+0;W-850;A+900;A-1200"
    public static string Serialize(IEnumerable<RouteEvent> route) =>
        string.Join(";", route.Select(e => $"{e.Key}{(e.Down ? '+' : '-')}{e.Ms}"));

    public static List<RouteEvent> Parse(string s)
    {
        var list = new List<RouteEvent>();
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int i = part.IndexOfAny(new[] { '+', '-' });
            if (i <= 0 || !int.TryParse(part[(i + 1)..], out var ms) || ms < 0 || !Input.TryVk(part[..i], out _))
                throw new FormatException($"Damaged route step '{part}'. Record the route again.");
            list.Add(new(part[..i], part[i] == '+', ms));
        }
        return list;
    }

    public static string Describe(List<RouteEvent> route) =>
        route.Count == 0 ? "empty" : $"{route.Count(e => e.Down)} key presses, {route[^1].Ms / 1000.0:0.0} s";
}
