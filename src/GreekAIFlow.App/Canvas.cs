using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>Text styles of the window, in device-independent pixels.</summary>
internal enum Font { Small, SmallBold, Body, BodyBold, Label, H2, Title, Number, Hero, Numeral }

internal enum Align { Near = 0, Center = 1, Far = 2 }

/// <summary>
/// Draws on a device context with GDI+, in device-independent pixels (the world transform scales them for the
/// screen's DPI). Colours are 0xAARRGGBB.
/// </summary>
internal sealed unsafe class Canvas : IDisposable
{
    private static nuint _token;
    private static nint _regular, _semibold, _formatNear, _formatCenter, _formatFar, _formatOneLine;
    private static bool _semiboldIsBold;
    public static bool HasSegoe { get; private set; }
    private static readonly Dictionary<Font, nint> Fonts = new();

    private readonly nint _g, _brush, _pen, _path;

    public Canvas(nint dc, float scale)
    {
        Start();
        nint g;
        GdipCreateFromHDC(dc, &g);
        _g = g;
        GdipSetSmoothingMode(g, SmoothingAntiAlias);
        GdipSetPixelOffsetMode(g, PixelOffsetHalf);
        GdipSetTextRenderingHint(g, TextClearTypeGridFit);
        GdipSetInterpolationMode(g, InterpolationHighQualityBicubic);
        GdipScaleWorldTransform(g, scale, scale, 0);
        nint b, p, path;
        GdipCreateSolidFill(0xFF000000, &b);
        GdipCreatePen1(0xFF000000, 1, UnitWorld, &p);
        GdipSetPenLineCap197819(p, LineCapRound, LineCapRound, 0);
        GdipCreatePath(0, &path);
        _brush = b; _pen = p; _path = path;
    }

    public void Dispose()
    {
        GdipDeletePath(_path);
        GdipDeletePen(_pen);
        GdipDeleteBrush(_brush);
        GdipDeleteGraphics(_g);
    }

    private static void Start()
    {
        if (_token != 0) return;
        var input = new StartupInput { Version = 1 };
        nuint token;
        GdiplusStartup(&token, &input, 0);
        _token = token;
        _regular = Family("Segoe UI");
        HasSegoe = _regular != 0;
        if (_regular == 0) { nint generic; GdipGetGenericFontFamilySansSerif(&generic); _regular = generic; }
        _semibold = Family("Segoe UI Semibold");
        if (_semibold == 0) { _semibold = _regular; _semiboldIsBold = true; }
        _formatNear = Format(Align.Near, 0);
        _formatCenter = Format(Align.Center, 0);
        _formatFar = Format(Align.Far, 0);
        _formatOneLine = Format(Align.Near, 0x1000);   // no wrapping
        GdipSetStringFormatTrimming(_formatOneLine, 3);   // "…"
    }

    private static nint Family(string name)
    {
        nint family;
        return GdipCreateFontFamilyFromName(name, 0, &family) == 0 ? family : 0;
    }

    private static nint Format(Align align, int flags)
    {
        nint generic, format;
        GdipStringFormatGetGenericTypographic(&generic);
        GdipCloneStringFormat(generic, &format);
        GdipSetStringFormatFlags(format, flags | 0x4000);   // no clipping
        GdipSetStringFormatAlign(format, (int)align);
        return format;
    }

    private static nint FontOf(Font f)
    {
        if (Fonts.TryGetValue(f, out nint font)) return font;
        (float size, bool semi) = f switch
        {
            Font.Small => (12f, false),
            Font.SmallBold => (12f, true),
            Font.Body => (13.5f, false),
            Font.BodyBold => (13.5f, true),
            Font.Label => (11f, true),
            Font.H2 => (15.5f, true),
            Font.Title => (25f, true),
            Font.Number => (26f, true),
            Font.Hero => (30f, true),
            Font.Numeral => (13f, true),
            _ => (13.5f, false),
        };
        nint family = semi ? _semibold : _regular;
        int style = semi && _semiboldIsBold ? FontBold : FontRegular;
        GdipCreateFont(family, size, style, UnitPixel, &font);
        Fonts[f] = font;
        return font;
    }

    // ------------------------------------------------------------------ shapes

    public void Clear(uint argb) => GdipGraphicsClear(_g, argb);

    public void Fill(RectF r, uint argb, float radius = 0)
    {
        Reach(r.Bottom);
        GdipSetSolidFillColor(_brush, argb);
        if (radius <= 0) { GdipFillRectangle(_g, _brush, r.X, r.Y, r.W, r.H); return; }
        Rounded(r, radius);
        GdipFillPath(_g, _brush, _path);
    }

    public void Stroke(RectF r, uint argb, float radius = 0, float width = 1)
    {
        Reach(r.Bottom);
        GdipSetPenColor(_pen, argb);
        GdipSetPenWidth(_pen, width);
        float h = width / 2;
        Rounded(new RectF(r.X + h, r.Y + h, r.W - width, r.H - width), Math.Max(0, radius - h));
        GdipDrawPath(_g, _pen, _path);
    }

