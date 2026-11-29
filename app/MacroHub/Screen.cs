using System.Globalization;

namespace MacroHub;

/// Reads screen pixels (GDI BitBlt). Colours are ints 0xRRGGBB.
static class Screen
{
    static int[] _buf = Array.Empty<int>();

    // One screen DC + 1x1 memory bitmap per thread, reused for every sample: creating and deleting three GDI
    // objects per pixel was the main cost of meter polling. Released with ReleaseThreadCache().
    [ThreadStatic] static IntPtr _tScreen, _tMem, _tBmp, _tOld;

    public static int Pixel(int x, int y)
    {
        if (_tMem == IntPtr.Zero)
        {
            _tScreen = Native.GetDC(IntPtr.Zero);
            _tMem = Native.CreateCompatibleDC(_tScreen);
            _tBmp = Native.CreateCompatibleBitmap(_tScreen, 1, 1);
            _tOld = Native.SelectObject(_tMem, _tBmp);
        }
        Native.BitBlt(_tMem, 0, 0, 1, 1, _tScreen, x, y, 0x00CC0020);   // SRCCOPY
        uint bgr = Native.GetPixel(_tMem, 0, 0);                          // memory DC: fast, no compositor round trip
        return (int)(((bgr & 0xFF) << 16) | (bgr & 0xFF00) | ((bgr >> 16) & 0xFF));
    }

    public static void ReleaseThreadCache()
    {
        if (_tMem == IntPtr.Zero) return;
        Native.SelectObject(_tMem, _tOld);
        Native.DeleteObject(_tBmp);
        Native.DeleteDC(_tMem);
        Native.ReleaseDC(IntPtr.Zero, _tScreen);
        _tMem = _tScreen = _tBmp = _tOld = IntPtr.Zero;
    }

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

    /// Copies a window's client area even when it's behind other windows (not when minimized).
    /// Returns false if the window draws nothing this way (all black).
    public static bool CaptureWindow(IntPtr hwnd, int w, int h, int[] buf)
    {
        var wdc = Native.GetDC(hwnd);
        var mem = Native.CreateCompatibleDC(wdc);
        var bmp = Native.CreateCompatibleBitmap(wdc, w, h);
        try
        {
            var old = Native.SelectObject(mem, bmp);
            Native.PrintWindow(hwnd, mem, 0x1 | 0x2);   // PW_CLIENTONLY | PW_RENDERFULLCONTENT (needed for DirectX)
            Native.SelectObject(mem, old);
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            Native.GetDIBits(mem, bmp, 0, (uint)h, buf, ref bi, 0);
        }
        finally
        {
            Native.DeleteObject(bmp);
            Native.DeleteDC(mem);
            Native.ReleaseDC(hwnd, wdc);
        }
        for (int i = 0; i < w * h; i += 97)
            if ((buf[i] & 0xFFFFFF) != 0) return true;
        return false;
    }

    public static int[] Buffer(int size)
    {
        if (_buf.Length < size) _buf = new int[size];
        return _buf;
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

    /// Finds a patch of at least minPixels pixels of this colour in a captured w*h image and returns
    /// its centre (image coordinates). `skip(x, y)` = true ignores a pixel (e.g. our own window).
    public static (int X, int Y)? FindBlob(int[] buf, int w, int h, int color, int tol, int minPixels, Func<int, int, bool> skip)
    {
        if (w <= 0 || h <= 0) return null;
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
                if (n >= minPixels) return ((int)(sx / n), (int)(sy / n));
                rejected.Add((x0, y, x1, y1));
                if (rejected.Count > 50) return null;   // screen full of near-matches: wrong colour picked
            }
        return null;

        bool Usable(int x, int y) => !skip(x, y) && Match(buf[y * w + x], color, tol);
    }
}
