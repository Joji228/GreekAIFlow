namespace GreekAIFlow.App;

/// <summary>Finds the installed Greek and English keyboards and switches a window between them.</summary>
internal sealed unsafe class Keyboards
{
    private const int Greek = 0x0408;
    private nint _greek, _english;
    private Layout? _asked;
    private long _askedAt;

    public Keyboards() => Refresh();

    public bool HasGreek => _greek != 0;
    public bool HasEnglish => _english != 0 && (_english & 0x3FF) == 0x09;

    /// <summary>Reads the list of keyboards again (the user may have added one).</summary>
    public void Refresh()
    {
        nint* list = stackalloc nint[64];
        int n = Win32.GetKeyboardLayoutList(64, list);
        _greek = _english = 0;
        for (int i = 0; i < n; i++)
        {
            int lang = (int)(list[i] & 0xFFFF);
            if (lang == Greek) { if (_greek == 0) _greek = list[i]; }
            else if (lang == 0x0409 || _english == 0) _english = list[i];   // prefer US English
        }
    }

    /// <summary>The keyboard language of the window's thread. Right after the app asked for a switch, Windows may
    /// not have done it yet, so the asked-for language counts for a short while.</summary>
    public Layout Current(nint window)
    {
        uint thread = Win32.GetWindowThreadProcessId(window, null);
        int lang = (int)(Win32.GetKeyboardLayout(thread) & 0xFFFF);
        Layout now = lang == Greek ? Layout.Greek : Layout.English;
        if (_asked is Layout asked)
        {
            if (asked == now || Environment.TickCount64 - _askedAt > 500) _asked = null;
            else return asked;
        }
        return now;
    }

    public void Switch(nint window, Layout to)
    {
        nint hkl = to == Layout.Greek ? _greek : _english;
        if (hkl == 0 || window == 0) return;
        Win32.PostMessage(FocusOf(window), Win32.WM_INPUTLANGCHANGEREQUEST, 0, hkl);
        _asked = to;
        _askedAt = Environment.TickCount64;
    }

    private static nint FocusOf(nint window)
    {
        var info = new Win32.GUITHREADINFO { cbSize = sizeof(Win32.GUITHREADINFO) };
        uint thread = Win32.GetWindowThreadProcessId(window, null);
        return Win32.GetGUIThreadInfo(thread, &info) && info.hwndFocus != 0 ? info.hwndFocus : window;
    }
}
