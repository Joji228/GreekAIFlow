using System.Runtime.InteropServices;

namespace GreekAIFlow.App;

/// <summary>
/// The tray icon, its menu and the keyboard hook. Everything runs on one thread: Windows calls the hooks and the
/// window procedure from the message loop in <see cref="Run"/>.
/// </summary>
internal static unsafe class App
{
    /// <summary>The version from the project file (such as "0.6.1"), so it always matches the release.</summary>
    public static readonly string Version = typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "0.0.0";
    public const string RepoUrl = "https://github.com/Joji228/GreekAIFlow";

    private const uint TrayMessage = Win32.WM_APP + 1;
    /// <summary>Sent by a second copy of the app, started while this one runs: open the window.</summary>
    public const uint OpenMessage = Win32.WM_APP + 2;
    public const string TrayClass = "GreekAIFlow.Tray";
    private const int HotkeyId = 1;
    private const nuint FlushTimer = 1, UpdateTimer = 2;
    private const uint MainMessage = Win32.WM_APP + 3;   // work handed back to this thread (see OnMain)
    private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> MainWork = new();
    private static DateTime _nextUpdateCheck = DateTime.MaxValue;
    private static string? _balloonFor;   // what a click on the shown notification does: "update" or null
    private const int PauseBeforeFlushMs = 1200;
    /// <summary>Marks the app's own input, so the hook can tell it from the user's.</summary>
    private const nuint Mark = 0x47414631;

    private enum Cmd { Open = 1, Toggle, OffHere, Spelling, SwitchKeyboard, DoubleShift, Hotkey, Startup, Update, Exit, VoiceType, CopyDictation }

    private static Settings _settings = null!;
    private static LayoutEngine _engine = null!;
    private static InputPipeline _pipeline = null!;
    private static Keyboards _keyboards = null!;
    private static nint _window, _keyHook, _mouseHook, _iconOn, _iconOff, _iconOffHere;
    private static uint _taskbarCreated;
    private static nint _foreground;
    private static string _app = "";            // the program the user last typed in
    private static bool _offHere;
    private static bool _capsLock, _capsHeld;
    private static long _lastKeyAt, _flushedFor = -1;
    /// <summary>When the keyboard hook was last set again (see <see cref="RenewHookWhenIdle"/>).</summary>
    private static long _hookSetAt;
    private static bool _renewHook;
    private static readonly List<Output> Send = new();
    private static Win32.INPUT[] _inputs = new Win32.INPUT[64];
    private static int _inputCount;
    private static long _keyTicks, _keyCount;
    private static readonly List<string> Recent = new();
    private static List<string> _keptWords = new();

    // ------------------------------------------------------------------ what the window shows and changes

    public static Settings Settings => _settings;
    public static Keyboards Keyboards => _keyboards;
    public static CharModel Model { get; private set; } = null!;
    public static long ModelLoadMs { get; private set; }
    /// <summary>Embedding, two GRU layers and the output layer, all of width Hidden.</summary>
    public static long Parameters => (long)Model.VocabSize * Model.Hidden * 2 + Model.VocabSize
                                     + (long)Model.Layers * 3 * (2L * Model.Hidden * Model.Hidden + 2 * Model.Hidden);
    public static long FixesSession { get; private set; }
    public static long FixesTotal => _settings.FixesTotal;
    /// <summary>Average time the engine took per key press, in milliseconds (NaN before the first key).</summary>
    public static double KeyMs => _keyCount == 0 ? double.NaN : _keyTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / _keyCount;
    public static IReadOnlyList<string> RecentApps => Recent;
    public static IReadOnlyList<string> KeptWords => _keptWords;
    public static string OffHereApp => _offHere ? Display(_app) : "";
    public static bool StartsWithWindows { get; private set; }

    /// <summary>Only what drawing the window needs, for the page check: no tray, no hooks, nothing saved.</summary>
    public static void PreparePages(Settings settings, CharModel model, long loadMs)
    {
        _settings = settings;
        Model = model;
        ModelLoadMs = loadMs;
        HotkeyWorks = true;
        _keptWords = [];
        _keyboards = new Keyboards();   // the welcome says which ones are there
        Models.PreparePages(settings);
    }

