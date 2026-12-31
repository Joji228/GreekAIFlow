using System.Diagnostics;
using System.Text;

namespace GreekAIFlow.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest(args[1]);
        if (args.Length >= 2 && args[0] == "--pages") return Pages(args[1]);
        int feed = Array.IndexOf(args, "--update-feed");
        if (feed >= 0 && feed + 1 < args.Length) Updater.FeedOverride = args[feed + 1];
        int from = Array.IndexOf(args, "--updated-from");
        if (from >= 0 && from + 1 < args.Length) App.UpdatedFrom = args[from + 1];
        if (args.Contains("--updated")) App.UpdatedFrom = "";   // by the setup, over this copy: no old exe to remove
        App.ShowWelcome = args.Contains("--welcome");             // just installed by hand: the welcome steps, also for someone who has seen them
        using var single = new Mutex(true, Settings.TestHome == null ? @"Local\GreekAIFlow" : @"Local\GreekAIFlow.Test", out bool first);
        if (!first && App.UpdatedFrom != null)
        {
            // Started by the old version's update: wait for it to exit.
            try { first = single.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            // Already running: started again from the exe or the Start menu, so show the running copy's window.
            nint tray = Win32.FindWindow(App.TrayClass, null);
            if (tray != 0) { Win32.AllowSetForegroundWindow(-1); Win32.PostMessage(tray, App.OpenMessage, 0, 0); }
            return 0;
        }
        Page? open = null;
        if (args.Length >= 1 && args[0] == "--open")
            open = args.Length >= 2 && Enum.TryParse(args[1], true, out Page page) ? page : Page.Home;
        Settings settings = Settings.Load();
        CharModel model;
        long loadMs;
        try { (model, loadMs) = Models.LoadAtStart(settings); }
        catch (Exception e)
        {
            App.Log(e);
            Win32.MessageBox(0, Texts.ModelError(e.Message), Texts.Name, Win32.MB_OK | Win32.MB_ICONERROR);
            return 1;
        }
        try { return App.Run(settings, model, loadMs, open); }
        catch (Exception e)
        {
            App.Log(e);
            Win32.MessageBox(0, e.Message, Texts.Name, Win32.MB_OK | Win32.MB_ICONERROR);
            return 1;
        }
    }

    /// <summary>
    /// Checks the parts that only a real Windows can run, without showing anything: the model built into the exe,
    /// the engine on a sentence typed key by key, the icon drawing, and the keyboard hooks. Used by the GitHub build.
    /// </summary>
    private static unsafe int SelfTest(string reportPath)
    {
        var report = new StringBuilder();
        bool ok = true;
        void Check(string what, bool passed, string detail = "")
        {
            report.AppendLine($"{(passed ? "ok  " : "FAIL")} {what} {detail}");
            ok &= passed;
        }
        try
        {
            Stopwatch sw = Stopwatch.StartNew();
            CharModel model = Models.LoadBuiltIn();
            Check("model", true, $"{model.Hidden} hidden, {model.Layers} layers, {sw.ElapsedMilliseconds} ms");
            WordList words = Models.Words;
            Check("word list", words.Contains("καλημέρα") && !words.Contains("αστθνομικούς"), $"{words.Count} words");

            var pipeline = new InputPipeline(new LayoutEngine(model));
            var send = new List<Output>();
            var text = new StringBuilder();
            Layout layout = Layout.English;
            Key? dead = null;
            sw.Restart();
            foreach (char c in "ua se p;arv thl;efvno a;yrio to prv;i ")
            {
                int vk = c == ' ' ? 0x20 : c == ';' ? 0xBA : 0x41 + c - 'a';
                var down = new RawKey(vk, true, layout);
                if (!pipeline.OnKey(down, send)) Type(down);
                foreach (Output o in send)
                {
                    if (o.Kind == OutputKind.Backspaces) text.Length -= Math.Min(o.Count, text.Length);
                    else if (o.Kind == OutputKind.Text) text.Append(o.Text);
                    else if (o.Kind == OutputKind.Key && o.Char != '\0') text.Append(o.Char);
                    else if (o.Kind == OutputKind.Key) Type(new RawKey(o.Vk, true, layout));
                    else if (o.Kind == OutputKind.SwitchLayout) layout = o.Layout;
                }
                pipeline.OnKey(down with { Down = false }, send);
            }
            void Type(RawKey k)
            {
                if (k.Vk == 0x20) { text.Append(' '); dead = null; return; }
                Key key = InputPipeline.ToKey(k.Vk, false, false)!.Value;
                if (layout == Layout.English) { text.Append(Keyboard.English(key)); return; }
                if (Keyboard.IsDeadKey(key) && dead == null) { dead = key; return; }
                Key[] keys = dead != null ? [dead.Value, key] : [key];
                dead = null;
                text.Append(Keyboard.Type(keys, Layout.Greek));
            }
            string got = text.ToString();
            Check("engine", got == "θα σε πάρω τηλέφωνο αύριο το πρωί ", $"\"{got}\" in {sw.ElapsedMilliseconds} ms");

            // The fast math must be in the exe, for each processor that has it: SSE4.1 (missing from a size build, about 5 times
            // slower) and AVX2 (the linked C code, native/build.cmd). And it must give the same numbers as a plain loop.
            bool x86 = System.Runtime.Intrinsics.X86.X86Base.IsSupported;
            bool sse41 = x86 && (System.Runtime.Intrinsics.X86.X86Base.CpuId(1, 0).Ecx & (1 << 19)) != 0;
            bool avx2 = x86 && (System.Runtime.Intrinsics.X86.X86Base.CpuId(7, 0).Ebx & (1 << 5)) != 0;
            Check("fast math", (!sse41 || System.Runtime.Intrinsics.X86.Sse41.IsSupported) && (!avx2 || FastMath.UsesAvx2),
                FastMath.UsesAvx2 ? "AVX2" : System.Runtime.Intrinsics.X86.Sse41.IsSupported ? "SSE4.1" : "basic");
            int wrong = FastMath.Mismatches();
            Check("same sums", wrong == 0, wrong == 0 ? "" : $"{wrong} differ");

            nint icon = IconArt.Make(32, IconArt.On);
            Check("icon", icon != 0);
            if (icon != 0) Win32.DestroyIcon(icon);

            Check("window drawing", DrawOnce(out string drawn), drawn);
            // No page scrolls, in either language, at the usual screen scales (only measurable with the app's own font).
            string tall = CheckPages(model, 0, null);
            Check("pages fit", tall.Length == 0 || !Canvas.HasSegoe, !Canvas.HasSegoe ? "not checked (no Segoe UI)" : tall);
            // What a frame of the window costs (the Models page is the busiest; with a list open it is drawn over).
            Check("drawing speed", true, DrawTimes());

            nint hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, &NoHook, Win32.GetModuleHandle(null), 0);
            Check("keyboard hook", hook != 0);
            if (hook != 0) Win32.UnhookWindowsHookEx(hook);
            // the screen being locked ends a dictation (a window nobody sees, only to ask with)
            nint unseen = Win32.CreateWindowEx(0, "STATIC", "", 0, 0, 0, 0, 0, -3, 0, Win32.GetModuleHandle(null), 0);
            bool hears = unseen != 0 && Win32.WTSRegisterSessionNotification(unseen, Win32.NOTIFY_FOR_THIS_SESSION);
            Check("lock notice", hears);
            if (hears) Win32.WTSUnRegisterSessionNotification(unseen);
            if (unseen != 0) Win32.DestroyWindow(unseen);

            Check("input size", sizeof(Win32.INPUT) == (IntPtr.Size == 8 ? 40 : 28), sizeof(Win32.INPUT).ToString());
            Check("tray data size", sizeof(Win32.NOTIFYICONDATAW) == (IntPtr.Size == 8 ? 976 : 956), sizeof(Win32.NOTIFYICONDATAW).ToString());
            Check("texts", Texts.Name.Length > 0, Texts.Greek ? "Greek" : "English");
        }
        catch (Exception e) { Check("exception", false, e.ToString()); }
        File.WriteAllText(reportPath, report.ToString());
        return ok ? 0 : 1;
    }

    /// <summary>Milliseconds to draw one frame at 150% scale: a page, and the Models page with a list open.</summary>
    private static string DrawTimes()
    {
        static double Time(Page page, string? open)
        {
            for (int i = 0; i < 3; i++) Ui.PageHeight(page, 1.5f, open: open);   // the first draws load fonts
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 40; i++) Ui.PageHeight(page, 1.5f, open: open);
            return watch.Elapsed.TotalMilliseconds / 40;
        }
        return $"home {Time(Page.Home, null):0.0} ms, models {Time(Page.Models, null):0.0} ms, models with a list {Time(Page.Models, "sel:sp"):0.0} ms";
    }

    /// <summary>--pages: a picture of every page in both languages, and how tall each is, into a folder.</summary>
    private static int Pages(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new StringBuilder();
        var clock = Stopwatch.StartNew();
        CharModel model = Models.LoadBuiltIn();
        string tall = CheckPages(model, clock.ElapsedMilliseconds, folder, report);
        File.WriteAllText(Path.Combine(folder, "heights.txt"), report.ToString());
        return tall.Length == 0 || !Canvas.HasSegoe ? 0 : 1;
    }

    /// <summary>Measures every page; returns the ones taller than the window. With a folder, saves their pictures too.</summary>
    private static string CheckPages(CharModel model, long loadMs, string? folder, StringBuilder? report = null)
    {
        var tall = new List<string>();
        // As someone who turned everything on would see it, with developer mode unlocked (one more tab and line).
        // Epsilon 2 picked; the typo search stays off, as it starts.
        var settings = new Settings { Developer = true, Spelling = true, Spellcheck2 = true, Welcomed = true, VoiceType = true };
        App.PreparePages(settings, model, loadMs);
        Voice.Pretend = false;
        foreach (string language in new[] { "en", "el" })
        {
            Texts.Use(language);
            foreach (Page page in Enum.GetValues<Page>())
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                {
                    string? picture = folder != null && scale == 2 ? Path.Combine(folder, $"{language}-{page}.bmp") : null;
                    float height = Ui.PageHeight(page, scale, picture);
                    report?.AppendLine($"{language} {page,-10} {scale:0.00}x {height,6:0} of {Ui.H:0}");
                    if (height > Ui.H) tall.Add($"{language} {page} {scale}x: {height:0}");
                }
            // The VoiceType page with its models on this PC, on and off (above, as it is without them).
            Voice.Pretend = true;
            foreach (bool on in new[] { false, true })
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                settings.VoiceType = on;
                string? picture = folder != null && scale == 2 ? Path.Combine(folder, $"{language}-VoiceType-{(on ? "ready" : "off")}.bmp") : null;
                float height = Ui.PageHeight(Page.VoiceType, scale, picture);
                report?.AppendLine($"{language} voice {(on ? "on " : "off")} {scale:0.00}x {height,6:0} of {Ui.H:0}");
                if (height > Ui.H) tall.Add($"{language} VoiceType {(on ? "on" : "off")} {scale}x: {height:0}");
            }
            Voice.Pretend = false;
            // The welcome steps: as on a new PC, then the two that change once their models are here.
            foreach (bool ready in new[] { false, true })
            {
                settings.VoiceType = ready;
                (Voice.Pretend, Models.PretendSpeller) = (ready, ready);
                for (int step = 0; step < Texts.WelcomeSteps.Length; step++)
                {
                    if (ready && step is not (2 or 3)) continue;
                    foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                    {
                        string? picture = folder != null && scale == 2 ? Path.Combine(folder, $"{language}-Welcome-{step + 1}{(ready ? "-ready" : "")}.bmp") : null;
                        float height = Ui.PageHeight(Page.Home, scale, picture, welcome: step);
                        report?.AppendLine($"{language} welcome {step + 1}{(ready ? " ready" : "      ")} {scale:0.00}x {height,6:0} of {Ui.H:0}");
                        if (height > Ui.H) tall.Add($"{language} welcome {step + 1}{(ready ? " ready" : "")} {scale}x: {height:0}");
                    }
                }
            }
            (Voice.Pretend, Models.PretendSpeller, settings.VoiceType) = (false, null, true);
            // The two drop-down lists of the Models page, open: each must fit the window.
            foreach (string box in new[] { "sel:kb", "sel:sp" })
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                {
                    string? picture = folder != null && scale == 2 ? Path.Combine(folder, $"{language}-Models-{box[4..]}.bmp") : null;
                    float bottom = Ui.PageHeight(Page.Models, scale, picture, open: box);
                    report?.AppendLine($"{language} list {box[4..],-4} {scale:0.00}x {bottom,6:0} of {Ui.H:0}");
                    if (bottom > Ui.H) tall.Add($"{language} list {box[4..]} {scale}x: {bottom:0}");
                }
            if (folder != null)   // the longest ⓘ note, open
                Ui.PageHeight(Page.Models, 2, Path.Combine(folder, $"{language}-Models-note.bmp"), "i:s:typos");
        }
        Texts.Use("");
        Voice.Pretend = null;
        return string.Join("; ", tall);
    }

    /// <summary>Calls every drawing function the window uses, on an off-screen bitmap.</summary>
    private static unsafe bool DrawOnce(out string detail)
    {
        nint screen = Win32.CreateCompatibleDC(0);
        nint bitmap;
        var bih = new Win32.BITMAPINFOHEADER { biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = 200, biHeight = -100, biPlanes = 1, biBitCount = 32 };
        void* bits;
        bitmap = Win32.CreateDIBSection(0, &bih, 0, &bits, 0, 0);
        nint old = Win32.SelectObject(screen, bitmap);
        float h;
        using (var c = new Canvas(screen, 1.5f))
        {
            var r = new Gdip.RectF(4, 4, 120, 40);
            c.Clear(Pal.Bg);
            c.Fill(r, Pal.Card, 8);
            c.Stroke(r, Pal.Line, 8);
            c.Circle(20, 20, 6, Pal.Clay);
            c.Ring(20, 20, 9, Pal.Clay, 1.5f);
            c.Line(0, 0, 10, 10, Pal.Cream, 1.5f);
            c.Line("Γράψτε κανονικά", r, Font.BodyBold, Pal.Cream);
            c.Centered("ρ", r, Font.Title, Pal.Clay);
            c.Clip(r);
            c.Unclip();
            h = c.Text("Type as usual. Γράψτε κανονικά.", 4, 4, 80, Font.Body, Pal.Cream);
        }
        uint centre = ((uint*)bits)[50 * 200 + 30];
        Win32.SelectObject(screen, old);
        Win32.DeleteObject(bitmap);
        Win32.DeleteDC(screen);
        detail = $"text {h:0} px high, {(Canvas.HasSegoe ? "Segoe UI" : "fallback font")}";
        return h > 10 && centre != 0;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint NoHook(int code, nint wParam, nint lParam) => Win32.CallNextHookEx(0, code, wParam, lParam);
}
