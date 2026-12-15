using System.Runtime.InteropServices;

namespace GreekAIFlow.App;

/// <summary>
/// The tray icon, its menu and the keyboard hook. Everything runs on one thread: Windows calls the hooks and the
/// window procedure from the message loop in <see cref="Run"/>.
/// </summary>
internal static unsafe class App
{
    public const string Version = "0.3.0";

    private const uint TrayMessage = Win32.WM_APP + 1;
    private const int HotkeyId = 1;
    private const nuint FlushTimer = 1;
    private const int PauseBeforeFlushMs = 1200;
    /// <summary>Marks the app's own input, so the hook can tell it from the user's.</summary>
    private const nuint Mark = 0x47414631;

    private enum Cmd { Toggle = 1, OffHere, Spelling, SwitchKeyboard, DoubleShift, Hotkey, Startup, KeptWords, About, Exit }

    private static Settings _settings = null!;
    private static LayoutEngine _engine = null!;
    private static InputPipeline _pipeline = null!;
    private static Keyboards _keyboards = null!;
    private static nint _window, _keyHook, _mouseHook, _iconOn, _iconOff, _iconOffHere;
    private static uint _taskbarCreated;
    private static nint _foreground;
    private static string _app = "";            // the program the user last typed in
    private static bool _offHere;
    private static bool _capsLock;
    private static long _lastKeyAt, _flushedFor = -1;
    private static readonly List<Output> Send = new();
    private static Win32.INPUT[] _inputs = new Win32.INPUT[64];
    private static int _inputCount;