    private void Rounded(RectF r, float radius)
    {
        GdipResetPath(_path);
        float d = Math.Min(radius * 2, Math.Min(r.W, r.H));
        if (d <= 0.5f)
        {
            GdipAddPathLine(_path, r.X, r.Y, r.Right, r.Y);
            GdipAddPathLine(_path, r.Right, r.Y, r.Right, r.Bottom);
            GdipAddPathLine(_path, r.Right, r.Bottom, r.X, r.Bottom);
        }
        else
        {
            GdipAddPathArc(_path, r.X, r.Y, d, d, 180, 90);
            GdipAddPathArc(_path, r.Right - d, r.Y, d, d, 270, 90);
            GdipAddPathArc(_path, r.Right - d, r.Bottom - d, d, d, 0, 90);
            GdipAddPathArc(_path, r.X, r.Bottom - d, d, d, 90, 90);
        }
        GdipClosePathFigure(_path);
    }

    public void Circle(float cx, float cy, float radius, uint argb)
    {
        GdipSetSolidFillColor(_brush, argb);
        GdipFillEllipse(_g, _brush, cx - radius, cy - radius, radius * 2, radius * 2);
    }

    public void Ring(float cx, float cy, float radius, uint argb, float width)
    {
        GdipSetPenColor(_pen, argb);
        GdipSetPenWidth(_pen, width);
        GdipDrawEllipse(_g, _pen, cx - radius, cy - radius, radius * 2, radius * 2);
    }

    public void Line(float x1, float y1, float x2, float y2, uint argb, float width = 1)
    {
        GdipSetPenColor(_pen, argb);
        GdipSetPenWidth(_pen, width);
        GdipDrawLine(_g, _pen, x1, y1, x2, y2);
    }

    public void Image(nint image, RectF r) => GdipDrawImageRect(_g, image, r.X, r.Y, r.W, r.H);

    /// <summary>A fill that is not page content (a dimmed backdrop), so it does not count toward the page's height.</summary>
    public void Backdrop(RectF r, uint argb) { GdipSetSolidFillColor(_brush, argb); GdipFillRectangle(_g, _brush, r.X, r.Y, r.W, r.H); }

    public void Clip(RectF r) => GdipSetClipRect(_g, r.X, r.Y, r.W, r.H, 0);
    /// <summary>Moves everything drawn after it by dy (in the window's units).</summary>
    public void Shift(float dy) => GdipTranslateWorldTransform(_g, 0, dy, 0);

    /// <summary>The lowest point drawn so far: how tall the page's content is.</summary>
    public float Bottom { get; set; }
    private void Reach(float bottom) { if (bottom > Bottom && bottom < 9000) Bottom = bottom; }
    public void Unclip() => GdipResetClip(_g);

    // ------------------------------------------------------------------ text

    /// <summary>Draws text wrapped to the width and returns its height.</summary>
    public float Text(string text, float x, float y, float w, Font font, uint argb, Align align = Align.Near)
    {
        if (text.Length == 0) return 0;
        nint f = FontOf(font), format = align switch { Align.Center => _formatCenter, Align.Far => _formatFar, _ => _formatNear };
        var rect = new RectF(x, y, w, 10000);
        RectF box;
        int fitted, lines;
        GdipSetSolidFillColor(_brush, argb);
        fixed (char* p = text)
        {
            GdipMeasureString(_g, p, text.Length, f, &rect, format, &box, &fitted, &lines);
            GdipDrawString(_g, p, text.Length, f, &rect, format, _brush);
        }
        Reach(y + box.H);
        return box.H;
    }

    /// <summary>One line, cut with "…" if it does not fit.</summary>
    public void Line(string text, RectF r, Font font, uint argb)
    {
        Reach(r.Bottom);
        GdipSetSolidFillColor(_brush, argb);
        GdipSetStringFormatLineAlign(_formatOneLine, 1);
        fixed (char* p = text) GdipDrawString(_g, p, text.Length, FontOf(font), &r, _formatOneLine, _brush);
    }

    /// <summary>Text centred in a box, on one line.</summary>
    public void Centered(string text, RectF r, Font font, uint argb)
    {
        GdipSetSolidFillColor(_brush, argb);
        GdipSetStringFormatLineAlign(_formatCenter, 1);
        fixed (char* p = text) GdipDrawString(_g, p, text.Length, FontOf(font), &r, _formatCenter, _brush);
        GdipSetStringFormatLineAlign(_formatCenter, 0);
    }

    public (float W, float H) Measure(string text, Font font, float width = 10000)
    {
        if (text.Length == 0) return (0, 0);
        var rect = new RectF(0, 0, width, 10000);
        RectF box;
        int fitted, lines;
        fixed (char* p = text) GdipMeasureString(_g, p, text.Length, FontOf(font), &rect, _formatNear, &box, &fitted, &lines);
        return (box.W, box.H);
    }
}