    /// <summary>Changes settings from the window, then saves and applies them.</summary>
    public static void Change(Action<Settings> change)
    {
        var hotkey = (_settings.Hotkey, _settings.HotkeyMods, _settings.HotkeyVk);
        change(_settings);
        if ((_settings.Hotkey, _settings.HotkeyMods, _settings.HotkeyVk) != hotkey)
        {
            Win32.UnregisterHotKey(_window, HotkeyId);
            HotkeyWorks = false;
            if (_settings.Hotkey) RegisterHotkey();
        }
        _settings.Save();
        ApplySettings();
    }

    /// <summary>Set once the user uninstalls: from then on nothing is written to disk.</summary>
    public static bool Uninstalled { get; private set; }

    /// <summary>The exe's own file name, such as "GreekAIFlow-0.5.0.exe".</summary>
    public static string ExeName => Path.GetFileName(Environment.ProcessPath) ?? "GreekAIFlow.exe";

    /// <summary>
    /// Removes everything the app keeps on this PC: its folder in %AppData% (settings, words left alone, error log)
    /// and the start-with-Windows entry. The exe stays; run again, it starts from the welcome.
    /// </summary>
    public static bool Uninstall()
    {
        Uninstalled = true;
        _pipeline.Enabled = false;
        Voice.Stop();
        bool ok = true;
        try { Settings.StartsWithWindows = false; } catch { ok = false; }
        try { if (Directory.Exists(Settings.Folder)) Directory.Delete(Settings.Folder, true); } catch { ok = false; }
        Models.RemoveAll();
        try { Updater.RemoveDownloads(); } catch { ok = false; }
        StartsWithWindows = false;
        return ok;
    }

    /// <summary>Closes the app: removes the tray icon and ends.</summary>
    public static void Quit() => Win32.PostMessage(_window, Win32.WM_CLOSE, 0, 0);

    /// <summary>Runs an action on the app's own thread (from the updater's background work).</summary>
    public static void OnMain(Action action)
    {
        MainWork.Enqueue(action);
        if (_window != 0) Win32.PostMessage(_window, MainMessage, 0, 0);
    }

    /// <summary>A notification by the clock; a click on it installs the update it announces.</summary>
    public static void Notify(string title, string text)
    {
        Balloon(title, text, Win32.NIIF_INFO);
        _balloonFor = "update";
    }

    /// <summary>A notification by the clock that a click only closes.</summary>
    public static void Say(string title, string text) => Balloon(title, text, Win32.NIIF_INFO);

