using System.Runtime.InteropServices;
using System.Windows.Input;

namespace MacroHub;

/// Sends normal keyboard/mouse input through SendInput. Keys go as scan codes, which Roblox reads reliably.
static class Input
{
    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shift"] = "LeftShift", ["ctrl"] = "LeftCtrl", ["control"] = "LeftCtrl", ["alt"] = "LeftAlt",
        ["esc"] = "Escape", ["enter"] = "Return",
    };

    /// Key names: LButton/RButton/MButton, single letters or digits, and WPF key names (F6, Space, Tab, Up...).
    public static bool TryVk(string name, out uint vk)
    {
        vk = 0;
        name = name.Trim();
        if (name.Length == 0) return false;
        switch (name.ToLowerInvariant())
        {
            case "lbutton": vk = 1; return true;
            case "rbutton": vk = 2; return true;
            case "mbutton": vk = 4; return true;
        }
        if (Aliases.TryGetValue(name, out var alias)) name = alias;
        if (name.Length == 1 && char.IsDigit(name[0])) name = "D" + name;
        if (name.All(char.IsDigit)) return false;   // Enum.TryParse would accept raw numbers
        if (!Enum.TryParse<Key>(name, true, out var key) || key == Key.None) return false;
        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        return vk != 0;
    }

    public static bool IsMouse(string name) => TryVk(name, out var vk) && vk is 1 or 2 or 4;

    public static bool IsDown(string name) => TryVk(name, out var vk) && (Native.GetAsyncKeyState((int)vk) & 0x8000) != 0;

    public static void Down(string name) => Send(name, true);
    public static void Up(string name) => Send(name, false);

    static void Send(string name, bool down)
    {
        if (!TryVk(name, out var vk)) throw new ArgumentException($"Unknown key '{name}'.");
        var inp = new Native.INPUT();
        if (vk is 1 or 2 or 4)
        {
            inp.type = 0;
            inp.U.mi.dwFlags = vk switch
            {
                1 => down ? 0x0002u : 0x0004u,
                2 => down ? 0x0008u : 0x0010u,
                _ => down ? 0x0020u : 0x0040u,
            };
        }
        else
        {
            inp.type = 1;
            inp.U.ki.wScan = (ushort)Native.MapVirtualKey(vk, 0);
            inp.U.ki.dwFlags = 0x0008u | (down ? 0u : 0x0002u) | (IsExtended(vk) ? 0x0001u : 0u);
        }
        Native.SendInput(1, new[] { inp }, Marshal.SizeOf<Native.INPUT>());
    }

    static bool IsExtended(uint vk) => vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E;   // PgUp..arrows, Ins, Del

    public static void MoveBy(int dx, int dy)
    {
        var inp = new Native.INPUT { type = 0 };
        inp.U.mi.dx = dx; inp.U.mi.dy = dy; inp.U.mi.dwFlags = 0x0001;
        Native.SendInput(1, new[] { inp }, Marshal.SizeOf<Native.INPUT>());
    }

    /// Puts the cursor on a screen point and wiggles it 1px so Roblox registers the hover.
    public static void MoveTo(int x, int y)
    {
        Native.SetCursorPos(x, y);
        MoveBy(1, 0);
        MoveBy(-1, 0);
    }
}
