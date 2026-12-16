using System.Runtime.InteropServices;

namespace GreekAIFlow.App;

/// <summary>The few GDI+ calls the window draws with (smooth shapes and text), through its flat C API.</summary>
internal static unsafe partial class Gdip
{
    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInput { public uint Version; public nint DebugCallback; public int NoBackgroundThread, NoCodecs; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF
    {
        public float X, Y, W, H;
        public RectF(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public readonly float Right => X + W;
        public readonly float Bottom => Y + H;
        public readonly bool Contains(float x, float y) => x >= X && x < X + W && y >= Y && y < Y + H;
        public readonly RectF Inflate(float d) => new(X - d, Y - d, W + 2 * d, H + 2 * d);
    }

    public const int SmoothingAntiAlias = 4, PixelOffsetHalf = 4, TextClearTypeGridFit = 5, TextAntiAliasGridFit = 3;
    public const int UnitPixel = 2, UnitWorld = 0, FontRegular = 0, FontBold = 1;
    public const int InterpolationHighQualityBicubic = 7, PixelFormat32bppArgb = 0x26200A, LineCapRound = 2;

    private const string Dll = "gdiplus.dll";

    [LibraryImport(Dll)] public static partial int GdiplusStartup(nuint* token, StartupInput* input, nint output);
    [LibraryImport(Dll)] public static partial int GdipCreateFromHDC(nint hdc, nint* graphics);
    [LibraryImport(Dll)] public static partial int GdipDeleteGraphics(nint graphics);
    [LibraryImport(Dll)] public static partial int GdipSetSmoothingMode(nint graphics, int mode);
    [LibraryImport(Dll)] public static partial int GdipSetPixelOffsetMode(nint graphics, int mode);
    [LibraryImport(Dll)] public static partial int GdipSetTextRenderingHint(nint graphics, int hint);
    [LibraryImport(Dll)] public static partial int GdipSetInterpolationMode(nint graphics, int mode);
    [LibraryImport(Dll)] public static partial int GdipScaleWorldTransform(nint graphics, float sx, float sy, int order);
    [LibraryImport(Dll)] public static partial int GdipTranslateWorldTransform(nint graphics, float dx, float dy, int order);
    [LibraryImport(Dll)] public static partial int GdipGraphicsClear(nint graphics, uint argb);
    [LibraryImport(Dll)] public static partial int GdipSetClipRect(nint graphics, float x, float y, float w, float h, int mode);
    [LibraryImport(Dll)] public static partial int GdipResetClip(nint graphics);

    [LibraryImport(Dll)] public static partial int GdipCreateSolidFill(uint argb, nint* brush);
    [LibraryImport(Dll)] public static partial int GdipSetSolidFillColor(nint brush, uint argb);
    [LibraryImport(Dll)] public static partial int GdipDeleteBrush(nint brush);
    [LibraryImport(Dll)] public static partial int GdipCreatePen1(uint argb, float width, int unit, nint* pen);
    [LibraryImport(Dll)] public static partial int GdipSetPenColor(nint pen, uint argb);
    [LibraryImport(Dll)] public static partial int GdipSetPenWidth(nint pen, float width);
    [LibraryImport(Dll)] public static partial int GdipSetPenLineCap197819(nint pen, int startCap, int endCap, int dashCap);
    [LibraryImport(Dll)] public static partial int GdipDeletePen(nint pen);

    [LibraryImport(Dll)] public static partial int GdipFillRectangle(nint graphics, nint brush, float x, float y, float w, float h);
    [LibraryImport(Dll)] public static partial int GdipFillEllipse(nint graphics, nint brush, float x, float y, float w, float h);
    [LibraryImport(Dll)] public static partial int GdipDrawEllipse(nint graphics, nint pen, float x, float y, float w, float h);
    [LibraryImport(Dll)] public static partial int GdipDrawLine(nint graphics, nint pen, float x1, float y1, float x2, float y2);
    [LibraryImport(Dll)] public static partial int GdipCreatePath(int fillMode, nint* path);
    [LibraryImport(Dll)] public static partial int GdipResetPath(nint path);
    [LibraryImport(Dll)] public static partial int GdipAddPathArc(nint path, float x, float y, float w, float h, float start, float sweep);
    [LibraryImport(Dll)] public static partial int GdipAddPathLine(nint path, float x1, float y1, float x2, float y2);
    [LibraryImport(Dll)] public static partial int GdipStartPathFigure(nint path);
    [LibraryImport(Dll)] public static partial int GdipClosePathFigure(nint path);
    [LibraryImport(Dll)] public static partial int GdipFillPath(nint graphics, nint brush, nint path);
    [LibraryImport(Dll)] public static partial int GdipDrawPath(nint graphics, nint pen, nint path);
    [LibraryImport(Dll)] public static partial int GdipDeletePath(nint path);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GdipCreateFontFamilyFromName(string name, nint collection, nint* family);
    [LibraryImport(Dll)] public static partial int GdipGetGenericFontFamilySansSerif(nint* family);
    [LibraryImport(Dll)] public static partial int GdipCreateFont(nint family, float size, int style, int unit, nint* font);
    [LibraryImport(Dll)] public static partial int GdipDeleteFont(nint font);
    [LibraryImport(Dll)] public static partial int GdipStringFormatGetGenericTypographic(nint* format);
    [LibraryImport(Dll)] public static partial int GdipCloneStringFormat(nint format, nint* clone);
    [LibraryImport(Dll)] public static partial int GdipSetStringFormatAlign(nint format, int align);
    [LibraryImport(Dll)] public static partial int GdipSetStringFormatLineAlign(nint format, int align);
    [LibraryImport(Dll)] public static partial int GdipSetStringFormatFlags(nint format, int flags);
    [LibraryImport(Dll)] public static partial int GdipSetStringFormatTrimming(nint format, int trimming);
    [LibraryImport(Dll)] public static partial int GdipDrawString(nint graphics, char* text, int length, nint font, RectF* rect, nint format, nint brush);
    [LibraryImport(Dll)] public static partial int GdipMeasureString(nint graphics, char* text, int length, nint font, RectF* layout, nint format, RectF* box, int* fitted, int* lines);

    [LibraryImport(Dll)] public static partial int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, void* scan0, nint* bitmap);
    [LibraryImport(Dll)] public static partial int GdipDrawImageRect(nint graphics, nint image, float x, float y, float w, float h);
    [LibraryImport(Dll)] public static partial int GdipDisposeImage(nint image);
}
