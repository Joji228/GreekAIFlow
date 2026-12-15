using System.Diagnostics;
using System.Text;

namespace GreekAIFlow.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest(args[1]);
        using var single = new Mutex(true, @"Local\GreekAIFlow", out bool first);
        if (!first) return 0;   // already running
        CharModel model;
        try { model = LoadModel(); }
        catch (Exception e)
        {
            App.Log(e);
            Win32.MessageBox(0, Texts.ModelError(e.Message), Texts.Name, Win32.MB_OK | Win32.MB_ICONERROR);
            return 1;
        }
        try { return App.Run(model); }
        catch (Exception e)
        {
            App.Log(e);
            Win32.MessageBox(0, e.Message, Texts.Name, Win32.MB_OK | Win32.MB_ICONERROR);
            return 1;
        }
    }

    /// <summary>The model is built into the exe; a gru384.gafm next to it takes its place (to try another model).</summary>
    private static CharModel LoadModel()
    {
        string beside = Path.Combine(AppContext.BaseDirectory, "gru384.gafm");
        if (File.Exists(beside)) return CharModel.Load(beside);
        using Stream stream = typeof(Program).Assembly.GetManifestResourceStream("gru384.gafm")
                              ?? throw new FileNotFoundException("The model is missing from the exe.");
        return CharModel.Load(stream);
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
            CharModel model = LoadModel();
            Check("model", true, $"{model.Hidden} hidden, {model.Layers} layers, {sw.ElapsedMilliseconds} ms");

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

            nint icon = IconArt.Make(32, IconArt.Blue);
            Check("icon", icon != 0);
            if (icon != 0) Win32.DestroyIcon(icon);

            nint hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, &NoHook, Win32.GetModuleHandle(null), 0);
            Check("keyboard hook", hook != 0);
            if (hook != 0) Win32.UnhookWindowsHookEx(hook);

            Check("input size", sizeof(Win32.INPUT) == (IntPtr.Size == 8 ? 40 : 28), sizeof(Win32.INPUT).ToString());
            Check("tray data size", sizeof(Win32.NOTIFYICONDATAW) == (IntPtr.Size == 8 ? 976 : 956), sizeof(Win32.NOTIFYICONDATAW).ToString());
            Check("texts", Texts.Name.Length > 0, Texts.Greek ? "Greek" : "English");
        }
        catch (Exception e) { Check("exception", false, e.ToString()); }
        File.WriteAllText(reportPath, report.ToString());
        return ok ? 0 : 1;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint NoHook(int code, nint wParam, nint lParam) => Win32.CallNextHookEx(0, code, wParam, lParam);
}
