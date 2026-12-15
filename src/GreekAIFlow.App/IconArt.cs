namespace GreekAIFlow.App;

/// <summary>
/// Draws the Greek AI Flow mark for the tray, at the exact size Windows asks for: a black-glaze disc with a clay
/// rim and a terracotta ρ (for ροή, "flow") whose tail sweeps left, in the colours of red-figure pottery.
/// Plain geometry, smoothed by supersampling; the same shapes as tools/make_icon.py, which draws the exe icon.
/// </summary>
internal static unsafe class IconArt
{
    public readonly record struct Style(uint Disc, uint Letter, uint Rim);

    public const uint Ink = 0x1F1A17, Clay = 0xE2703A;
    public static readonly Style On = new(Ink, Clay, Clay);
    public static readonly Style Paused = new(0x6B6460, 0xCFC8C2, 0x968E89);
    public static readonly Style OffHere = new(Ink, 0x8A817C, 0x5A524D);

    // The mark on a unit square, y down. Keep in step with tools/make_icon.py.
    private const float DiscR = 0.48f, RimW = 0.045f, BowlX = 0.555f, BowlY = 0.39f, BowlR = 0.16f, Stroke = 0.115f;
    private const float StemX = BowlX - BowlR;
    private static readonly (float X, float Y)[] Tail = MakeTail();

    private static (float, float)[] MakeTail()
    {
        var points = new List<(float, float)> { (StemX, BowlY), (StemX, 0.585f) };
        for (int i = 1; i <= 12; i++)
        {
            float t = i / 12f, u = 1 - t;
            points.Add((u * u * StemX + 2 * u * t * StemX + t * t * (StemX - 0.135f), u * u * 0.585f + 2 * u * t * 0.775f + t * t * 0.77f));
        }
        return points.ToArray();
    }

    public static nint Make(int size, Style style) => CreateIcon(size, Pixels(size, style));

    /// <summary>The icon's pixels, 0xAARRGGBB, rows top to bottom.</summary>
    public static uint[] Pixels(int size, Style style)
    {
        const int ss = 6;
        var pixels = new uint[size * size];
        float half = Stroke / 2;
        for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                int disc = 0, rim = 0, letter = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float x = (px + (sx + 0.5f) / ss) / size, y = (py + (sy + 0.5f) / ss) / size;
                        float d = MathF.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f));
                        if (d > DiscR) continue;
                        disc++;
                        if (OnLetter(x, y, half)) letter++;
                        else if (d >= DiscR - RimW) rim++;
                    }
                if (disc == 0) continue;
                float fd = disc / (float)(ss * ss), fl = letter / (float)disc, fr = rim / (float)disc;
                uint c = Mix(style.Disc, style.Letter, style.Rim, fl, fr);
                pixels[py * size + px] = ((uint)(fd * 255 + 0.5f) << 24) | c;
            }
        return pixels;
    }

    private static bool OnLetter(float x, float y, float half)
    {
        float r = MathF.Sqrt((x - BowlX) * (x - BowlX) + (y - BowlY) * (y - BowlY));
        if (MathF.Abs(r - BowlR) <= half) return true;
        for (int i = 0; i + 1 < Tail.Length; i++)
        {
            var (ax, ay) = Tail[i];
            var (bx, by) = Tail[i + 1];
            float vx = bx - ax, vy = by - ay;
            float t = Math.Clamp(((x - ax) * vx + (y - ay) * vy) / (vx * vx + vy * vy), 0, 1);
            float dx = x - ax - t * vx, dy = y - ay - t * vy;
            if (dx * dx + dy * dy <= half * half) return true;
        }
        return false;
    }

    private static uint Mix(uint disc, uint letter, uint rim, float fl, float fr)
    {
        float fd = 1 - fl - fr;
        uint Channel(int shift) => (uint)Math.Clamp(((disc >> shift) & 0xFF) * fd + ((letter >> shift) & 0xFF) * fl + ((rim >> shift) & 0xFF) * fr + 0.5f, 0, 255);
        return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    private static nint CreateIcon(int size, uint[] pixels)
    {
        var bih = new Win32.BITMAPINFOHEADER { biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint color = Win32.CreateDIBSection(0, &bih, 0, &bits, 0, 0);
        fixed (uint* p = pixels) Buffer.MemoryCopy(p, bits, pixels.Length * 4, pixels.Length * 4);
        int maskBytes = ((size + 15) / 16) * 2 * size;
        byte* zeros = stackalloc byte[maskBytes];
        new Span<byte>(zeros, maskBytes).Clear();
        nint mask = Win32.CreateBitmap(size, size, 1, 1, zeros);
        var info = new Win32.ICONINFO { fIcon = 1, hbmMask = mask, hbmColor = color };
        nint icon = Win32.CreateIconIndirect(&info);
        Win32.DeleteObject(color);
        Win32.DeleteObject(mask);
        return icon;
    }
}
