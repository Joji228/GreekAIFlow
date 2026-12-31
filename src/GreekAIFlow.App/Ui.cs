using System.Numerics;
using System.Runtime.InteropServices;
using static GreekAIFlow.App.Gdip;

namespace GreekAIFlow.App;

/// <summary>The pages, in the side bar's order. Developer is listed only once it is unlocked.</summary>
internal enum Page { Home, Typing, Models, Exceptions, VoiceType, About, Developer }

/// <summary>Colours of the window: red-figure pottery, clay on black glaze.</summary>
internal static class Pal
{
    public const uint Side = 0xFF181411, Bg = 0xFF211C18, Card = 0xFF2A231F, CardHover = 0xFF322A25, Field = 0xFF181411,
        Line = 0xFF3A312B, Cream = 0xFFF4E9DA, Text2 = 0xFFC4B8AD, Stone = 0xFF8A817C, Clay = 0xFFE2703A, ClayHi = 0xFFEE8653,
        ClayLow = 0xFFC75E2C, Ink = 0xFF1F1A17, Ochre = 0xFFD9A441, OffTrack = 0xFF4A403A, KnobOff = 0xFFB5AAA0, Dim = 0xFF625851, Close = 0xFFC4452B;

    public static uint Mix(uint a, uint b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        uint C(int shift) => (uint)MathF.Round(((a >> shift) & 0xFF) * (1 - t) + ((b >> shift) & 0xFF) * t) << shift;
        return C(24) | C(16) | C(8) | C(0);
    }

    /// <summary>0xAARRGGBB to a GDI COLORREF (0x00BBGGRR).</summary>
    public static uint Ref(uint argb) => ((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF);
}

/// <summary>
/// The app's window: settings, information about the model, and the first-run welcome. Drawn by the app itself
/// (one GDI+ pass per frame, no UI framework); clickable parts are recorded while drawing and hit-tested after.
/// </summary>
internal static unsafe partial class Ui
{
    public const float W = 840, H = 580, Side = 216;
    private const string ClassName = "GreekAIFlow.Window";
    private const nuint AnimTimer = 7;
    private const int EditId = 100;

    public static nint Handle { get; private set; }
    public static nint Edit { get; private set; }
    private static nint _editFont, _editBrush;
    private static float _scale = 1;
    private static bool _registered;

    private enum Dialog { None, ConfirmUninstall, Removed, ConfirmKeepOne, ConfirmDelete, ConfirmDeleteVoice, NewerModel }
    private static Dialog _dialog;
    private static bool _removedOk;
    /// <summary>The newer model the dialog offers, and whether it was closed without an answer (not shown again until the next start).</summary>
    private static Models.Newer? _offer;
    private static bool _offerPutOff;
    private static Page _page;
    private static bool _onboarding;
    private static int _step;
    private static float _welcomeBottom;   // where the welcome step's own content ends, for the page check

    private readonly record struct Hot(string Id, RectF R, Action Click, bool Focusable, bool InPage);
    /// <summary>The text box, as a stop for Tab and a click on its frame.</summary>
    private const string EditHot = "edit";
    private static readonly List<Hot> Hots = new();
    private static string? _hover, _pressed, _focus;
    private static bool _focusVisible, _tracking, _animating;
    private static long _paintedAt;
    private static float _ease;   // how far a value moves toward its target in this frame
    // The page scrolls when its content is taller than the window (long translations, large fonts).
    private static float _scroll, _maxScroll;
    private static bool _inPage;
    private const float PageTop = 40;   // content scrolls under this strip, which keeps the window buttons clear
    private static readonly Dictionary<string, float> Anims = new();
    private static readonly Dictionary<(int, int), (nint Image, nint Memory)> Marks = new();
    private static RectF? _editAt;

    /// <summary>Opens the window (or brings it forward) on a page, or on the welcome steps.</summary>
    public static void Open(Page page, bool onboarding = false)
    {
        _page = page;
        _onboarding = onboarding;
        if (onboarding) _step = 0;
        else if (Updater.Now is Updater.State.Downloading or Updater.State.Restarting)
        {
            if (_dialog == Dialog.NewerModel) _dialog = Dialog.None;   // the offer waits for the next time the window opens
        }
        else if (_dialog == Dialog.None && !_offerPutOff && Models.Offer is { } offer) (_offer, _dialog, _focus) = (offer, Dialog.NewerModel, "dlg:get");
        if (Handle != 0)
        {
            if (Win32.IsIconic(Handle)) Win32.ShowWindow(Handle, Win32.SW_RESTORE);
            Win32.SetForegroundWindow(Handle);
            Refresh();
            return;
        }
        Create();
    }

    /// <summary>Redraws the window, if open, after something changed elsewhere (the tray, the hotkey).</summary>
    public static void Refresh()
    {
        if (Handle != 0) Win32.InvalidateRect(Handle, null, false);
    }

    /// <summary>True while the user types in the Try it box, where fixes happen like in any other app (not in the
    /// Exceptions page's word box, where a word is typed exactly as meant).</summary>
    public static bool TypingHere => Handle != 0 && Edit != 0 && _editUse == EditUse.Try && Win32.GetFocus() == Edit;

    /// <summary>The one edit control serves two boxes, one per page: Try it on Home, a new word on Exceptions.</summary>
    private enum EditUse { Try, Word }
    private static EditUse _editUse;
    private static nint _editProc;

    /// <summary>Puts the edit control to a use: a different box starts empty, with its own hint.</summary>
    private static void UseEdit(EditUse use)
    {
        if (use == _editUse) return;
        _editUse = use;
        fixed (char* empty = "") Win32.SendMessage(Edit, Win32.WM_SETTEXT, 0, (nint)empty);
        SetCue();
    }