    public static int Run(CharModel model)
    {
        _settings = Settings.Load();
        _engine = new LayoutEngine(model);
        _engine.ReplaceKeptWords(Settings.LoadKeptWords());
        _engine.WordKeptAsTyped += Settings.AddKeptWord;
        _pipeline = new InputPipeline(_engine);
        _keyboards = new Keyboards();
        ApplySettings();

        UseDarkMenusIfWindowsDoes();
        nint instance = Win32.GetModuleHandle(null);
        fixed (char* className = "GreekAIFlow.Tray")
        {
            var wc = new Win32.WNDCLASSEXW
            {
                cbSize = (uint)sizeof(Win32.WNDCLASSEXW),
                lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WindowProc,
                hInstance = instance,
                lpszClassName = className,
            };
            if (Win32.RegisterClassEx(&wc) == 0) return Fail("RegisterClassEx");
        }
        _window = Win32.CreateWindowEx(0, "GreekAIFlow.Tray", Texts.Name, 0, 0, 0, 0, 0, 0, 0, instance, 0);
        if (_window == 0) return Fail("CreateWindowEx");
        _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");

        int size = Math.Max(16, Win32.GetSystemMetrics(Win32.SM_CXSMICON));
        _iconOn = IconArt.Make(size, IconArt.On);
        _iconOff = IconArt.Make(size, IconArt.Paused);
        _iconOffHere = IconArt.Make(size, IconArt.OffHere);
        AddTrayIcon();

        _capsLock = (Win32.GetKeyState(InputPipeline.VkCapital) & 1) != 0;
        nint module = Win32.GetModuleHandle(null);
        _keyHook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, &KeyProc, module, 0);
        _mouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, &MouseProc, module, 0);
        if (_keyHook == 0)
        {
            Win32.MessageBox(0, Texts.HookError, Texts.Name, Win32.MB_OK | Win32.MB_ICONERROR);
            return 1;
        }
        if (_settings.Hotkey) RegisterHotkey();
        Win32.SetTimer(_window, FlushTimer, 200, 0);

        if (!_keyboards.HasGreek) Balloon(Texts.NoGreekTitle, Texts.NoGreek, Win32.NIIF_WARNING);
        else if (!_settings.Welcomed)
        {
            Balloon(Texts.WelcomeTitle, Texts.Welcome, Win32.NIIF_INFO);
            _settings.Welcomed = true;
            _settings.Save();
        }

        Win32.MSG msg;
        while (Win32.GetMessage(&msg, 0, 0, 0) > 0)
        {
            Win32.TranslateMessage(&msg);
            Win32.DispatchMessage(&msg);
        }
        return 0;
    }

    private static int Fail(string what)
    {
        Log(new InvalidOperationException($"{what} failed ({Marshal.GetLastPInvokeError()})"));
        return 1;
    }

    private static void Cleanup()
    {
        if (_keyHook != 0) Win32.UnhookWindowsHookEx(_keyHook);
        if (_mouseHook != 0) Win32.UnhookWindowsHookEx(_mouseHook);
        _keyHook = _mouseHook = 0;
        Win32.UnregisterHotKey(_window, HotkeyId);
        Win32.KillTimer(_window, FlushTimer);
        var data = TrayData();
        Win32.Shell_NotifyIcon(Win32.NIM_DELETE, &data);
    }

    // ------------------------------------------------------------------ window and tray

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case TrayMessage:
                    uint ev = (uint)(lParam & 0xFFFF);
                    if (ev == Win32.WM_CONTEXTMENU) ShowMenu();
                    else if (ev is Win32.NIN_SELECT or Win32.NIN_KEYSELECT) Toggle();
                    return 0;
                case Win32.WM_HOTKEY:
                    if (wParam == HotkeyId) Toggle();
                    return 0;
                case Win32.WM_TIMER:
                    if (wParam == (nint)FlushTimer) FlushWhenPaused();
                    return 0;
                case Win32.WM_CLOSE:
                    Win32.DestroyWindow(hwnd);
                    return 0;
                case Win32.WM_DESTROY:
                    Cleanup();   // remove the tray icon while the window still exists
                    Win32.PostQuitMessage(0);
                    return 0;
            }
            if (msg == _taskbarCreated && msg != 0) { AddTrayIcon(); return 0; }   // Explorer restarted
        }
        catch (Exception e) { Log(e); }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static Win32.NOTIFYICONDATAW TrayData() => new()
    {
        cbSize = (uint)sizeof(Win32.NOTIFYICONDATAW),
        hWnd = _window,
        uID = 1,
    };

    private static void AddTrayIcon()
    {
        var data = TrayData();
        data.uFlags = Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP | Win32.NIF_SHOWTIP;
        data.uCallbackMessage = TrayMessage;
        data.hIcon = _shownIcon = CurrentIcon();
        _shownTip = CurrentTip();
        Win32.Copy(_shownTip, data.szTip, 128);
        Win32.Shell_NotifyIcon(Win32.NIM_ADD, &data);
        data.uVersion = Win32.NOTIFYICON_VERSION_4;
        Win32.Shell_NotifyIcon(Win32.NIM_SETVERSION, &data);
    }

    private static nint CurrentIcon() => !_settings.On ? _iconOff : _offHere ? _iconOffHere : _iconOn;
    private static string CurrentTip() => !_settings.On ? Texts.TipOff : _offHere ? Texts.TipOffHere(Display(_app)) : Texts.TipOn;

    private static void UpdateTrayIcon()
    {
        var data = TrayData();
        data.uFlags = Win32.NIF_ICON | Win32.NIF_TIP | Win32.NIF_SHOWTIP;
        data.hIcon = CurrentIcon();
        Win32.Copy(CurrentTip(), data.szTip, 128);
        Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, &data);
    }

    private static void Balloon(string title, string text, uint kind)
    {
        var data = TrayData();
        data.uFlags = Win32.NIF_INFO;
        data.dwInfoFlags = kind;
        Win32.Copy(title, data.szInfoTitle, 64);
        Win32.Copy(text, data.szInfo, 256);
        Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, &data);
    }

    private static void ShowMenu()
    {
        nint menu = Win32.CreatePopupMenu();
        nint options = Win32.CreatePopupMenu();
        static uint Check(bool on) => Win32.MF_STRING | (on ? Win32.MF_CHECKED : 0);
        string toggle = _settings.On ? Texts.TurnOff : Texts.TurnOn;
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.Toggle, _settings.Hotkey ? Texts.WithHotkey(toggle) : toggle);
        Win32.SetMenuDefaultItem(menu, (uint)Cmd.Toggle, 0);   // bold
        if (_app.Length > 0) Win32.AppendMenu(menu, Check(_settings.OffIn.Contains(_app)), (nuint)Cmd.OffHere, Texts.OffIn(Display(_app)));
        Win32.AppendMenu(menu, Win32.MF_SEPARATOR, 0, null);
        Win32.AppendMenu(menu, Check(_settings.Spelling), (nuint)Cmd.Spelling, Texts.Spelling);
        Win32.AppendMenu(options, Check(_settings.SwitchKeyboard), (nuint)Cmd.SwitchKeyboard, Texts.SwitchKeyboard);
        Win32.AppendMenu(options, Check(_settings.SwapOnDoubleShift), (nuint)Cmd.DoubleShift, Texts.DoubleShift);
        Win32.AppendMenu(options, Check(_settings.Hotkey), (nuint)Cmd.Hotkey, Texts.Hotkey);
        Win32.AppendMenu(options, Check(Settings.StartsWithWindows), (nuint)Cmd.Startup, Texts.Startup);
        Win32.AppendMenu(menu, Win32.MF_POPUP, (nuint)options, Texts.Options);
        Win32.AppendMenu(menu, Win32.MF_SEPARATOR, 0, null);
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.KeptWords, Texts.KeptWords);
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.About, Texts.About);
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.Exit, Texts.Exit);

        Win32.POINT p;
        Win32.GetCursorPos(&p);
        Win32.SetForegroundWindow(_window);   // without this the menu does not close when clicking elsewhere
        int cmd = Win32.TrackPopupMenuEx(menu, Win32.TPM_RETURNCMD | Win32.TPM_RIGHTBUTTON | Win32.TPM_BOTTOMALIGN | Win32.TPM_RIGHTALIGN, p.x, p.y, _window, 0);
        Win32.PostMessage(_window, Win32.WM_NULL, 0, 0);
        Win32.DestroyMenu(menu);   // destroys the submenu too
        if (cmd != 0) Do((Cmd)cmd);
    }

    private static void Do(Cmd cmd)
    {
        switch (cmd)
        {
            case Cmd.Toggle: Toggle(); return;
            case Cmd.OffHere:
                if (!_settings.OffIn.Remove(_app)) _settings.OffIn.Add(_app);
                break;
            case Cmd.Spelling: _settings.Spelling = !_settings.Spelling; break;
            case Cmd.SwitchKeyboard: _settings.SwitchKeyboard = !_settings.SwitchKeyboard; break;
            case Cmd.DoubleShift: _settings.SwapOnDoubleShift = !_settings.SwapOnDoubleShift; break;
            case Cmd.Hotkey:
                _settings.Hotkey = !_settings.Hotkey;
                if (_settings.Hotkey) RegisterHotkey(); else Win32.UnregisterHotKey(_window, HotkeyId);
                break;
            case Cmd.Startup:
                try { Settings.StartsWithWindows = !Settings.StartsWithWindows; } catch (Exception e) { Log(e); }
                return;
            case Cmd.KeptWords: OpenKeptWords(); return;
            case Cmd.About:
                Win32.MessageBox(_window, Texts.AboutText(Version), Texts.Name, Win32.MB_OK | Win32.MB_ICONINFORMATION | Win32.MB_SETFOREGROUND);
                return;
            case Cmd.Exit: Win32.DestroyWindow(_window); return;
        }
        _settings.Save();
        ApplySettings();
    }

    private static void Toggle()
    {
        _settings.On = !_settings.On;
        _settings.Save();
        ApplySettings();
    }

    private static void ApplySettings()
    {
        _engine.Settings = _engine.Settings with { Spelling = _settings.Spelling, SwitchKeyboard = _settings.SwitchKeyboard };
        _offHere = _app.Length > 0 && _settings.OffIn.Contains(_app);
        _pipeline.Enabled = _settings.On && !_offHere;
        _pipeline.SwapOnDoubleShift = _settings.SwapOnDoubleShift;
        _pipeline.Reset();
        nint icon = CurrentIcon();
        string tip = CurrentTip();
        if (_window != 0 && (icon != _shownIcon || tip != _shownTip))
        {
            _shownIcon = icon;
            _shownTip = tip;
            UpdateTrayIcon();
        }
    }

    private static nint _shownIcon;
    private static string _shownTip = "";

    private static void RegisterHotkey() =>
        Win32.RegisterHotKey(_window, HotkeyId, Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_NOREPEAT, 'G');

    private static string Display(string exe) => exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;

    private static void OpenKeptWords()
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            if (!File.Exists(Settings.KeptWordsFile)) File.WriteAllText(Settings.KeptWordsFile, "");
            Win32.ShellExecute(0, "open", Settings.KeptWordsFile, null, null, 1);
        }
        catch (Exception e) { Log(e); }
    }

    /// <summary>Dark menus on Windows 10 1903+ and 11 when Windows uses the dark theme (undocumented, so guarded).</summary>
    private static void UseDarkMenusIfWindowsDoes()
    {
        try
        {
            nint uxtheme = Win32.LoadLibrary("uxtheme.dll");
            if (uxtheme == 0) return;
            nint setMode = Win32.GetProcAddress(uxtheme, 135), flush = Win32.GetProcAddress(uxtheme, 136);
            if (setMode == 0) return;
            ((delegate* unmanaged<int, int>)setMode)(1);   // follow the system setting
            if (flush != 0) ((delegate* unmanaged<void>)flush)();
        }
        catch (Exception e) { Log(e); }
    }

    // ------------------------------------------------------------------ keyboard and mouse

    [UnmanagedCallersOnly]
    private static nint KeyProc(int code, nint wParam, nint lParam)
    {
        if (code < 0) return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        var info = (Win32.KBDLLHOOKSTRUCT*)lParam;
        if ((info->flags & Win32.LLKHF_INJECTED) != 0)
        {
            if (info->dwExtraInfo == Mark) _pipeline.Delivered();
            return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        }
        try
        {
            if (OnKey((int)wParam, (int)info->vkCode)) return 1;
        }
        catch (Exception e)
        {
            // Never break the user's typing: forget the state and let the key through.
            Log(e);
            _pipeline.Reset();
        }
        return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
    }

    private static bool OnKey(int msg, int vk)
    {
        bool down = msg is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
        nint window = Win32.GetForegroundWindow();
        if (window != _foreground)
        {
            _foreground = window;
            string app = Win32.ProcessName(window);
            if (!app.Equals("GreekAIFlow.exe", StringComparison.OrdinalIgnoreCase)) _app = app;
            _capsLock = (Win32.GetKeyState(InputPipeline.VkCapital) & 1) != 0;
            ApplySettings();   // resets the engine and checks "keep off in this app"
        }
        if (down && vk == InputPipeline.VkCapital) _capsLock = !_capsLock;
        if (down) _lastKeyAt = Environment.TickCount64;
        bool shortcut = Win32.Down(InputPipeline.VkControl) || Win32.Down(InputPipeline.VkMenu) || Win32.Down(0x5B) || Win32.Down(0x5C);
        var raw = new RawKey(vk, down, _keyboards.Current(window), Win32.Down(InputPipeline.VkShift), _capsLock, shortcut);
        bool swallow = _pipeline.OnKey(raw, Send);
        Emit(window);
        if (_pipeline.PendingSwap)
        {
            _pipeline.Swap(_keyboards.Current(window), Send);
            Emit(window);
        }
        return swallow;
    }

    [UnmanagedCallersOnly]
    private static nint MouseProc(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (int)wParam is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN or Win32.WM_XBUTTONDOWN)
        {
            try { _pipeline.Reset(); } catch (Exception e) { Log(e); }   // the caret may have moved
        }
        return Win32.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    /// <summary>With spelling on, the last word is judged when the next one ends, or here, once typing pauses.</summary>
    private static void FlushWhenPaused()
    {
        long last = _lastKeyAt;
        if (!_pipeline.Enabled || !_settings.Spelling || last == _flushedFor || Environment.TickCount64 - last < PauseBeforeFlushMs) return;
        _flushedFor = last;
        nint window = Win32.GetForegroundWindow();
        if (window != _foreground) return;
        _pipeline.Flush(Send);
        Emit(window);
    }

    /// <summary>Sends what the pipeline asked for: keys, text and keyboard switches, in order.</summary>
    private static void Emit(nint window)
    {
        foreach (Output o in Send)
        {
            switch (o.Kind)
            {
                case OutputKind.Key when o.Char != '\0': AddChar(o.Char); break;
                case OutputKind.Key: AddKey((ushort)o.Vk); break;
                case OutputKind.Backspaces: for (int i = 0; i < o.Count; i++) AddKey(InputPipeline.VkBack); break;
                case OutputKind.Text:
                    foreach (char c in o.Text) { if (c == '\n') AddKey(InputPipeline.VkReturn); else AddChar(c); }
                    break;
                case OutputKind.SwitchLayout:
                    SendInputs();
                    _keyboards.Switch(window, o.Layout);
                    break;
            }
        }
        SendInputs();
        Send.Clear();
    }

    private static void SendInputs()
    {
        if (_inputCount == 0) return;
        fixed (Win32.INPUT* p = _inputs)
        {
            uint sent = Win32.SendInput((uint)_inputCount, p, sizeof(Win32.INPUT));
            _pipeline.Sent((int)sent);
        }
        _inputCount = 0;
    }

    private static void AddKey(ushort vk)
    {
        Add(vk, 0, 0);
        Add(vk, 0, Win32.KEYEVENTF_KEYUP);
    }

    private static void AddChar(char c)
    {
        Add(0, c, Win32.KEYEVENTF_UNICODE);
        Add(0, c, Win32.KEYEVENTF_UNICODE | Win32.KEYEVENTF_KEYUP);
    }

    private static void Add(ushort vk, ushort scan, uint flags)
    {
        if (_inputCount == _inputs.Length) Array.Resize(ref _inputs, _inputs.Length * 2);
        _inputs[_inputCount++] = new Win32.INPUT
        {
            type = Win32.INPUT_KEYBOARD,
            ki = new Win32.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = Mark },
        };
    }

    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Settings.ErrorLog, $"{DateTime.Now:s} {e}\n");
        }
        catch { }
    }
}