    /// <summary>Runs a new version's setup over the installed copy and quits; it brings the app back (see Updater).</summary>
    public static void RunSetup(string setup)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup)
        {
            UseShellExecute = false,
            ArgumentList = { "/SILENT", "/SP-", "/NORESTART", "/update=1" },   // only a progress bar, no questions
        });
        Quit();
    }

    /// <summary>Starts the new version and quits; the new copy waits for this one to exit, then removes this exe.</summary>
    public static void RestartInto(string exe)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                ArgumentList = { "--updated-from", Environment.ProcessPath ?? "" },
            });
            Quit();
        }
        catch (Exception e) { Log(e); }
    }

    /// <summary>Called by the new copy after an update.</summary>
    public static string? UpdatedFrom;

    /// <summary>The next daily check: today at 10:00 if that is still ahead, else tomorrow.</summary>
    private static DateTime NextTen()
    {
        DateTime ten = DateTime.Today.AddHours(10);
        return DateTime.Now < ten ? ten : ten.AddDays(1);
    }

    private static void ScheduleCheck(TimeSpan after)
    {
        DateTime at = DateTime.Now + after;
        if (at < _nextUpdateCheck) _nextUpdateCheck = at;
    }

    public static void SetLanguage(string language)
    {
        Change(s => s.Language = language);
        Texts.Use(language);
        Ui.LanguageChanged();
        ApplySettings();   // the tray tip
    }

    public static void FlipStartup()
    {
        try { Settings.StartsWithWindows = !StartsWithWindows; } catch (Exception e) { Log(e); }
        StartsWithWindows = Settings.StartsWithWindows;
        Ui.Refresh();
    }

    /// <summary>Set by the setup's own start of the app: the welcome steps open even if they were seen before.</summary>
    public static bool ShowWelcome;

    public static void FinishWelcome()
    {
        if (_settings.Welcomed) return;
        _settings.Welcomed = true;
        _settings.Save();
    }

    /// <summary>The window came to the front: the list of words may have been edited, keyboards added.</summary>
    public static void WindowActivated()
    {
        _keptWords = Settings.LoadKeptWords().ToList();
        _engine.ReplaceKeptWords(_keptWords);
        _keyboards.Refresh();
        StartsWithWindows = Settings.StartsWithWindows;
    }

    private static void MakeEngine(CharModel model)
    {
        _engine = new LayoutEngine(model) { Speller = _settings.Spellcheck ? Speller : null };
        _engine.ReplaceKeptWords(_keptWords);
        _engine.WordKeptAsTyped += word =>
        {
            if (_keptWords.Contains(word.Trim(), StringComparer.OrdinalIgnoreCase)) return;   // listed already
            Settings.AddKeptWord(word);
            _keptWords.Add(word.Trim());
            Ui.Refresh();
        };
        _pipeline = new InputPipeline(_engine);
    }

    /// <summary>The spellcheck model, once loaded (null: not downloaded, switched off, or still loading).</summary>
    public static SpellModel? Speller { get; private set; }
    public static bool SpellerLoading { get; private set; }
    public static string? SpellerError { get; private set; }

    /// <summary>The spellcheck model loaded now (the current one or, until it is updated, the first one).</summary>
    public static ModelInfo? SpellerInfo { get; private set; }

    /// <summary>Loads the spellcheck model in the background when it is downloaded and switched on.</summary>
    public static void LoadSpeller()
    {
        // Epsilon 2 picked but not here: carried over from developer mode, where the file had another name. Fetch it; until
        // then Epsilon 1.1 does the spelling.
        if (_settings.Spellcheck && _settings.Spellcheck2 && !Models.Installed(Models.Speller2) && !Models.DownloadFailed(Models.Speller2))
            Models.Download(Models.Speller2);
        if (Speller != null || SpellerLoading || !_settings.Spellcheck || Models.ActiveSpeller is not { } info) return;
        SpellerLoading = true;
        SpellerError = null;
        Task.Run(() =>
        {
            try
            {
                var speller = SpellModel.Load(Models.PathOf(info), int8: true);
                if (info == Models.Speller2) speller.AccentSure = Models.Speller2AccentSure;
                OnMain(() =>
                {
                    SpellerLoading = false;
                    if (!_settings.Spellcheck || Models.ActiveSpeller != info) { if (_settings.Spellcheck) LoadSpeller(); return; }
                    Speller = speller;
                    SpellerInfo = info;
                    _engine.Speller = speller;
                    _engine.Settings = _engine.Settings with { SpellSure = SpellSureFor(info) };
                    _pipeline.Reset();
                    Ui.Refresh();
                });
            }
            catch (Exception e)
            {
                OnMain(() => { Log(e); SpellerLoading = false; SpellerError = e.Message; Ui.Refresh(); });
            }
        });
        // Someone with the first spellcheck model gets the improved one by itself; it replaces the first once checked.
        if (Models.SpellerOutdated && !Models.DownloadFailed(Models.Speller)) Models.Download(Models.Speller);
    }

    public static void SpellerDownloaded(ModelInfo m)
    {
        if (m == Models.Speller)
        {
            if (Speller != null && SpellerInfo == Models.OldSpeller) DropSpeller();   // the first model: swap it for the new one
            try { File.Delete(Models.PathOf(Models.OldSpeller)); } catch (Exception e) { Log(e); }
        }
        if (_settings.Spellcheck) ApplySettings();   // loads it, if it is the one to use
    }

    /// <summary>Stops using the spellcheck model and frees its memory (switched off or deleted).</summary>
    public static void DropSpeller()
    {
        Speller = null;
        SpellerInfo = null;
        _engine.Speller = null;
        _engine.Settings = _engine.Settings with { SpellSure = Tested.SpellSure };
        _pipeline.Reset();
    }

    /// <summary>Switches to another model while running (from the Models page): a new engine, the same settings.</summary>
    public static void UseModel(CharModel model, long loadMs)
    {
        Model = model;
        ModelLoadMs = loadMs;
        MakeEngine(model);
        _keyTicks = _keyCount = 0;   // the speed shown is the new model's
        ApplySettings();
    }

    public static void Open(string target)
    {
        try
        {
            if (!target.Contains(':') || target.Length > 2 && target[1] == ':') Directory.CreateDirectory(target);
            Win32.ShellExecute(0, "open", target, null, null, 1);
        }
        catch (Exception e) { Log(e); }
    }

    public static int Run(Settings settings, CharModel model, long loadMs, Page? open)
    {
        Model = model;
        ModelLoadMs = loadMs;
        _settings = settings;
        Texts.Use(_settings.Language);
        Settings.MoveStartupHere();
        StartsWithWindows = Settings.StartsWithWindows;
        _keptWords = Settings.LoadKeptWords().ToList();
        MakeEngine(model);
        _keyboards = new Keyboards();
        Voice.Look();
        ApplySettings();

        UseDarkMenusIfWindowsDoes();
        nint instance = Win32.GetModuleHandle(null);
        fixed (char* className = TrayClass)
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
        _window = Win32.CreateWindowEx(0, TrayClass, Texts.Name, 0, 0, 0, 0, 0, 0, 0, instance, 0);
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
        Win32.SetTimer(_window, UpdateTimer, 30_000, 0);
        HearLock();
        _nextUpdateCheck = NextTen();
        ScheduleCheck(TimeSpan.FromSeconds(60));   // on start, once the network is likely up
        if (UpdatedFrom != null) Updater.RemoveOld(UpdatedFrom);
        // one notification at start: a second one would take the first one's place before it is read
        string? updated = UpdatedFrom != null ? Texts.UpdatedTitle(Version) : null;

        if (!_settings.Welcomed || ShowWelcome) Ui.Open(Page.Home, onboarding: true);   // first run, or just installed
        else if (open != null) Ui.Open(open.Value);
        else if (!_keyboards.HasGreek) { Balloon(Texts.NoGreekTitle, Texts.NoGreek, Win32.NIIF_WARNING); updated = null; }
        else if (AnnounceNewModel(updated)) updated = null;
        if (updated != null) Balloon(updated, Texts.UpdatedBody, Win32.NIIF_INFO);

        Win32.MSG msg;
        while (Win32.GetMessage(&msg, 0, 0, 0) > 0)
        {
            Win32.TranslateMessage(&msg);
            Win32.DispatchMessage(&msg);
        }
        return 0;
    }

    /// <summary>
    /// Tells once, by the clock, of a newer model to take the place of one in use; a click opens the offer. Right after
    /// an update the same notification says both, with the update as its title. False: there was nothing to tell.
    /// </summary>
    private static bool AnnounceNewModel(string? updated)
    {
        if (Models.Offer is not { } n || !_settings.Announced.Add(n.New.Id)) return false;
        _settings.Save();
        Balloon(updated ?? Texts.NewerModelTitle, Texts.NewerModelToast(n.New.Name, n.Old.Name), Win32.NIIF_INFO);
        _balloonFor = "model";
        return true;
    }

    private static bool _hearsLock;

    /// <summary>Asks Windows to say when the screen is locked (see <see cref="Voice.Interrupt"/>). Right after sign-in
    /// its service may not be up yet: then a later tick of the timer asks again.</summary>
    private static void HearLock() => _hearsLock = _hearsLock || Win32.WTSRegisterSessionNotification(_window, Win32.NOTIFY_FOR_THIS_SESSION);

    private static int Fail(string what)
    {
        Log(new InvalidOperationException($"{what} failed ({Marshal.GetLastPInvokeError()})"));
        return 1;
    }

    private static void Cleanup()
    {
        Ui.Close();
        Voice.Stop();
        _settings.Save();   // the count of fixes
        if (_keyHook != 0) Win32.UnhookWindowsHookEx(_keyHook);
        if (_mouseHook != 0) Win32.UnhookWindowsHookEx(_mouseHook);
        _keyHook = _mouseHook = 0;
        Win32.UnregisterHotKey(_window, HotkeyId);
        Win32.KillTimer(_window, FlushTimer);
        if (_hearsLock) Win32.WTSUnRegisterSessionNotification(_window);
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
                    else if (ev == Win32.NIN_KEYSELECT) Ui.Open(Page.Home);
                    else if (ev == Win32.WM_LBUTTONDBLCLK) Ui.Open(Page.Home);
                    else if (ev == Win32.NIN_BALLOONUSERCLICK && _balloonFor == "update")
                    {
                        _balloonFor = null;
                        Updater.Install();   // first, so that no pop-up opens over its download
                        Ui.Open(Page.About);
                    }
                    else if (ev == Win32.NIN_BALLOONUSERCLICK && _balloonFor == "model")
                    {
                        _balloonFor = null;
                        Ui.Open(Page.Models);
                    }   // a single click does nothing, so it never pauses by accident
                    return 0;
                case OpenMessage:
                    Ui.Open(Page.Home);
                    return 0;
                case Win32.WM_HOTKEY:
                    if (wParam == HotkeyId) Toggle();
                    return 0;
                case Win32.WM_TIMER:
                    if (wParam == (nint)FlushTimer) { FlushWhenPaused(); RenewHookWhenIdle(); SaveWhenIdle(); }
                    else if (wParam == (nint)UpdateTimer)
                    {
                        HearLock();
                        if (DateTime.Now < _nextUpdateCheck) return 0;
                        _nextUpdateCheck = NextTen();
                        Updater.Check(manual: false);
                    }
                    return 0;
                case MainMessage:
                    while (MainWork.TryDequeue(out Action? work)) work();
                    return 0;
                case Win32.WM_WTSSESSION_CHANGE:
                    if (wParam is Win32.WTS_SESSION_LOCK or Win32.WTS_CONSOLE_DISCONNECT or Win32.WTS_REMOTE_DISCONNECT) Voice.Interrupt();
                    return 0;
                case Win32.WM_POWERBROADCAST:
                    if (wParam == Win32.PBT_APMSUSPEND) Voice.Interrupt();   // going to sleep
                    if (wParam is Win32.PBT_APMRESUMEAUTOMATIC or Win32.PBT_APMRESUMESUSPEND) ScheduleCheck(TimeSpan.FromSeconds(60));   // woke from sleep
                    break;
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
        _balloonFor = null;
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
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.Open, Texts.OpenWindow);
        Win32.SetMenuDefaultItem(menu, (uint)Cmd.Open, 0);   // bold: what a double click does
        Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.Toggle, _settings.Hotkey && HotkeyWorks ? Texts.WithHotkey(toggle) : toggle);
        if (_app.Length > 0) Win32.AppendMenu(menu, Check(_settings.OffIn.Contains(_app)), (nuint)Cmd.OffHere, Texts.OffIn(Display(_app)));
        Win32.AppendMenu(menu, Win32.MF_SEPARATOR, 0, null);
        Win32.AppendMenu(menu, Check(_settings.Spelling), (nuint)Cmd.Spelling, Texts.Spelling);
        if (Voice.Installed) Win32.AppendMenu(menu, Check(_settings.VoiceType), (nuint)Cmd.VoiceType, Texts.VoiceMenu);
        if (Voice.HasLast) Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.CopyDictation, Texts.VoiceCopy);
        Win32.AppendMenu(options, Check(_settings.SwitchKeyboard), (nuint)Cmd.SwitchKeyboard, Texts.SwitchKeyboard);
        Win32.AppendMenu(options, Check(_settings.SwapOnDoubleShift), (nuint)Cmd.DoubleShift, Texts.DoubleShift);
        Win32.AppendMenu(options, Check(_settings.Hotkey), (nuint)Cmd.Hotkey, Texts.HotkeyMenu);
        Win32.AppendMenu(options, Check(StartsWithWindows), (nuint)Cmd.Startup, Texts.Startup);
        Win32.AppendMenu(menu, Win32.MF_POPUP, (nuint)options, Texts.Options);
        Win32.AppendMenu(menu, Win32.MF_SEPARATOR, 0, null);
        if (Updater.Now == Updater.State.Available) Win32.AppendMenu(menu, Win32.MF_STRING, (nuint)Cmd.Update, Texts.UpdateTo(Updater.Latest));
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
            case Cmd.Open: Ui.Open(Page.Home); return;
            case Cmd.Toggle: Toggle(); return;
            case Cmd.OffHere:
                if (!_settings.OffIn.Remove(_app)) _settings.OffIn.Add(_app);
                break;
            case Cmd.Spelling: _settings.Spelling = !_settings.Spelling; break;
            case Cmd.SwitchKeyboard: _settings.SwitchKeyboard = !_settings.SwitchKeyboard; break;
            case Cmd.DoubleShift: _settings.SwapOnDoubleShift = !_settings.SwapOnDoubleShift; break;
            case Cmd.Hotkey: Change(s => s.Hotkey = !s.Hotkey); return;
            case Cmd.Startup: FlipStartup(); return;
            case Cmd.VoiceType: Change(s => s.VoiceType = !s.VoiceType); return;
            case Cmd.CopyDictation: Voice.CopyLast(); return;
            case Cmd.Update: Ui.Open(Page.About); Updater.Install(); return;
            case Cmd.Exit: Win32.DestroyWindow(_window); return;
        }
        _settings.Save();
        ApplySettings();
    }

    public static void Toggle()
    {
        _settings.On = !_settings.On;
        _settings.Save();
        ApplySettings();
    }

    private static readonly LayoutSettings Tested = new();

    /// <summary>How sure the spellcheck model must be to fix a word: Epsilon 2 Spellcheck was tested at its own level.</summary>
    private static double SpellSureFor(ModelInfo? info) => info == Models.Speller2 ? Models.Speller2Sure : Tested.SpellSure;

    private static void ApplySettings()
    {
        _engine.Settings = _engine.Settings with
        {
            Spelling = _settings.Spelling,
            SwitchKeyboard = _settings.SwitchKeyboard,
            RememberUndoneWords = _settings.RememberUndone,
            Margin = _settings.Sureness switch { 0 => 4.5, 2 => 2.0, _ => Tested.Margin },   // the margins tested for each choice
            SpellBudgetMs = 60,   // a slower check is dropped (the word stays as typed), so typing never stalls
            SpellSure = SpellSureFor(SpellerInfo),
        };
        // "Fix typos": the typo search (TypoSearch) looks before the spellcheck model does, with either spellcheck model.
        bool search = _settings.TypoFix && _settings.Spelling;
        if (search != (_engine.Search != null))
            _engine.Search = !search ? null
                : new TypoSearch(Model) { Gate = 11, PickerMargin = 3.0, Known = Models.Words, UnknownMargin = 2.75,
                                          Width = 24, Letters = 12, Keep = 10, BudgetMs = 80, KeyBudgetMs = 100 };
        if (Speller != null && SpellerInfo != Models.ActiveSpeller) DropSpeller();   // the other spellcheck model was picked
        if (!_settings.Spellcheck && Speller != null) DropSpeller();
        else if (_settings.Spellcheck && Speller == null) LoadSpeller();
        _offHere = _app.Length > 0 && _settings.OffIn.Contains(_app) && (Ui.Handle == 0 || _foreground != Ui.Handle);
        _pipeline.Enabled = _settings.On && !_offHere && !Uninstalled;
        _pipeline.SwapOnDoubleShift = _settings.SwapOnDoubleShift;
        _pipeline.Reset();
        Voice.Apply(_settings);
        nint icon = CurrentIcon();
        string tip = CurrentTip();
        if (_window != 0 && (icon != _shownIcon || tip != _shownTip))
        {
            _shownIcon = icon;
            _shownTip = tip;
            UpdateTrayIcon();
        }
        Ui.Refresh();
    }

    private static nint _shownIcon;
    private static string _shownTip = "";

    private static void RegisterHotkey() =>
        HotkeyWorks = Win32.RegisterHotKey(_window, HotkeyId, _settings.HotkeyMods | Win32.MOD_NOREPEAT, _settings.HotkeyVk);

    /// <summary>False if Windows refused the shortcut: another app has it.</summary>
    public static bool HotkeyWorks { get; private set; }
    public static string HotkeyName => Shortcut.Name(_settings.HotkeyMods, _settings.HotkeyVk);

    /// <summary>Off while the window records a new shortcut, so pressing the current one does not pause.</summary>
    public static void HoldHotkey() => Win32.UnregisterHotKey(_window, HotkeyId);
    public static void ReleaseHotkey() { if (_settings.Hotkey) RegisterHotkey(); }

    /// <summary>Takes a new shortcut if Windows lets the app have it; otherwise keeps the old one.</summary>
    public static bool SetHotkey(uint mods, uint vk)
    {
        Win32.UnregisterHotKey(_window, HotkeyId);
        bool free = Win32.RegisterHotKey(_window, HotkeyId, mods | Win32.MOD_NOREPEAT, vk);
        Win32.UnregisterHotKey(_window, HotkeyId);
        if (!free) { ReleaseHotkey(); return false; }
        Change(s => { s.HotkeyMods = mods; s.HotkeyVk = vk; s.Hotkey = true; });
        if (!HotkeyWorks) RegisterHotkey();   // Change only re-registers when something changed
        return true;
    }

    public static string Display(string exe) => exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;

    /// <summary>Adds a word to the words left alone, from the Exceptions page. False if it was there already.</summary>
    public static bool AddKeptWord(string word)
    {
        word = word.Trim();
        if (word.Length == 0 || word.Contains(' ') || _keptWords.Contains(word, StringComparer.OrdinalIgnoreCase)) return false;
        _keptWords.Add(word);
        Settings.AddKeptWord(word);
        _engine.KeepAsTyped(word);
        Ui.Refresh();
        return true;
    }

    public static void RemoveKeptWord(string word)
    {
        if (_keptWords.RemoveAll(w => w.Equals(word, StringComparison.OrdinalIgnoreCase)) == 0) return;
        Settings.SaveKeptWords(_keptWords);
        _engine.ReplaceKeptWords(_keptWords);
        Ui.Refresh();
    }

    public static void OpenKeptWords()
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

    /// <summary>A key that took longer than this is let through untouched (Windows' hook time-out is 300 ms or more).</summary>
    private const long TooSlowMs = 150;

    [UnmanagedCallersOnly]
    private static nint KeyProc(int code, nint wParam, nint lParam)
    {
        if (code < 0) return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        var info = (Win32.KBDLLHOOKSTRUCT*)lParam;
        if ((info->flags & Win32.LLKHF_INJECTED) != 0 && !(Voice.Testing && info->dwExtraInfo == 0))
        {
            if (info->dwExtraInfo == Mark) _pipeline.Delivered();
            return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        }
        try
        {
            if (OnKey((int)wParam, info)) return 1;
        }
        catch (Exception e)
        {
            // Never break the user's typing: forget the state and let the key through.
            Log(e);
            _pipeline.Reset();
        }
        return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
    }

    private static bool OnKey(int msg, Win32.KBDLLHOOKSTRUCT* info)
    {
        int vk = (int)info->vkCode;
        bool down = msg is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
        nint window = Win32.GetForegroundWindow();
        if (window != _foreground)
        {
            _foreground = window;
            string app = Win32.ProcessName(window);
            if (app.Length > 0 && !app.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
            {
                _app = app;
                Recent.RemoveAll(a => a.Equals(app, StringComparison.OrdinalIgnoreCase));
                Recent.Insert(0, app);
                if (Recent.Count > 6) Recent.RemoveAt(6);
            }
            _capsLock = (Win32.GetKeyState(InputPipeline.VkCapital) & 1) != 0;
            ApplySettings();   // resets the engine and checks "keep off in this app"
        }
        if (Ui.VoiceRecording && window == Ui.Handle) return Ui.RecordVoiceKey(info->vkCode, info->scanCode, down);
        if (down) _lastKeyAt = Environment.TickCount64;
        // VoiceType's key. Not in the programs where the app is kept off, nor while the window records a shortcut.
        if ((!_offHere && !Ui.Recording) || Voice.Busy)
        {
            bool taken = Voice.OnKey(info, down, out bool starts);
            if (starts)
            {
                FlushNow(window);    // the word before the dictation gets its check now
                _pipeline.Reset();   // and from here on nothing before the cursor is the fixer's
            }
            if (taken) return true;
        }
        if (vk == InputPipeline.VkCapital)   // after VoiceType: as its key, Caps Lock does not flip
        {
            if (down && !_capsHeld) _capsLock = !_capsLock;   // a held key repeats; the light flips once
            _capsHeld = down;
        }
        if (Voice.Busy) return false;   // keys during a dictation are not words to fix
        bool shortcut = Win32.Down(InputPipeline.VkControl) || Win32.Down(InputPipeline.VkMenu) || Win32.Down(0x5B) || Win32.Down(0x5C);
        if (window == Ui.Handle && window != 0 && !Ui.TypingHere) return false;   // the app's own window, outside the try-it box
        var raw = new RawKey(vk, down, _keyboards.Current(window), Win32.Down(InputPipeline.VkShift), _capsLock, shortcut);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool swallow = _pipeline.OnKey(raw, Send);
        long took = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        if (down && _pipeline.Enabled)
        {
            _keyTicks += took;
            _keyCount++;
            if (took > System.Diagnostics.Stopwatch.Frequency / 5) _renewHook = true;   // over 200 ms: see RenewHookWhenIdle
        }
        // Too slow: Windows may already have let the key through without waiting for this hook, and then a retyped
        // word would erase the wrong letters (as seen with a slow model: "πππάει"). The key goes through, the word stays as typed.
        if (took > System.Diagnostics.Stopwatch.Frequency * TooSlowMs / 1000)
        {
            Send.Clear();
            _pipeline.Reset();
            return false;
        }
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

    /// <summary>
    /// Windows silently removes a keyboard hook that once takes too long on a key (LowLevelHooksTimeout), and the app
    /// would then stop fixing anything without a sign. So the hook is set again once typing pauses: after a slow key,
    /// and every minute anyway. Hooks run on this thread, so no key can arrive while the two are swapped here.
    /// </summary>
    private static void RenewHookWhenIdle()
    {
        long now = Environment.TickCount64;
        if (_keyHook == 0 || now - _lastKeyAt < 1000 || !_renewHook && now - _hookSetAt < 60_000) return;
        nint fresh = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, &KeyProc, Win32.GetModuleHandle(null), 0);
        if (fresh == 0) return;   // keep the old one; try again next time
        Win32.UnhookWindowsHookEx(_keyHook);
        _keyHook = fresh;
        _hookSetAt = now;
        _renewHook = false;
    }

    private static bool _saveDue;

    /// <summary>Saves the count of fixes once typing pauses: a slow disk must not hold up a key.</summary>
    private static void SaveWhenIdle()
    {
        if (!_saveDue || Environment.TickCount64 - _lastKeyAt < 1000) return;
        _saveDue = false;
        _settings.Save();
    }

    /// <summary>With spelling on, the last word is judged when the next one ends, or here, once typing pauses.</summary>
    private static void FlushWhenPaused()
    {
        long last = _lastKeyAt;
        if (Voice.Busy || !_pipeline.Enabled || !_settings.Spelling || last == _flushedFor || Environment.TickCount64 - last < PauseBeforeFlushMs) return;
        _flushedFor = last;
        nint window = Win32.GetForegroundWindow();
        if (window != _foreground) return;
        FlushNow(window);
    }

    private static void FlushNow(nint window)
    {
        if (!_pipeline.Enabled || !_settings.Spelling) return;
        _pipeline.Flush(Send);
        Emit(window);
    }

    /// <summary>The dictated text stands there: the next key starts a new word, and Backspace erases only letters.</summary>
    public static void DictationEnded() => _pipeline.Reset();

    /// <summary>Sends what the pipeline asked for: keys, text and keyboard switches, in order.</summary>
    private static void Emit(nint window)
    {
        if (Send.Any(o => o.Kind == OutputKind.Backspaces && o.Count > 0))
        {
            FixesSession++;
            _settings.FixesTotal++;
            if (FixesSession % 25 == 0) _saveDue = true;
            Ui.Refresh();
        }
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
        // Arrows, Home, End, Delete and the like are "extended" keys; without the flag they act as number-pad keys.
        uint extended = vk is >= 0x21 and <= 0x2E ? Win32.KEYEVENTF_EXTENDEDKEY : 0;
        Add(vk, 0, extended);
        Add(vk, 0, extended | Win32.KEYEVENTF_KEYUP);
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
        if (Uninstalled) return;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Settings.ErrorLog, $"{DateTime.Now:s} {e}\n");
        }
        catch { }
    }
}
