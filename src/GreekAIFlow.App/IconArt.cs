namespace GreekAIFlow.App;

/// <summary>
/// Draws the tray icon: a rounded square with α, at the exact size Windows asks for, so it stays sharp at any
/// display scaling. The letter comes from Windows' own font renderer; the square is drawn here, smoothed.
/// </summary>
internal static unsafe class IconArt
{
    public static readonly uint Blue = 0x2563EB, Grey = 0x8C8C8C, Amber = 0xD97706;

    public static nint Make(int size, uint rgb)
    {
        uint* glyph = stackalloc uint[size * size];
        RenderGlyph(size, glyph);
        var pixels = new uint[size * size];
        float r = size * 0.22f, inset = size >= 24 ? 1f : 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cover = SquareCoverage(x, y, size, inset, r);
                if (cover <= 0) continue;
                // Letter coverage: the glyph was drawn white on black, so any channel is its coverage.
                float g = (glyph[y * size + x] & 0xFF) / 255f;
                uint cr = (rgb >> 16) & 0xFF, cg = (rgb >> 8) & 0xFF, cb = rgb & 0xFF;
                cr = (uint)(cr + (255 - cr) * g); cg = (uint)(cg + (255 - cg) * g); cb = (uint)(cb + (255 - cb) * g);
                uint a = (uint)(cover * 255 + 0.5f);
                pixels[y * size + x] = (a << 24) | (cr << 16) | (cg << 8) | cb;
            }
        return CreateIcon(size, pixels);
    }

    /// <summary>How much of pixel (x, y) the rounded square covers, sampled 4×4 for smooth edges.</summary>
    private static float SquareCoverage(int x, int y, int size, float inset, float r)
    {
        int inside = 0;
        for (int sy = 0; sy < 4; sy++)
            for (int sx = 0; sx < 4; sx++)
            {
                float px = x + (sx + 0.5f) / 4, py = y + (sy + 0.5f) / 4;
                float lo = inset, hi = size - inset;
                if (px < lo || px > hi || py < lo || py > hi) continue;
                float cx = Math.Clamp(px, lo + r, hi - r), cy = Math.Clamp(py, lo + r, hi - r);
                float dx = px - cx, dy = py - cy;
                if (dx * dx + dy * dy <= r * r) inside++;
            }
        return inside / 16f;
    }

    private static void RenderGlyph(int size, uint* into)
    {
        nint dc = Win32.CreateCompatibleDC(0);
        var bih = new Win32.BITMAPINFOHEADER { biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint bmp = Win32.CreateDIBSection(dc, &bih, 0, &bits, 0, 0);
        nint oldBmp = Win32.SelectObject(dc, bmp);
        // ANTIALIASED_QUALITY (4): greyscale smoothing, so one channel holds the coverage.
        nint font = Win32.CreateFont(-(int)(size * 0.78f), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
        nint oldFont = Win32.SelectObject(dc, font);
        Win32.SetBkMode(dc, 1);
        Win32.SetTextColor(dc, 0xFFFFFF);
        var rect = new Win32.RECT { left = 0, top = -(int)(size * 0.06f), right = size, bottom = size };
        Win32.DrawText(dc, "α", 1, &rect, 0x1 | 0x4 | 0x20 | 0x100);   // centred, one line, no clipping
        Win32.GdiFlush();
        Buffer.MemoryCopy(bits, into, size * size * 4, size * size * 4);
        Win32.SelectObject(dc, oldFont);
        Win32.DeleteObject(font);
        Win32.SelectObject(dc, oldBmp);
        Win32.DeleteObject(bmp);
        Win32.DeleteDC(dc);
    }

    private static nint CreateIcon(int size, uint[] pixels)
    {
        var bih = new Win32.BITMAPINFOHEADER { biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint color = Win32.CreateDIBSection(0, &bih, 0, &bits, 0, 0);
        fixed (uint* p = pixels) Buffer.MemoryCopy(p, bits, pixels.Length * 4, pixels.Length * 4);
        byte* zeros = stackalloc byte[((size + 15) / 16) * 2 * size];
        for (int i = 0; i < ((size + 15) / 16) * 2 * size; i++) zeros[i] = 0;
        nint mask = Win32.CreateBitmap(size, size, 1, 1, zeros);
        var info = new Win32.ICONINFO { fIcon = 1, hbmMask = mask, hbmColor = color };
        nint icon = Win32.CreateIconIndirect(&info);
        Win32.DeleteObject(color);
        Win32.DeleteObject(mask);
        return icon;
    }
}
