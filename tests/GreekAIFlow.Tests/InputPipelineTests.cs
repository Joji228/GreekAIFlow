using System.Text;
using GreekAIFlow;
using Xunit;

namespace GreekAIFlow.Tests;

public class InputPipelineTests
{
    private static readonly CharModel Small = CharModel.Load(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm"));

    /// <summary>The trained model, if the repository has it (models/gru384.gafm).</summary>
    private static CharModel? Trained()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string path = Path.Combine(d.FullName, "models", "gru384.gafm");
            if (File.Exists(path)) return CharModel.Load(path);
        }
        return null;
    }

    [Fact]
    public void MapsWindowsKeys()
    {
        Assert.Equal(new Key('a', true), InputPipeline.ToKey(0x41, shift: false, capsLock: true));
        Assert.Equal(new Key('a', false), InputPipeline.ToKey(0x41, shift: true, capsLock: true));
        Assert.Equal(new Key(';', false), InputPipeline.ToKey(0xBA, false, false));
        Assert.Null(InputPipeline.ToKey(0x25, false, false));   // left arrow
        Assert.Equal(KeyKind.Other, InputPipeline.ToEvent(new RawKey(0x43, true, Layout.English, Shortcut: true)).Kind);
        Assert.Equal(KeyKind.Other, InputPipeline.ToEvent(new RawKey(0x25, true, Layout.English)).Kind);
        Assert.Equal(KeyKind.Space, InputPipeline.ToEvent(new RawKey(0x20, true, Layout.Greek)).Kind);
    }

    [Fact]
    public void KeysPressedWhileAFixIsOnItsWayAreSentAgainAfterIt()
    {
        long now = 0;
        var p = new InputPipeline(new LayoutEngine(Small), () => now);
        var send = new List<Output>();
        p.Sent(4);
        Assert.True(p.OnKey(new RawKey(0x41, true, Layout.English), send));
        Assert.Equal([Output.KeyPress(0x41, 'a')], send);
        Assert.True(p.OnKey(new RawKey(0x41, false, Layout.English), send));   // its release is held back too
        Assert.True(p.OnKey(new RawKey(0x41, true, Layout.Greek, Shift: true), send));
        Assert.Equal([Output.KeyPress(0x41, 'Α')], send);
        p.Delivered(); p.Delivered(); p.Delivered(); p.Delivered();
        Assert.False(p.OnKey(new RawKey(0x42, true, Layout.English), send));
        p.Sent(2);
        now += 1000;   // Windows dropped the input: stop waiting for it
        Assert.False(p.OnKey(new RawKey(0x43, true, Layout.English), send));
    }

    [Fact]
    public void AccentKeysAreSentAgainAsKeys()
    {
        Assert.Equal(Output.KeyPress(0xBA), InputPipeline.Replay(new RawKey(0xBA, true, Layout.Greek)));
        Assert.Equal(Output.KeyPress(0xBA, ';'), InputPipeline.Replay(new RawKey(0xBA, true, Layout.English)));
    }

    [Fact]
    public void CtrlAndShortcutsKeepWorkingWhileAFixIsOnItsWay()
    {
        var p = new InputPipeline(new LayoutEngine(Small), () => 0);
        var send = new List<Output>();
        p.Sent(4);
        Assert.False(p.OnKey(new RawKey(0xA2, true, Layout.English, Shortcut: true), send));   // Ctrl stays held
        Assert.True(p.OnKey(new RawKey(0x56, true, Layout.English, Shortcut: true), send));    // Ctrl+V: the key, not "v"
        Assert.Equal([Output.KeyPress(0x56)], send);
    }

    [Fact]
    public void AfterTabTheWordsInTheBoxBeforeAreForgotten()
    {
        if (Trained() is not CharModel model) return;
        var engine = new LayoutEngine(model);
        void Type(string keys) { foreach (char c in keys) engine.Process(new KeyEvent(KeyKind.Key, Layout.English, new Key(c, false))); }
        Type("kalhmera");
        engine.Process(new KeyEvent(KeyKind.Tab, Layout.English));
        Assert.False(engine.Process(new KeyEvent(KeyKind.Backspace, Layout.English)).Swallow);
        Assert.False(engine.Process(new KeyEvent(KeyKind.Space, Layout.English)).Swallow);   // nothing of the old box is retyped
    }

    [Fact]
    public void ShiftTwiceAsksForASwap()
    {
        long now = 0;
        var p = new InputPipeline(new LayoutEngine(Small), () => now);
        var send = new List<Output>();
        void Tap() { p.OnKey(new RawKey(0xA0, true, Layout.English), send); now += 50; p.OnKey(new RawKey(0xA0, false, Layout.English), send); now += 100; }
        Tap();
        Assert.False(p.PendingSwap);
        Tap();
        Assert.True(p.PendingSwap);
        p.Swap(Layout.English, send);
        Assert.False(p.PendingSwap);
        // Shift used for a capital letter is not a tap.
        p.OnKey(new RawKey(0xA0, true, Layout.English), send);
        p.OnKey(new RawKey(0x41, true, Layout.English, Shift: true), send);
        p.OnKey(new RawKey(0xA0, false, Layout.English), send);
        Tap();
        Assert.False(p.PendingSwap);
    }

    [Fact]
    public void AltShiftTwiceIsNotShiftTwice()
    {
        long now = 0;
        var p = new InputPipeline(new LayoutEngine(Small), () => now);
        var send = new List<Output>();
        for (int i = 0; i < 2; i++)
        {
            p.OnKey(new RawKey(0xA0, true, Layout.English, Shortcut: true), send); now += 50;   // Alt already held
            p.OnKey(new RawKey(0xA0, false, Layout.English), send); now += 100;
        }
        Assert.False(p.PendingSwap);
    }

    [Fact]
    public void OffMeansEveryKeyGoesThrough()
    {
        var p = new InputPipeline(new LayoutEngine(Small)) { Enabled = false };
        var send = new List<Output>();
        foreach (int vk in new[] { 0x4B, 0x41, 0x4C, 0x20, 0x0D })
            Assert.False(p.OnKey(new RawKey(vk, true, Layout.English), send));
    }

    /// <summary>Types Greek on the English keyboard, key by key, into a pretend window, as the app would.</summary>
    [Fact]
    public void FixesGreekTypedOnTheEnglishKeyboard()
    {
        if (Trained() is not CharModel model) return;
        var screen = new Screen(new InputPipeline(new LayoutEngine(model)), Layout.English);
        screen.Type("ua se p;arv thl;efvno a;yrio to prv;i ");
        Assert.Equal("θα σε πάρω τηλέφωνο αύριο το πρωί ", screen.Text);
        Assert.Equal(Layout.Greek, screen.Layout);
    }

    private static string? RepoFile(string name)
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "models", name))) return Path.Combine(d.FullName, "models", name);
        return null;
    }

    /// <summary>
    /// With the spellcheck model, deep into a long sentence (past the words the engine keeps): accents are added and
    /// τις is fixed to της from the word after it. Before the fix, once the oldest word was dropped, the model was
    /// shown the word it judged twice ("τις τις οικογένειας") and left it.
    /// </summary>
    [Fact]
    public void SpellcheckModelKeepsWorkingInLongSentences()
    {
        if (RepoFile("epsilon-1.1.gafm") is not string kb || RepoFile("epsilon-1.1-spellcheck.gafm") is not string sp) return;
        var engine = new LayoutEngine(CharModel.Load(kb)) { Speller = SpellModel.Load(sp) };
        engine.Settings = engine.Settings with { Spelling = true };
        var p = new InputPipeline(engine);
        var screen = new Screen(p, Layout.Greek);
        // η μαρια ηταν η νεοτερη απο τα τεσσερα παιδια τις οικογενειας και μενει στην αθηνα (τις: the 10th word)
        screen.Type("h maria htan h neoterh apo ta tessera paidia tiw oikogeneiaw kai menei sthn auhna ");
        var send = new List<Output>();
        p.Flush(send);
        Assert.Contains("παιδιά της οικογένειας και", screen.Text);
    }

    /// <summary>
    /// The first words of a sentence are also judged together: "to" reads as English and "spti" has a letter missing,
    /// yet both belong to a Greek sentence. An English start stays English.
    /// </summary>
    [Fact]
    public void FirstWordsOfASentenceAreJudgedTogether()
    {
        if (RepoFile("epsilon-1.1.gafm") is not string kb) return;
        CharModel model = CharModel.Load(kb);
        var greek = new Screen(new InputPipeline(new LayoutEngine(model)), Layout.English);
        greek.Type("to spti einai ");
        Assert.Equal("το σπτι ειναι ", greek.Text);
        var english = new Screen(new InputPipeline(new LayoutEngine(model)), Layout.English);
        english.Type("me too ");
        Assert.Equal("me too ", english.Text);
    }

    /// <summary>With spelling on, a Greek word typed with σ at the end (the S key) gets its ς; "δισ." keeps its σ.</summary>
    [Fact]
    public void FinalSigmaWithSpellingOn()
    {
        if (RepoFile("epsilon-1.1.gafm") is not string kb || RepoFile("epsilon-1.1-spellcheck.gafm") is not string sp) return;
        var engine = new LayoutEngine(CharModel.Load(kb)) { Speller = SpellModel.Load(sp) };
        engine.Settings = engine.Settings with { Spelling = true };
        var p = new InputPipeline(engine);
        var screen = new Screen(p, Layout.Greek);
        // ο πατερασ μου ηταν καλοσ ανθρωποσ
        screen.Type("o pateras moy htan kalos anurvpos ");
        p.Flush(new List<Output>());
        Assert.Equal("ο πατέρας μου ήταν καλός άνθρωπος ", screen.Text);
        Assert.Equal("δώσ'", LayoutEngine.FinalSigma("δώσ'"));   // δώσε with its last letter dropped
        Assert.Equal("δώσ", LayoutEngine.FinalSigma("δώσ", "'"));
        Assert.Equal("σελ.", LayoutEngine.FinalSigma("σελ."));
    }

    /// <summary>A window that applies keys as Windows would, plus whatever the pipeline sends.</summary>
    private sealed class Screen(InputPipeline pipeline, Layout layout)
    {
        private readonly StringBuilder _text = new();
        private readonly List<Output> _send = new();
        private Key? _dead;
        public Layout Layout = layout;
        public string Text => _text.ToString();

        public void Type(string keys)
        {
            foreach (char c in keys)
            {
                int vk = c switch
                {
                    ' ' => 0x20,
                    ';' => 0xBA,
                    >= 'a' and <= 'z' => 0x41 + c - 'a',
                    >= '0' and <= '9' => 0x30 + c - '0',
                    _ => throw new ArgumentException(c.ToString()),
                };
                var down = new RawKey(vk, true, Layout);
                if (!pipeline.OnKey(down, _send)) Physical(down);
                Apply();
                pipeline.OnKey(down with { Down = false }, _send);
            }
        }

        private void Apply()
        {
            int events = 0;
            foreach (Output o in _send)
            {
                switch (o.Kind)
                {
                    case OutputKind.Backspaces: _text.Length -= Math.Min(o.Count, _text.Length); events += 2 * o.Count; break;
                    case OutputKind.Text: _text.Append(o.Text); events += 2 * o.Text.Length; break;
                    case OutputKind.Key when o.Char != '\0': _text.Append(o.Char); events += 2; break;
                    case OutputKind.Key: Physical(new RawKey(o.Vk, true, Layout)); events += 2; break;
                    case OutputKind.SwitchLayout: Layout = o.Layout; break;
                }
            }
            pipeline.Sent(events);
            for (int i = 0; i < events; i++) pipeline.Delivered();
        }

        private void Physical(RawKey k)
        {
            if (k.Vk == 0x20)
            {
                if (_dead != null) { _text.Append('΄'); _dead = null; return; }
                _text.Append(' ');
                return;
            }
            Key key = InputPipeline.ToKey(k.Vk, k.Shift, k.CapsLock)!.Value;
            if (Layout == Layout.English) { _text.Append(Keyboard.English(key)); return; }
            if (Keyboard.IsDeadKey(key) && _dead == null) { _dead = key; return; }
            Key[] keys = _dead != null ? [_dead.Value, key] : [key];
            _dead = null;
            _text.Append(Keyboard.Type(keys, Layout.Greek));
        }
    }
}
