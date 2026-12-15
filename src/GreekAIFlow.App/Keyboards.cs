namespace GreekAIFlow.App;

/// <summary>Finds the installed Greek and English keyboards and switches a window between them.</summary>
internal sealed class Keyboards
{
    private const int Greek = 0x0408;
    private IntPtr _greek, _english;
    private Layout? _asked;
    private long _askedAt;

    public Keyboards() => Refresh();

    public bool HasGreek => _greek != IntPtr.Zero;
    public bool HasEnglish => _english != IntPtr.Zero;

    /// <summary>Reads the list of keyboards again (the user may have added one).</summary>
    public void Refresh()
    {
        int n = Native.GetKeyboardLayoutList(0, null);
        var list = new IntPtr[Math.Max(n, 1)];
        n = Native.GetKeyboardLayoutList(list.Length, list);
        _greek = _english = IntPtr.Zero;
        foreach (IntPtr hkl in list.Take(n))
        {
            int lang = (int)(hkl.ToInt64() & 0xFFFF);
            if (lang == Greek) { if (_greek == IntPtr.Zero) _greek = hkl; }
            else if (lang == 0x0409 || _english == IntPtr.Zero) _english = hkl;   // prefer US English
        }
    }

    /// <summary>The keyboard language of the window's thread. Right after the app asked for a switch, Windows may
    /// not have done it yet, so the asked-for language counts for a short while.</summary>
    public Layout Current(IntPtr window)
    {
        uint thread = Native.GetWindowThreadProcessId(window, out _);
        int lang = (int)(Native.GetKeyboardLayout(thread).ToInt64() & 0xFFFF);
        Layout now = lang == Greek ? Layout.Greek : Layout.English;
        if (_asked is Layout asked)
        {
            if (asked == now || Environment.TickCount64 - _askedAt > 500) _asked = null;
            else return asked;
        }
        return now;
    }

    public void Switch(IntPtr window, Layout to)
    {
        IntPtr hkl = to == Layout.Greek ? _greek : _english;
        if (hkl == IntPtr.Zero || window == IntPtr.Zero) return;
        Native.PostMessage(FocusOf(window), Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
        _asked = to;
        _askedAt = Environment.TickCount64;
    }

    private static IntPtr FocusOf(IntPtr window)
    {
        var info = new Native.GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.GUITHREADINFO>() };
        uint thread = Native.GetWindowThreadProcessId(window, out _);
        return Native.GetGUIThreadInfo(thread, ref info) && info.hwndFocus != IntPtr.Zero ? info.hwndFocus : window;
    }
}