    private static string EditText()
    {
        int n = Win32.GetWindowTextLength(Edit);
        if (n <= 0) return "";
        char* buffer = stackalloc char[n + 1];
        Win32.SendMessage(Edit, Win32.WM_GETTEXT, n + 1, (nint)buffer);
        return new string(buffer, 0, n);
    }

    /// <summary>Adds the word typed in the Exceptions page's box.</summary>
    internal static void AddTypedWord()
    {
        string word = EditText().Trim();
        if (word.Length == 0) return;
        App.AddKeptWord(word);
        fixed (char* empty = "") Win32.SendMessage(Edit, Win32.WM_SETTEXT, 0, (nint)empty);
        Refresh();
    }

    /// <summary>The edit control's own messages first: Enter adds the word, and Enter or Esc never beep.</summary>
    [UnmanagedCallersOnly]
    private static nint EditProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (msg == (uint)Win32.WM_KEYDOWN && wParam == Win32.VK_RETURN)
            {
                if (_editUse == EditUse.Word) AddTypedWord();
                return 0;
            }
            if (msg == (uint)Win32.WM_KEYDOWN && wParam == Win32.VK_ESCAPE) { Win32.SetFocus(Handle); Refresh(); return 0; }
            if (msg == (uint)Win32.WM_KEYDOWN && wParam == Win32.VK_TAB)
            {
                _focus = EditHot;                 // on to the next control from the box
                Win32.SetFocus(Handle);
                Key(Win32.VK_TAB);
                return 0;
            }
            if (msg == Win32.WM_CHAR && wParam is 9 or 13 or 0x1B) return 0;
        }
        catch (Exception e) { App.Log(e); }
        return Win32.CallWindowProc(_editProc, hwnd, msg, wParam, lParam);
    }

    private static void Create()
    {
        nint instance = Win32.GetModuleHandle(null);
        if (!_registered)
        {
            fixed (char* name = ClassName)
            {
                var wc = new Win32.WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(Win32.WNDCLASSEXW),
                    style = Win32.CS_DROPSHADOW,
                    lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WindowProc,
                    hInstance = instance,
                    lpszClassName = name,
                };
                _registered = Win32.RegisterClassEx(&wc) != 0;
            }
        }
        Win32.POINT cursor;
        Win32.GetCursorPos(&cursor);
        var info = new Win32.MONITORINFO { cbSize = (uint)sizeof(Win32.MONITORINFO) };
        Win32.GetMonitorInfo(Win32.MonitorFromPoint(cursor, 2), &info);
        var work = info.rcWork;

        Handle = Win32.CreateWindowEx(Win32.WS_EX_APPWINDOW, ClassName, Texts.Name,
            Win32.WS_POPUP | Win32.WS_SYSMENU | Win32.WS_MINIMIZEBOX | Win32.WS_CLIPCHILDREN,
            work.left, work.top, 100, 100, 0, 0, instance, 0);
        if (Handle == 0) { App.Log(new InvalidOperationException("CreateWindowEx (window) failed")); return; }
        _scale = Fit(Win32.GetDpiForWindow(Handle), work);
        int w = (int)(W * _scale), h = (int)(H * _scale);
        Win32.SetWindowPos(Handle, 0, work.left + (work.right - work.left - w) / 2, work.top + (work.bottom - work.top - h) / 2, w, h,
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

        int dark = 1, round = 2;
        uint border = Pal.Ref(Pal.Line);
        Win32.DwmSetWindowAttribute(Handle, 20, &dark, 4);     // dark title bar parts (Windows 10 1809+)
        Win32.DwmSetWindowAttribute(Handle, 33, &round, 4);    // rounded corners (Windows 11)
        Win32.DwmSetWindowAttribute(Handle, 34, &border, 4);   // border colour (Windows 11)
        SetIcons();

        Edit = Win32.CreateWindowEx(0, "EDIT", "", Win32.WS_CHILD | Win32.WS_TABSTOP | Win32.ES_AUTOHSCROLL, 0, 0, 10, 10, Handle, EditId, instance, 0);
        _editUse = EditUse.Try;
        _editProc = Win32.SetWindowLongPtr(Edit, Win32.GWLP_WNDPROC, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&EditProc);
        _editBrush = Win32.CreateSolidBrush(Pal.Ref(Pal.Field));
        SetEditFont();
        SetCue();

        Win32.ShowWindow(Handle, Win32.SW_SHOW);
        Win32.SetForegroundWindow(Handle);
    }

    /// <summary>The window's scale: the screen's, but smaller where the window would not fit (a small laptop with large
    /// text), so its close button and bottom never end up off the screen.</summary>
    private static float Fit(uint dpi, Win32.RECT work) =>
        Math.Min(Math.Max(1, dpi / 96f), Math.Min((work.right - work.left) / W, (work.bottom - work.top) / H));

    private static void SetCue()
    {
        fixed (char* cue = _editUse == EditUse.Word ? Texts.WordCue : Texts.TryCue) Win32.SendMessage(Edit, Win32.EM_SETCUEBANNER, 1, (nint)cue);
    }

    public static void LanguageChanged()
    {
        if (Handle == 0) return;
        SetCue();
        Refresh();
    }

    /// <summary>Ελληνικά | English, each written in its own language.</summary>
    private static void LanguageSwitch(Canvas c, float x, float y, float w)
    {
        var box = new RectF(x, y, w, 32);
        c.Fill(box, 0xFF221C19, 9);
        c.Stroke(box, Pal.Line, 9);
        float sw = (w - 6) / 2;
        float at = Anim("lang", Texts.Greek ? 0 : 1);
        c.Fill(new RectF(x + 3 + at * sw, y + 3, sw, 26), 0xFF3A312B, 7);
        string[] names = ["Ελληνικά", "English"], codes = ["el", "en"];
        for (int i = 0; i < 2; i++)
        {
            string id = "lang:" + i, code = codes[i];
            var r = new RectF(x + 3 + i * sw, y + 3, sw, 26);
            bool on = Texts.Greek == (i == 0);
            float hover = HoverOf(id);
            c.Centered(names[i], r, on ? Font.SmallBold : Font.Small, on ? Pal.Cream : Pal.Mix(Pal.Stone, Pal.Text2, hover));
            Hotspot(id, r, () => App.SetLanguage(code));
            FocusRing(c, id, r, 7);
        }
    }

    private static nint _bigIcon, _smallIcon;

    private static void SetIcons()
    {
        nint big = IconArt.Make((int)(32 * _scale), IconArt.On), small = IconArt.Make((int)(16 * _scale), IconArt.On);
        Win32.SendMessage(Handle, Win32.WM_SETICON, 1, big);
        Win32.SendMessage(Handle, Win32.WM_SETICON, 0, small);
        // The ones from the last time the window was open (or the last screen scale): Windows does not free them.
        if (_bigIcon != 0) Win32.DestroyIcon(_bigIcon);
        if (_smallIcon != 0) Win32.DestroyIcon(_smallIcon);
        (_bigIcon, _smallIcon) = (big, small);
    }

    private static void SetEditFont()
    {
        if (_editFont != 0) Win32.DeleteObject(_editFont);
        _editFont = Win32.CreateFont(-(int)MathF.Round(15 * _scale), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        Win32.SendMessage(Edit, Win32.WM_SETFONT, _editFont, 1);
    }

    private static void Destroyed()
    {
        if (_editFont != 0) Win32.DeleteObject(_editFont);
        if (_editBrush != 0) Win32.DeleteObject(_editBrush);
        foreach (var (image, memory) in Marks.Values) { GdipDisposeImage(image); NativeMemory.Free((void*)memory); }
        Marks.Clear();
        Anims.Clear();
        Hots.Clear();
        _editFont = _editBrush = 0;
        Handle = Edit = 0;
        _hover = _pressed = _focus = null;
        _menu = Menu.None;
        _tracking = false;
        if (Recording) { Recording = false; App.ReleaseHotkey(); }
        VoiceRecording = false;
        VoiceKeyError = null;
        HotkeyError = null;
        if (_onboarding) App.FinishWelcome();
        _onboarding = false;
        if (_dialog == Dialog.Removed) App.Quit();
        _dialog = Dialog.None;
    }

    public static void Close()
    {
        if (Handle != 0) Win32.DestroyWindow(Handle);
    }

    // ------------------------------------------------------------------ messages

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case Win32.WM_PAINT: Paint(hwnd); return 0;
                case Win32.WM_ERASEBKGND: return 1;
                case Win32.WM_TIMER when wParam == (nint)AnimTimer:
                    Win32.KillTimer(hwnd, AnimTimer);
                    Refresh();
                    return 0;
                case Win32.WM_NCHITTEST:
                {
                    var (x, y) = ScreenToDip(hwnd, lParam);
                    if (Hit(x, y) != null) return Win32.HTCLIENT;
                    bool drag = y < 48 || (_onboarding ? x < 300 : x < Side && y < 110);
                    return drag ? Win32.HTCAPTION : Win32.HTCLIENT;
                }
                case Win32.WM_SETCURSOR when wParam == hwnd && (lParam & 0xFFFF) == Win32.HTCLIENT:
                    Win32.SetCursor(Win32.LoadCursor(0, _hover == EditHot ? Win32.IDC_IBEAM
                        : _hover is not (null or "about:version") ? Win32.IDC_HAND : Win32.IDC_ARROW));
                    return 1;
                case Win32.WM_MOUSEMOVE:
                {
                    if (!_tracking)
                    {
                        var t = new Win32.TRACKMOUSEEVENT { cbSize = (uint)sizeof(Win32.TRACKMOUSEEVENT), dwFlags = Win32.TME_LEAVE, hwndTrack = hwnd };
                        _tracking = Win32.TrackMouseEvent(&t);
                    }
                    var (x, y) = Dip(lParam);
                    string? hover = Hit(x, y)?.Id;
                    if (hover != _hover) { _hover = hover; Refresh(); }
                    return 0;
                }
                case Win32.WM_MOUSEWHEEL:
                    Scroll(-(short)((long)wParam >> 16) / 120f * 56);
                    return 0;
                case Win32.WM_MOUSELEAVE:
                    _tracking = false;
                    if (_hover != null) { _hover = null; Refresh(); }
                    return 0;
                case (uint)Win32.WM_LBUTTONDOWN:
                {
                    var (x, y) = Dip(lParam);
                    _pressed = Hit(x, y)?.Id;
                    _focusVisible = false;
                    if (Recording && _pressed != KeysId || VoiceRecording && _pressed != VoiceKeyId) StopRecording();
                    if (Win32.GetFocus() != hwnd) Win32.SetFocus(hwnd);
                    if (_pressed != null) Win32.SetCapture(hwnd);
                    Refresh();
                    return 0;
                }
                case Win32.WM_LBUTTONUP:
                {
                    Win32.ReleaseCapture();
                    var (x, y) = Dip(lParam);
                    Hot? hit = Hit(x, y);
                    string? pressed = _pressed;
                    _pressed = null;
                    if (hit != null && hit.Value.Id == pressed) { _focus = hit.Value.Focusable ? hit.Value.Id : _focus; hit.Value.Click(); }
                    Refresh();
                    return 0;
                }
                case (uint)Win32.WM_KEYDOWN:
                    if (Recording) { Record((int)wParam); return 0; }
                    if (Key((int)wParam)) return 0;
                    break;
                case (uint)Win32.WM_SYSKEYDOWN:   // Alt held, or F10
                    if (Recording) { Record((int)wParam); return 0; }
                    break;
                case (uint)Win32.WM_SYSKEYUP or Win32.WM_SYSCHAR when Recording:
                    return 0;   // keep Alt from opening the system menu while a shortcut is typed
                case Win32.WM_CHAR:
                    return 0;   // no beeps for Enter, Space and letters
                case Win32.WM_ACTIVATE:
                    if ((wParam & 0xFFFF) != 0) App.WindowActivated();
                    else StopRecording();
                    Refresh();
                    break;
                case Win32.WM_CTLCOLOREDIT:
                    Win32.SetTextColor(wParam, Pal.Ref(Pal.Cream));
                    Win32.SetBkColor(wParam, Pal.Ref(Pal.Field));
                    return _editBrush;
                case Win32.WM_DPICHANGED:
                {
                    var r = (Win32.RECT*)lParam;
                    var screen = new Win32.MONITORINFO { cbSize = (uint)sizeof(Win32.MONITORINFO) };
                    Win32.GetMonitorInfo(Win32.MonitorFromPoint(new Win32.POINT { x = (r->left + r->right) / 2, y = (r->top + r->bottom) / 2 }, 2), &screen);
                    var area = screen.rcWork;
                    _scale = Fit((uint)((wParam >> 16) & 0xFFFF), area);
                    int width = (int)(W * _scale), height = (int)(H * _scale);
                    Win32.SetWindowPos(hwnd, 0, Math.Clamp(r->left, area.left, Math.Max(area.left, area.right - width)),
                        Math.Clamp(r->top, area.top, Math.Max(area.top, area.bottom - height)), width, height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
                    foreach (var (image, memory) in Marks.Values) { GdipDisposeImage(image); NativeMemory.Free((void*)memory); }
                    Marks.Clear();
                    SetEditFont();
                    SetIcons();
                    Refresh();
                    return 0;
                }
                case Win32.WM_DESTROY:
                    Destroyed();
                    return 0;
            }
        }
        catch (Exception e) { App.Log(e); }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static (float X, float Y) Dip(nint lParam) =>
        ((short)(lParam & 0xFFFF) / _scale, (short)((lParam >> 16) & 0xFFFF) / _scale);

    private static (float X, float Y) ScreenToDip(nint hwnd, nint lParam)
    {
        var p = new Win32.POINT { x = (short)(lParam & 0xFFFF), y = (short)((lParam >> 16) & 0xFFFF) };
        Win32.ScreenToClient(hwnd, &p);
        return (p.x / _scale, p.y / _scale);
    }

    private static Hot? Hit(float x, float y)
    {
        for (int i = Hots.Count - 1; i >= 0; i--)
            if (Hots[i].R.Contains(x, y) && !(Hots[i].InPage && _scroll > 0 && y < PageTop)) return Hots[i];   // not what scrolled under the top
        return null;
    }

    private static bool Key(int vk)
    {
        switch (vk)
        {
            case Win32.VK_ESCAPE:
                if (_menu != Menu.None) CloseMenu();
                else if (_appPicker) { _appPicker = false; Refresh(); }
                else if (_dialog is Dialog.ConfirmUninstall or Dialog.ConfirmKeepOne or Dialog.ConfirmDelete) { _dialog = Dialog.None; Refresh(); }
                else if (_dialog == Dialog.NewerModel) { _offerPutOff = true; _dialog = Dialog.None; Refresh(); }
                else Close();
                return true;
            case Win32.VK_TAB:
            {
                var focusable = Hots.Where(h => h.Focusable).ToList();
                if (focusable.Count == 0) return true;
                int at = focusable.FindIndex(h => h.Id == _focus);
                int step = Win32.Down(InputPipeline.VkShift) ? -1 : 1;
                at = at < 0 ? (step > 0 ? 0 : focusable.Count - 1) : (at + step + focusable.Count) % focusable.Count;
                _focus = focusable[at].Id;
                _focusVisible = true;
                if (focusable[at].InPage) Reveal(focusable[at].R);
                if (_focus == EditHot) Win32.SetFocus(Edit);
                Refresh();
                return true;
            }
            case Win32.VK_RETURN or Win32.VK_SPACE:
            {
                Hot? hot = Hots.FirstOrDefault(h => h.Id == _focus && h.Focusable);
                if (hot is { Id: not null } h2) { h2.Click(); Refresh(); }
                return true;
            }
            case Win32.VK_UP or Win32.VK_DOWN when _menu != Menu.None:
                MenuMove(vk == Win32.VK_DOWN ? 1 : -1);
                return true;
            case Win32.VK_DOWN when _focusVisible && _focus?.StartsWith("sel:") == true:
                ToggleMenu(_focus == "sel:kb" ? Menu.Keyboard : Menu.Spelling);
                return true;
            case Win32.VK_UP or Win32.VK_DOWN when !_onboarding && Win32.Down(InputPipeline.VkControl) == false && _focus?.StartsWith("nav:") == true:
            {
                int p = Math.Clamp((int)_page + (vk == Win32.VK_DOWN ? 1 : -1), 0, PageCount - 1);
                Go((Page)p);
                _focus = $"nav:{p}";
                return true;
            }
        }
        return false;
    }

    /// <summary>Scrolls the page until what has the keyboard focus is in sight.</summary>
    private static void Reveal(RectF r)
    {
        float by = r.Y < PageTop + 8 ? r.Y - (PageTop + 8) : r.Bottom > H - 8 ? r.Bottom - (H - 8) : 0;
        _scroll = Math.Clamp(_scroll + by, 0, _maxScroll);
    }

    // ------------------------------------------------------------------ the shortcut recorder

    /// <summary>True while the window waits for a new pause shortcut.</summary>
    internal static bool Recording { get; private set; }
    /// <summary>Why the last try was refused, shown under the shortcut row until the next one.</summary>
    internal static string? HotkeyError { get; private set; }

    /// <summary>The hotspot of the shortcut's keys on the Typing page.</summary>
    internal const string KeysId = "t:keys";

    internal static void StartRecording()
    {
        Recording = true;
        HotkeyError = null;
        App.HoldHotkey();   // so the old shortcut can be pressed again, too
        Win32.SetFocus(Handle);
        Refresh();
    }

    internal static void StopRecording()
    {
        if (VoiceRecording) { VoiceRecording = false; VoiceKeyError = null; Refresh(); }
        if (!Recording) return;
        Recording = false;
        App.ReleaseHotkey();
        Refresh();
    }

    /// <summary>True while the window waits for VoiceType's new key. The keyboard hook hands it over: only there are left
    /// and right told apart, and Caps Lock does not flip on the way.</summary>
    internal static bool VoiceRecording { get; private set; }
    internal static string? VoiceKeyError { get; private set; }
    internal const string VoiceKeyId = "v:key";
    /// <summary>What has gone down while waiting: the modifiers, the last of them, the other key, and every key.</summary>
    private static uint _voiceMods, _voiceModKey, _voiceKey;
    private static readonly HashSet<uint> VoiceDown = [];

    internal static void StartVoiceRecording()
    {
        StopRecording();
        VoiceRecording = true;
        VoiceKeyError = null;
        ForgetVoiceKeys();
        Win32.SetFocus(Handle);
        Refresh();
    }

    private static void ForgetVoiceKeys()
    {
        _voiceMods = _voiceModKey = _voiceKey = 0;
        VoiceDown.Clear();
    }

    /// <summary>
    /// A key while waiting. What is held together counts, once the first of those keys is let go (so holding does not
    /// start a dictation at once): one key, two or more modifiers, or modifiers and a key.
    /// </summary>
    internal static bool RecordVoiceKey(uint vk, uint scan, bool down)
    {
        uint mod = vk switch
        {
            0x11 or 0xA2 or 0xA3 => Win32.MOD_CONTROL,
            0x12 or 0xA4 => Win32.MOD_ALT,   // not right Alt: with Greek it is AltGr
            0x10 or 0xA0 or 0xA1 => Win32.MOD_SHIFT,
            0x5B or 0x5C => Win32.MOD_WIN,
            _ => 0,
        };
        if (mod == Win32.MOD_CONTROL && scan == 0x21D) return true;   // the Ctrl that comes with AltGr
        if (down)
        {
            VoiceDown.Add(vk);
            if (mod != 0) { _voiceMods |= mod; _voiceModKey = vk; }
            else _voiceKey = vk;
            return true;
        }
        if (!VoiceDown.Contains(vk)) return false;   // it went down before
        (uint mods, uint key) = (_voiceMods, _voiceKey);
        if (key == 0 && BitOperations.PopCount(mods) == 1) (mods, key) = (0, _voiceModKey);   // one modifier: that very key
        ForgetVoiceKeys();
        if (mods == 0 && key == Win32.VK_ESCAPE) StopRecording();
        else if (!Voice.Allowed(mods, key))
        {
            VoiceKeyError = Texts.VoiceKeyRefused(mods != 0 ? Shortcut.Name(mods, key) : null, key == 0xA5);
            Refresh();
        }
        else if (mods != 0 && mods == S.HotkeyMods && key == S.HotkeyVk && S.Hotkey)
        {
            VoiceKeyError = Texts.VoiceKeyIsPause(Shortcut.Name(mods, key));
            Refresh();
        }
        else
        {
            StopRecording();
            App.OnMain(() => App.Change(s => (s.VoiceMods, s.VoiceKey) = (mods, key)));   // it writes a file: not inside the hook
        }
        return true;
    }

    private static void Record(int vk)
    {
        if (Shortcut.IsModifier(vk)) return;
        // The keys held when this key went down (GetKeyState follows the messages, not the live keyboard).
        static bool Held(int k) => (Win32.GetKeyState(k) & 0x8000) != 0;
        uint mods = (Held(0x11) ? Win32.MOD_CONTROL : 0) | (Held(0x12) ? Win32.MOD_ALT : 0)
                  | (Held(0x10) ? Win32.MOD_SHIFT : 0) | (Held(0x5B) || Held(0x5C) ? Win32.MOD_WIN : 0);
        if (vk == Win32.VK_ESCAPE && mods == 0) { HotkeyError = null; StopRecording(); return; }
        if (!Shortcut.Allowed(mods, (uint)vk)) { HotkeyError = Texts.HotkeyNeedsModifier; Refresh(); return; }
        // VoiceType would take the keys before the shortcut saw them.
        if (S.VoiceType && mods == S.VoiceMods && (uint)vk == S.VoiceKey) { HotkeyError = Texts.HotkeyIsVoice(Shortcut.Name(mods, (uint)vk)); Refresh(); return; }
        Recording = false;
        HotkeyError = App.SetHotkey(mods, (uint)vk) ? null : Texts.HotkeyTaken(Shortcut.Name(mods, (uint)vk));
        Refresh();
    }

    private static void Go(Page page)
    {
        StopRecording();
        HotkeyError = null;
        _appPicker = false;
        _menu = Menu.None;
        _page = page;
        _scroll = _maxScroll = 0;
        Refresh();
    }

    // ------------------------------------------------------------------ painting

    private static void Paint(nint hwnd)
    {
        Win32.PAINTSTRUCT ps;
        nint dc = Win32.BeginPaint(hwnd, &ps);
        Win32.RECT rc;
        Win32.GetClientRect(hwnd, &rc);
        int w = rc.right, h = rc.bottom;
        nint mem = Win32.CreateCompatibleDC(dc), bitmap = Win32.CreateCompatibleBitmap(dc, w, h), old = Win32.SelectObject(mem, bitmap);
        // By the time passed, so a slow frame moves further: the same speed on every PC (0.32 a frame of 16 ms).
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        float ms = _animating ? Math.Clamp((float)System.Diagnostics.Stopwatch.GetElapsedTime(_paintedAt, now).TotalMilliseconds, 1, 64) : 16;
        _ease = 1 - MathF.Pow(0.68f, ms / 16);
        _paintedAt = now;
        _animating = false;
        _editAt = null;
        _tip = null;
        Hots.Clear();
        using (var c = new Canvas(mem, _scale))
        {
            c.Clear(Pal.Bg);
            if (_onboarding) DrawWelcome(c); else { DrawSidebar(c); DrawScrolledPage(c); }
            if (_menu != Menu.None && (_onboarding || _page != Page.Models)) _menu = Menu.None;
            if (_menu != Menu.None && _dialog == Dialog.None) DrawMenu(c);
            if (_tip is { } tip && _dialog == Dialog.None) DrawTip(c, tip.At, tip.Text);
            if (_dialog != Dialog.None)
            {
                Hots.Clear();   // the page behind is not clickable
                _editAt = null;
                DrawDialog(c);
            }
            DrawChrome(c);
        }
        Win32.BitBlt(dc, 0, 0, w, h, mem, 0, 0, Win32.SRCCOPY);
        Win32.SelectObject(mem, old);
        Win32.DeleteObject(bitmap);
        Win32.DeleteDC(mem);
        Win32.EndPaint(hwnd, &ps);

        if (_editAt is RectF r)
        {
            int ex = (int)MathF.Round(r.X * _scale), ey = (int)MathF.Round(r.Y * _scale);
            Win32.MoveWindow(Edit, ex, ey, (int)MathF.Round(r.W * _scale), (int)MathF.Round(r.H * _scale), true);
            Win32.ShowWindow(Edit, Win32.SW_SHOW);
        }
        else if (Edit != 0)
        {
            if (Win32.GetFocus() == Edit) Win32.SetFocus(hwnd);
            Win32.ShowWindow(Edit, Win32.SW_HIDE);
        }
        if (_animating) Win32.SetTimer(hwnd, AnimTimer, 15, 0);
    }

    /// <summary>Eases a value toward its target over a few frames; asks for another frame until it gets there.</summary>
    private static float Anim(string key, float target)
    {
        if (!Anims.TryGetValue(key, out float v)) v = target;
        v += (target - v) * _ease;
        if (MathF.Abs(target - v) < 0.01f) v = target; else _animating = true;
        Anims[key] = v;
        return v;
    }

    private static void Hotspot(string id, RectF r, Action click, bool focusable = true)
    {
        if (_inPage && _scroll != 0) r = new RectF(r.X, r.Y - _scroll, r.W, r.H);
        Hots.Add(new Hot(id, r, click, focusable, _inPage));
    }

    /// <summary>The page, moved up by the scroll, clipped below the top strip; a thin bar shows where it is.</summary>
    private static void DrawScrolledPage(Canvas c)
    {
        bool overlay = _appPicker;
        c.Clip(new RectF(Side, _scroll > 0 ? PageTop : 0, W - Side, H));
        c.Shift(-_scroll);
        c.Bottom = 0;
        _inPage = true;
        try { DrawPage(c); }
        finally { _inPage = false; c.Shift(_scroll); c.Unclip(); }
        if (!overlay)
        {
            float max = c.Bottom + 24 > H ? c.Bottom + 24 - H : 0;
            if (MathF.Abs(max - _maxScroll) > 0.5f) _maxScroll = max;
            if (_scroll > _maxScroll) { _scroll = _maxScroll; Refresh(); }
        }
        if (_maxScroll > 0)
        {
            float top = PageTop + 8, track = H - 12 - top, contentH = H + _maxScroll;
            float thumb = Math.Max(36, track * H / contentH), at = top + (track - thumb) * (_scroll / _maxScroll);
            c.Fill(new RectF(W - 9, at, 4, thumb), 0x66B9AEA4, 2);
        }
    }


    private static void Scroll(float by)
    {
        if (_menu != Menu.None) { MenuScroll(by > 0 ? 1 : -1); return; }
        if (_onboarding || _dialog != Dialog.None || _appPicker || _maxScroll <= 0) return;
        float to = Math.Clamp(_scroll + by, 0, _maxScroll);
        if (to == _scroll) return;
        _scroll = to;
        Refresh();
    }
    // ------------------------------------------------------------------ the ⓘ notes

    private static (RectF At, string Text)? _tip;

    /// <summary>A small ⓘ: pointing at it, or reaching it with Tab, explains the thing beside it.</summary>
    private static void Info(Canvas c, string id, float cx, float cy, string text)
    {
        bool shown = _hover == id || _focusVisible && _focus == id;
        uint color = Pal.Mix(Pal.Stone, Pal.ClayHi, MathF.Max(HoverOf(id), shown ? 1 : 0));
        c.Ring(cx, cy, 7, color, 1.3f);
        c.Circle(cx, cy - 3.2f, 1.1f, color);
        c.Line(cx, cy - 0.4f, cx, cy + 3.6f, color, 1.6f);
        var hit = new RectF(cx - 11, cy - 11, 22, 22);
        Hotspot(id, hit, () => { });   // over the row it sits on, so a click here flips nothing
        FocusRing(c, id, hit.Inflate(-2), 9);
        if (shown) _tip = (new RectF(hit.X, hit.Y - (_inPage ? _scroll : 0), hit.W, hit.H), text);
    }

    /// <summary>The note of an ⓘ, in a box below it (above, near the bottom of the window).</summary>
    private static void DrawTip(Canvas c, RectF at, string text)
    {
        const float w = 320, pad = 12;
        float h = c.Measure(text, Font.Small, w - 2 * pad).H + 2 * pad;
        float x = Math.Clamp(at.X + at.W / 2 - w / 2, Side + 10, W - w - 14);
        float y = at.Bottom + 4;
        if (y + h > H - 10) y = at.Y - 4 - h;
        var box = new RectF(x, y, w, h);
        for (int i = 4; i >= 1; i--)   // a soft shadow
            c.Fill(new RectF(box.X - i, box.Y - i + 4, box.W + 2 * i, box.H + 2 * i), (uint)(0x1C - i * 4) << 24, 10 + i);
        c.Fill(box, 0xFF362D28, 10);
        c.Stroke(box, Pal.ClayLow, 10);
        c.Text(text, x + pad, y + pad, w - 2 * pad, Font.Small, Pal.Cream);
    }

    private static float HoverOf(string id) => Anim("hover:" + id, _hover == id ? 1 : 0);
    private static bool Pressed(string id) => _pressed == id && _hover == id;

    private static void FocusRing(Canvas c, string id, RectF r, float radius)
    {
        if (_focusVisible && _focus == id) c.Stroke(r.Inflate(3), Pal.Clay, radius + 3, 2);
    }

    /// <summary>Minimise and close, top right.</summary>
    private static void DrawChrome(Canvas c)
    {
        var close = new RectF(W - 46, 0, 46, 34);
        var min = new RectF(W - 92, 0, 46, 34);
        float hc = HoverOf("close"), hm = HoverOf("min");
        if (hc > 0) c.Fill(close, Pal.Mix(0x00000000 | (Pal.Close & 0xFFFFFF), Pal.Close, hc));
        if (hm > 0) c.Fill(min, Pal.Mix(0x00FFFFFF, 0x1FFFFFFF, hm));
        uint glyph = Pal.Mix(Pal.Text2, 0xFFFFFFFF, hc);
        c.Line(close.X + 18, 12, close.X + 28, 22, glyph, 1.2f);
        c.Line(close.X + 28, 12, close.X + 18, 22, glyph, 1.2f);
        c.Line(min.X + 18, 17.5f, min.X + 28, 17.5f, Pal.Mix(Pal.Text2, Pal.Cream, hm), 1.2f);
        Hotspot("close", close, Close, false);
        Hotspot("min", min, () => Win32.ShowWindow(Handle, Win32.SW_MINIMIZE), false);
        c.Stroke(new RectF(0, 0, W, H), Pal.Line, 0, 1);
    }

    // ------------------------------------------------------------------ controls

    /// <summary>The ρ mark, drawn from the icon art at the screen's real pixel size.</summary>
    private static void Mark(Canvas c, float x, float y, float size, IconArt.Style style, int styleKey = 0)
    {
        int px = (int)MathF.Round(size * _scale);
        if (!Marks.TryGetValue((px, styleKey), out var mark))
        {
            uint[] pixels = IconArt.Pixels(px, style);
            void* memory = NativeMemory.Alloc((nuint)(pixels.Length * 4));
            fixed (uint* p = pixels) Buffer.MemoryCopy(p, memory, pixels.Length * 4, pixels.Length * 4);
            nint image;
            GdipCreateBitmapFromScan0(px, px, px * 4, PixelFormat32bppArgb, memory, &image);
            mark = (image, (nint)memory);
            Marks[(px, styleKey)] = mark;
        }
        c.Image(mark.Image, new RectF(x, y, size, size));
    }

    private static void Toggle(Canvas c, string id, float x, float y, bool on, float hover, bool gray = false)
    {
        float t = Anim("toggle:" + id, on && !gray ? 1 : 0);
        var track = new RectF(x, y, 42, 24);
        uint fill = Pal.Mix(Pal.OffTrack, Pal.Clay, t);
        fill = Pal.Mix(fill, on ? Pal.ClayHi : 0xFF5A4F48, hover * 0.6f);
        c.Fill(track, gray ? Pal.Line : fill, 12);
        c.Circle(x + 12 + t * 18, y + 12, 8, gray ? Pal.Dim : Pal.Mix(Pal.KnobOff, Pal.Cream, t));
    }

    /// <summary>A row's height; <paramref name="reserve"/> is room kept free on the right, left of the switch;
    /// <paramref name="pad"/> the space above and below the text.</summary>
    private static float RowHeight(Canvas c, float w, string title, string desc, float reserve = 0, float pad = 11) =>
        Math.Max(32 + 2 * pad, pad + c.Measure(title, Font.BodyBold, w - 96 - reserve).H + (desc.Length > 0 ? 3 + c.Measure(desc, Font.Small, w - 96 - reserve).H : 0) + pad);

    /// <summary>A setting with a switch on the right; the whole row is clickable. <paramref name="gray"/>: what it belongs
    /// to is off, so it shows as off and does nothing (the choice itself is kept).</summary>
    private static float ToggleRow(Canvas c, string id, float x, float y, float w, string title, string desc, bool on, Action flip, bool first, bool enabled = true,
        float reserve = 0, uint descColor = Pal.Stone, bool gray = false, float pad = 11)
    {
        float h = RowHeight(c, w, title, desc, reserve, pad);
        var row = new RectF(x, y, w, h);
        float hover = enabled && !gray ? HoverOf(id) : 0;
        if (hover > 0) c.Fill(row.Inflate(-1), Pal.Mix(0x00322A25, Pal.CardHover, hover), 9);
        if (!first) c.Line(x + 18, y, x + w - 18, y, Pal.Line);
        float tw = w - 96 - reserve;
        float th = c.Measure(title, Font.BodyBold, tw).H, dh = desc.Length > 0 ? c.Measure(desc, Font.Small, tw).H + 3 : 0;
        float ty = y + (h - th - dh) / 2;
        c.Text(title, x + 18, ty, tw, Font.BodyBold, gray ? Pal.Dim : enabled ? Pal.Cream : Pal.Stone);
        if (desc.Length > 0) c.Text(desc, x + 18, ty + th + 3, tw, Font.Small, gray ? Pal.Dim : descColor);
        if (gray) Toggle(c, id, x + w - 60, y + h / 2 - 12, on, 0, true);
        else if (enabled)
        {
            Toggle(c, id, x + w - 60, y + h / 2 - 12, on, hover);
            Hotspot(id, row, flip);
            FocusRing(c, id, row.Inflate(-2), 9);
        }
        else c.Text(Texts.Soon, x + w - 140, y + h / 2 - 8, 122, Font.SmallBold, Pal.Ochre, Align.Far);
        return h;
    }

    /// <summary>A row of choices, one picked (a sliding clay pill marks it).</summary>
    private static void Segmented(Canvas c, string id, float x, float y, float w, string[] options, int selected, Action<int> pick, bool gray = false)
    {
        var box = new RectF(x, y, w, 38);
        c.Fill(box, Pal.Field, 10);
        c.Stroke(box, Pal.Line, 10);
        float sw = (w - 8) / options.Length;
        float at = Anim("seg:" + id, selected);
        c.Fill(new RectF(x + 4 + at * sw, y + 4, sw, 30), gray ? Pal.Line : Pal.Clay, 7);
        for (int i = 0; i < options.Length; i++)
        {
            int k = i;
            string sid = $"{id}:{i}";
            var r = new RectF(x + 4 + i * sw, y + 4, sw, 30);
            if (gray) { c.Centered(options[i], r, Font.BodyBold, Pal.Dim); continue; }
            float hover = HoverOf(sid);
            float near = 1 - Math.Clamp(MathF.Abs(at - i), 0, 1);
            uint color = Pal.Mix(Pal.Mix(Pal.Text2, Pal.Cream, hover), Pal.Ink, near);
            c.Centered(options[i], r, Font.BodyBold, color);
            Hotspot(sid, r, () => pick(k));
            FocusRing(c, sid, r, 7);
        }
    }

    private static float ButtonWidth(Canvas c, string text) => c.Measure(text, Font.BodyBold).W + 34;

    private static void Button(Canvas c, string id, RectF r, string text, bool primary, Action click, bool danger = false)
    {
        float hover = HoverOf(id);
        bool down = Pressed(id);
        if (danger)
        {
            c.Fill(r, down ? 0xFFA33A24 : Pal.Mix(Pal.Close, 0xFFD5553A, hover), 9);
            c.Centered(text, r, Font.BodyBold, 0xFFFFFFFF);
        }
        else if (primary)
        {
            uint fill = Pal.Mix(Pal.Clay, Pal.ClayHi, hover);
            if (down) fill = Pal.ClayLow;
            c.Fill(r, fill, 9);
            c.Centered(text, r, Font.BodyBold, Pal.Ink);
        }
        else
        {
            c.Fill(r, down ? Pal.Line : Pal.Mix(Pal.Card, Pal.CardHover, hover), 9);
            c.Stroke(r, Pal.Mix(Pal.Line, 0xFF4E443D, hover), 9);
            c.Centered(text, r, Font.BodyBold, Pal.Cream);
        }
        Hotspot(id, r, click);
        FocusRing(c, id, r, 9);
    }

    /// <summary>Places a button from its left edge and returns where the next one can start.</summary>
    private static float ButtonAt(Canvas c, string id, float x, float y, string text, bool primary, Action click)
    {
        float w = ButtonWidth(c, text);
        Button(c, id, new RectF(x, y, w, 36), text, primary, click);
        return x + w + 10;
    }

    private static void Card(Canvas c, RectF r)
    {
        c.Fill(r, Pal.Card, 12);
        c.Stroke(r, Pal.Line, 12);
    }

    /// <summary>A small caps label above a section.</summary>
    private static float Label(Canvas c, string text, float x, float y)
    {
        c.Text(Caps(text), x, y, 400, Font.Label, Pal.Stone);
        return y + 22;
    }

    /// <summary>Capitals as Greek writes them: without accents (ΤΑΧΥΤΗΤΑ, not ΤΑΧΎΤΗΤΑ).</summary>
    private static string Caps(string text)
    {
        const string accented = "άέήίόύώΐΰΆΈΉΊΌΎΏς", plain = "αεηιουωϊϋΑΕΗΙΟΥΩσ";
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            int k = accented.IndexOf(chars[i]);
            if (k >= 0) chars[i] = plain[k];
        }
        return new string(chars).ToUpperInvariant();
    }

    /// <summary>A text box to try the app in: a real Windows edit control placed over the drawn frame.</summary>
    private static void TryBox(Canvas c, RectF r, EditUse use = EditUse.Try)
    {
        UseEdit(use);
        bool focused = Edit != 0 && Win32.GetFocus() == Edit;
        c.Fill(r, Pal.Field, 9);
        c.Stroke(r, focused ? Pal.Clay : Pal.Line, 9, focused ? 1.5f : 1);
        float eh = 22;
        _editAt = new RectF(r.X + 14, r.Y + (r.H - eh) / 2 - (_inPage ? _scroll : 0), r.W - 28, eh);
        if (_editAt is RectF e && (e.Y < PageTop || e.Bottom > H - 4)) _editAt = null;   // a real window: never half out of sight
        Hotspot(EditHot, r, () => Win32.SetFocus(Edit));
    }
}
