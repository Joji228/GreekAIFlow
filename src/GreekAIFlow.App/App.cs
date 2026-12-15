using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GreekAIFlow.App;

/// <summary>The tray icon, its menu, and the engine behind them.</summary>
internal sealed class App : ApplicationContext
{
    private const int PauseBeforeFlushMs = 1200;

    private readonly Settings _settings = Settings.Load();
    private readonly LayoutEngine _engine;
    private readonly InputPipeline _pipeline;
    private readonly Keyboards _keyboards = new();
    private readonly Hooks _hooks;
    private readonly NotifyIcon _tray;
    private readonly Icon _iconOn = MakeIcon(true), _iconOff = MakeIcon(false);
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private readonly ToolStripMenuItem _on, _spelling, _switch, _swap, _startup;
    private long _flushedFor = -1;

    public App(CharModel model)
    {
        _engine = new LayoutEngine(model);
        _engine.ReplaceKeptWords(Settings.LoadKeptWords());
        _engine.WordKeptAsTyped += word => { try { Settings.AddKeptWord(word); } catch (Exception e) { Log(e); } };
        _pipeline = new InputPipeline(_engine);
        ApplySettings();
        _hooks = new Hooks(_pipeline, _keyboards);

        _on = Item("On", _settings.On, v => _settings.On = v);
        _spelling = Item("Fix Greek spelling and accents", _settings.Spelling, v => _settings.Spelling = v);
        _switch = Item("Switch the keyboard after a fix", _settings.SwitchKeyboard, v => _settings.SwitchKeyboard = v);
        _swap = Item("Shift twice swaps the last word", _settings.SwapOnDoubleShift, v => _settings.SwapOnDoubleShift = v);
        _startup = new ToolStripMenuItem("Start with Windows") { Checked = Settings.StartsWithWindows, CheckOnClick = true };
        _startup.CheckedChanged += (_, _) => { try { Settings.StartsWithWindows = _startup.Checked; } catch (Exception e) { Log(e); } };

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Greek AI Flow") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange([_on, _spelling, _switch, _swap, _startup]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Words left alone…", null, (_, _) => OpenKeptWords());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _on.Checked = !_on.Checked; };
        UpdateIcon();

        _timer.Tick += (_, _) => FlushWhenPaused();
        _timer.Start();

        if (!_keyboards.HasGreek)
            _tray.ShowBalloonTip(8000, "Greek AI Flow", "No Greek keyboard is installed. Add it in Windows Settings › Time & language › Language & region.", ToolTipIcon.Warning);
    }

    private ToolStripMenuItem Item(string text, bool value, Action<bool> set)
    {
        var item = new ToolStripMenuItem(text) { Checked = value, CheckOnClick = true };
        item.CheckedChanged += (_, _) =>
        {
            set(item.Checked);
            try { _settings.Save(); } catch (Exception e) { Log(e); }
            ApplySettings();
            UpdateIcon();
        };
        return item;
    }

    private void ApplySettings()
    {
        _engine.Settings = _engine.Settings with { Spelling = _settings.Spelling, SwitchKeyboard = _settings.SwitchKeyboard };
        _pipeline.Enabled = _settings.On;
        _pipeline.SwapOnDoubleShift = _settings.SwapOnDoubleShift;
        _pipeline.Reset();
    }

    private void UpdateIcon()
    {
        if (_tray == null) return;
        _tray.Icon = _settings.On ? _iconOn : _iconOff;
        _tray.Text = _settings.On ? "Greek AI Flow: on" : "Greek AI Flow: off";
    }

    /// <summary>With spelling on, the last word is judged when the next one ends, or here, once typing pauses.</summary>
    private void FlushWhenPaused()
    {
        long last = _hooks.LastKeyAt;
        if (!_settings.On || !_settings.Spelling || last == _flushedFor || Environment.TickCount64 - last < PauseBeforeFlushMs) return;
        _flushedFor = last;
        try { _hooks.Flush(); } catch (Exception e) { Log(e); _pipeline.Reset(); }
    }

    private static void OpenKeptWords()
    {
        Directory.CreateDirectory(Settings.Folder);
        if (!File.Exists(Settings.KeptWordsFile)) File.WriteAllText(Settings.KeptWordsFile, "");
        Process.Start(new ProcessStartInfo(Settings.KeptWordsFile) { UseShellExecute = true });
    }

    /// <summary>A small rounded square with α: blue when on, grey when off.</summary>
    private static Icon MakeIcon(bool on)
    {
        using var bmp = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var path = new GraphicsPath();
            const int r = 8;
            path.AddArc(1, 1, r * 2, r * 2, 180, 90);
            path.AddArc(31 - r * 2, 1, r * 2, r * 2, 270, 90);
            path.AddArc(31 - r * 2, 31 - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(1, 31 - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            using var fill = new SolidBrush(on ? Color.FromArgb(37, 99, 235) : Color.FromArgb(140, 140, 140));
            g.FillPath(fill, path);
            using var font = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("α", font, Brushes.White, new RectangleF(0, -1, 32, 32), format);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        _hooks.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }

    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Path.Combine(Settings.Folder, "errors.log"), $"{DateTime.Now:s} {e}\n");
        }
        catch { }
    }
}
