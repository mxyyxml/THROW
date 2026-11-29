using System.Windows;
using System.Windows.Interop;

namespace MacroHub;

/// System-wide hotkeys (they work while Roblox has focus) via RegisterHotKey.
sealed class HotkeyManager
{
    readonly IntPtr _hwnd;
    readonly Dictionary<int, Action> _actions = new();
    int _next = 1;

    public HotkeyManager(Window w)
    {
        _hwnd = new WindowInteropHelper(w).Handle;
        HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
    }

    public int Register(string key, Action action)
    {
        if (!Input.TryVk(key, out var vk)) throw new ArgumentException($"Unknown hotkey '{key}'.");
        int id = _next++;
        if (!Native.RegisterHotKey(_hwnd, id, 0x4000 /* MOD_NOREPEAT */, vk))
            throw new InvalidOperationException($"Hotkey {key} is already used by another program. Change it in Settings.");
        _actions[id] = action;
        return id;
    }

    public void Unregister(int id)
    {
        Native.UnregisterHotKey(_hwnd, id);
        _actions.Remove(id);
    }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312 && _actions.TryGetValue(wParam.ToInt32(), out var a))   // WM_HOTKEY
        {
            a();
            handled = true;
        }
        return IntPtr.Zero;
    }
}
