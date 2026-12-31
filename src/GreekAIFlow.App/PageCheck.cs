using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>
/// Draws the window's pages without a window: to check that none is taller than it (a page that is, scrolls), and to
/// save pictures of them. Used by the self-test and by --pages, both run by the GitHub build on real Windows.
/// </summary>
internal static unsafe partial class Ui
{
    /// <summary>
    /// How tall a page's content is at the screen scale, in the window's units (more than <see cref="H"/>: it scrolls).
    /// With <paramref name="picture"/>, the window is saved there as a BMP file; with <paramref name="hover"/>, as if
    /// the mouse were on that control; with <paramref name="open"/> ("sel:kb" or "sel:sp"), with that drop-down list open,
    /// and then the result is how far down the list reaches (or more than the window where it starts above it).
    /// </summary>
    public static float PageHeight(Page page, float scale, string? picture = null, string? hover = null, string? open = null, int? welcome = null)
    {
        int w = (int)(W * scale), h = (int)(H * scale);
        nint dc = Win32.CreateCompatibleDC(0);
        var bih = new Win32.BITMAPINFOHEADER { biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        void* bits;
        nint bitmap = Win32.CreateDIBSection(0, &bih, 0, &bits, 0, 0);
        nint old = Win32.SelectObject(dc, bitmap);
        (_scale, _page, _scroll, _maxScroll, _ease, _onboarding, _dialog, _appPicker) = (scale, page, 0, 0, 1, welcome != null, Dialog.None, false);
        _step = welcome ?? 0;
        (_hover, _focus, _pressed, _tip) = (hover, null, null, null);
        _menu = open == "sel:kb" ? Menu.Keyboard : open == "sel:sp" ? Menu.Spelling : Menu.None;
        _menuFirst = 0;
        Hots.Clear();
        float height;
        using (var c = new Canvas(dc, scale))
        {
            c.Clear(Pal.Bg);
            if (welcome != null)
            {
                DrawWelcome(c);
                height = _welcomeBottom + 84;   // fits if it ends 8 above the Back and Next buttons
            }
            else
            {
                DrawSidebar(c);
                DrawScrolledPage(c);
                height = c.Bottom + 24;   // the room a page keeps under its last line (DrawScrolledPage)
            }
            if (_menu != Menu.None)
            {
                DrawMenu(c);
                height = _menuBox.Y < 0 ? H + 1 - _menuBox.Y : _menuBox.Bottom;
            }
            if (_tip is { } tip) DrawTip(c, tip.At, tip.Text);
            DrawChrome(c);
        }
        if (picture != null) SaveBmp(picture, (byte*)bits, w, h);
        Win32.SelectObject(dc, old);
        Win32.DeleteObject(bitmap);
        Win32.DeleteDC(dc);
        Hots.Clear();
        _hover = null;
        _menu = Menu.None;
        return height;
    }

    /// <summary>A 32-bit BMP, top row first.</summary>
    private static void SaveBmp(string path, byte* bits, int w, int h)
    {
        using var file = new BinaryWriter(File.Create(path));
        file.Write((ushort)0x4D42);
        file.Write(54 + w * h * 4);
        file.Write(0);
        file.Write(54);
        file.Write(40);
        file.Write(w);
        file.Write(-h);
        file.Write((ushort)1);
        file.Write((ushort)32);
        for (int i = 0; i < 6; i++) file.Write(0);
        file.Write(new ReadOnlySpan<byte>(bits, w * h * 4));
    }
}
