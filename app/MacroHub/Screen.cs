using System.Globalization;

namespace MacroHub;

/// Reads screen pixels (GDI BitBlt). Colours are ints 0xRRGGBB.
static class Screen
{
    static int[] _buf = Array.Empty<int>();

    public static int Pixel(int x, int y) => Capture(x, y, 1, 1, new int[1])[0] & 0xFFFFFF;

    /// Copies a screen rectangle into buf (row-major, w*h ints of 0xAARRGGBB).
    public static int[] Capture(int x, int y, int w, int h, int[] buf)
    {
        var screen = Native.GetDC(IntPtr.Zero);
        var mem = Native.CreateCompatibleDC(screen);
        var bmp = Native.CreateCompatibleBitmap(screen, w, h);
        try
        {
            var old = Native.SelectObject(mem, bmp);
            Native.BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020);   // SRCCOPY
            Native.SelectObject(mem, old);                              // GetDIBits needs it deselected
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            Native.GetDIBits(mem, bmp, 0, (uint)h, buf, ref bi, 0);
        }
        finally
        {
            Native.DeleteObject(bmp);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
        return buf;
    }

    public static bool Match(int a, int b, int tol)
    {
        for (int s = 0; s < 24; s += 8)
            if (Math.Abs(((a >> s) & 0xFF) - ((b >> s) & 0xFF)) > tol) return false;
        return true;
    }

    public static bool TryParseColor(string s, out int c) =>
        int.TryParse(s.Trim().TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out c) && s.Trim().TrimStart('#').Length == 6;

    public static int ParseColor(string s) => TryParseColor(s, out var c) ? c : throw new FormatException($"Bad colour '{s}'.");

    public static string ToHex(int c) => $"#{c & 0xFFFFFF:X6}";

    /// Finds a patch of at least minPixels pixels of this colour inside the rectangle and returns
    /// its centre in screen coordinates. Pixels inside `exclude` (our own window) are ignored.
    public static (int X, int Y)? FindBlob(int left, int top, int w, int h, int color, int tol, int minPixels, Native.RECT exclude)
    {
        if (w <= 0 || h <= 0) return null;
        if (_buf.Length < w * h) _buf = new int[w * h];
        Capture(left, top, w, h, _buf);
        const int R = 120;   // a pop-up is at most ~240px wide
        var rejected = new List<(int X0, int Y0, int X1, int Y1)>();
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
            {
                if (!Usable(x, y)) continue;
                if (rejected.Any(q => x >= q.X0 && x <= q.X1 && y >= q.Y0 && y <= q.Y1)) continue;
                int x0 = Math.Max(0, x - R), x1 = Math.Min(w - 1, x + R), y1 = Math.Min(h - 1, y + 2 * R);
                long sx = 0, sy = 0; int n = 0;
                for (int yy = y; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++)
                        if (Usable(xx, yy)) { sx += xx; sy += yy; n++; }
                if (n >= minPixels) return (left + (int)(sx / n), top + (int)(sy / n));
                rejected.Add((x0, y, x1, y1));
                if (rejected.Count > 50) return null;   // screen full of near-matches: wrong colour picked
            }
        return null;

        bool Usable(int x, int y)
        {
            int sx = left + x, sy = top + y;
            if (sx >= exclude.Left && sx < exclude.Right && sy >= exclude.Top && sy < exclude.Bottom) return false;
            return Match(_buf[y * w + x], color, tol);
        }
    }
}
