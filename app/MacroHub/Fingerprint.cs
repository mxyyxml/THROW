namespace MacroHub;

/// A tiny greyscale thumbnail of the game view, used to recognise which spawn you are standing at.
/// 32x18 cells; each cell is the average brightness of its area. Stored as base64.
public static class Fingerprint
{
    public const int Cols = 32, Rows = 18;

    public static byte[] FromImage(int[] buf, int w, int h)
    {
        var cells = new byte[Cols * Rows];
        for (int cy = 0; cy < Rows; cy++)
            for (int cx = 0; cx < Cols; cx++)
            {
                int x0 = cx * w / Cols, x1 = Math.Max(x0 + 1, (cx + 1) * w / Cols);
                int y0 = cy * h / Rows, y1 = Math.Max(y0 + 1, (cy + 1) * h / Rows);
                long sum = 0; int n = 0;
                for (int y = y0; y < y1 && y < h; y += 2)
                    for (int x = x0; x < x1 && x < w; x += 2)
                    {
                        int p = buf[y * w + x];
                        sum += ((p >> 16) & 0xFF) * 3 + ((p >> 8) & 0xFF) * 6 + (p & 0xFF);   // ~luma x10
                        n++;
                    }
                cells[cy * Cols + cx] = (byte)(n == 0 ? 0 : sum / n / 10);
            }
        return cells;
    }

    /// 0-100: how alike two fingerprints are (100 = identical).
    public static int Similarity(byte[] a, byte[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        long diff = 0;
        for (int i = 0; i < a.Length; i++) diff += Math.Abs(a[i] - b[i]);
        return (int)Math.Round(100 - diff * 100.0 / (255.0 * a.Length));
    }

    public static string Encode(byte[] f) => Convert.ToBase64String(f);

    public static byte[] Decode(string s)
    {
        try { return s == "" ? Array.Empty<byte>() : Convert.FromBase64String(s); }
        catch (FormatException) { return Array.Empty<byte>(); }
    }

    /// Captures the Roblox client area and fingerprints it. Empty if Roblox isn't visible.
    public static byte[] CaptureRoblox(Engine e)
    {
        var hwnd = e.RobloxWindow();
        if (hwnd == IntPtr.Zero || Native.IsIconic(hwnd)) return Array.Empty<byte>();
        Native.GetClientRect(hwnd, out var cr);
        int w = cr.Right - cr.Left, h = cr.Bottom - cr.Top;
        if (w < Cols || h < Rows) return Array.Empty<byte>();
        var buf = Screen.Buffer(w * h);
        // read the screen while Roblox is in front; PrintWindow (which makes DirectX games flicker) only when it isn't
        if (Native.ForegroundIs(e.Hub.Str("RobloxProcess")) || !Screen.CaptureWindow(hwnd, w, h, buf))
        {
            var o = new Native.POINT();
            Native.ClientToScreen(hwnd, ref o);
            Screen.Capture(o.X, o.Y, w, h, buf);
        }
        return FromImage(buf, w, h);
    }
}
