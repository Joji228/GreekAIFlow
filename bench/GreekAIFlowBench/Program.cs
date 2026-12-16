// Runs Greek AI Flow's C# engine on the test sets, typing each case into a simulated text box the same way the
// GreekReFlow benchmark runner and gaf/evaluate.py do. Writes {"id", "got"} per case.
// Usage: dotnet run -c Release -- MODEL.gafm [--spelling] [--margin 3] [--skip DONE.jsonl] SET.jsonl... > results.jsonl
// --skip: cases whose id is already in DONE.jsonl are not run again (to continue an interrupted run with >>).
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GreekAIFlow;

Console.OutputEncoding = new UTF8Encoding(false);
CharModel model = CharModel.Load(args[0]);
LayoutSettings settings = new LayoutSettings();
List<string> files = new();
HashSet<string> skip = new();
for (int i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--spelling": settings = settings with { Spelling = true }; break;
        case "--margin": settings = settings with { Margin = double.Parse(args[++i]) }; break;
        case "--span_margin": settings = settings with { SpanMargin = double.Parse(args[++i]) }; break;
        case "--spell_context": settings = settings with { SpellContextMargin = double.Parse(args[++i]) }; break;
        case "--sentence_gate": settings = settings with { SentenceGate = double.Parse(args[++i]) }; break;
        case "--sentence_margin": settings = settings with { SentenceMargin = double.Parse(args[++i]) }; break;
        case "--sentence_per_word": settings = settings with { SentencePerWord = double.Parse(args[++i]) }; break;
        case "--spell_accent_add": settings = settings with { SpellAccentAdd = double.Parse(args[++i]) }; break;
        case "--spell_accent_move": settings = settings with { SpellAccentMove = double.Parse(args[++i]) }; break;
        case "--spell_letters": settings = settings with { SpellLetters = double.Parse(args[++i]) }; break;
        case "--spell_now": settings = settings with { SpellLater = false }; break;
        case "--spell_budget": settings = settings with { SpellBudgetMs = double.Parse(args[++i]) }; break;
        case "--spell_prune": settings = settings with { SpellPrune = double.Parse(args[++i]) }; break;
        case "--spell_name_extra": settings = settings with { SpellNameExtra = double.Parse(args[++i]) }; break;
        case "--skip":
            string done = args[++i];
            if (File.Exists(done))
                foreach (string l in File.ReadLines(done))
                    try { skip.Add(JsonDocument.Parse(l).RootElement.GetProperty("id").GetString()!); } catch (JsonException) { }
            break;
        default: files.Add(args[i]); break;
    }
}
long words = 0, wordEnds = 0, dropped = 0;
Stopwatch engineTime = new();
double worst = 0;
foreach (string path in files)
    foreach (string line in File.ReadLines(path))
    {
        if (string.IsNullOrWhiteSpace(line)) continue;
        using JsonDocument doc = JsonDocument.Parse(line);
        JsonElement c = doc.RootElement;
        if (skip.Contains(c.GetProperty("id").GetString()!)) continue;
        if (c.TryGetProperty("input", out _)) continue;   // Greeklish cases: that mode was dropped
        string text = c.GetProperty("text").GetString()!;
        string typed = c.TryGetProperty("typed", out JsonElement t) ? t.GetString()! : text;
        Layout start = c.GetProperty("start").GetString() == "el" ? Layout.Greek : Layout.English;
        LayoutEngine engine = new LayoutEngine(model, settings);
        Box box = new Box(engine, start);
        box.TypeText(typed);
        box.Flush();
        words += text.Split(' ').Length;
        wordEnds += box.WordEnds;
        dropped += engine.SpellChecksDropped;
        worst = Math.Max(worst, box.Worst);
        engineTime.Elapsed.Add(box.Time);
        Console.WriteLine(Row(c.GetProperty("id").GetString(), box.Text.TrimEnd(' ')));
    }
Box.Times.Sort();
double Pct(double q) => Box.Times.Count == 0 ? 0 : Box.Times[Math.Min(Box.Times.Count - 1, (int)(q * Box.Times.Count))];
Console.Error.WriteLine($"{words} words; engine {Box.TotalMs / Math.Max(1, wordEnds):F2} ms per word end on average, " +
                        $"99% under {Pct(0.99):F1} ms, 99.9% under {Pct(0.999):F1} ms, worst {worst:F1} ms" +
                        (dropped > 0 ? $"; {dropped} spelling checks dropped for time" : ""));

/// <summary>One output line, {"id", "got"} (written by hand so the bench also builds ahead of time).</summary>
static string Row(string id, string got)
{
    using var buffer = new MemoryStream();
    using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
    {
        w.WriteStartObject(); w.WriteString("id", id); w.WriteString("got", got); w.WriteEndObject();
    }
    return Encoding.UTF8.GetString(buffer.ToArray());
}

/// <summary>A text box with Windows' keyboard behaviour; the engine's actions applied as the app applies them.</summary>
sealed class Box(LayoutEngine engine, Layout active)
{
    private readonly StringBuilder _text = new();
    private Key? _dead;
    public string Text => _text.ToString();
    public static double TotalMs;
    public static readonly List<double> Times = new();
    public double Worst;
    public long WordEnds;
    public TimeSpan Time;

    public void TypeText(string text)
    {
        Press(new KeyEvent(KeyKind.Other, active));
        Layout meant = text.Any(IsGreek) ? Layout.Greek : Layout.English;
        foreach (string token in (text + " ").Split(' '))
        {
            if (token.Any(IsGreek)) meant = Layout.Greek;
            else if (token.Any(char.IsAsciiLetter)) meant = Layout.English;
            foreach (char ch in token)
                foreach (Key k in Keyboard.KeysFor(ch.ToString(), meant) ?? Keyboard.KeysFor(ch.ToString(), Keyboard.Other(meant)) ?? throw new ArgumentException($"can't type {ch}"))
                    Press(new KeyEvent(KeyKind.Key, active, k));
            Press(new KeyEvent(KeyKind.Space, active));
        }
    }

    private static bool IsGreek(char c) => c is >= 'Ͱ' and <= 'Ͽ';

    /// <summary>Typing stopped: the engine may still fix the last word (spelling judged one word later).</summary>
    public void Flush()
    {
        KeyAction a = engine.Flush();
        if (!a.Swallow) return;
        _text.Length -= Math.Min(a.Backspaces, _text.Length);
        _text.Append(a.Text);
    }

    private void Press(KeyEvent e)
    {
        e = e with { Layout = active };
        bool ends = e.Kind != KeyKind.Key || !Keyboard.IsWordKey(e.Key);
        long t0 = Stopwatch.GetTimestamp();
        KeyAction a = engine.Process(e);
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        if (ends) { WordEnds++; TotalMs += ms; Times.Add(ms); Worst = Math.Max(Worst, ms); }
        if (!a.Swallow) { Apply(e); return; }
        if (a.SendKeyFirst) Apply(e);
        _dead = null;
        _text.Length -= Math.Min(a.Backspaces, _text.Length);
        _text.Append(a.Text);
        if (a.PressEnter) _text.Append('\n');
        if (a.ReplayKey) Apply(e);
        if (a.SwitchTo is Layout to) active = to;
    }

    private void Apply(KeyEvent e)
    {
        if (_dead != null && e.Kind is KeyKind.Space or KeyKind.Enter or KeyKind.Tab)
        {
            _text.Append(Keyboard.Render(new[] { _dead.Value }, Layout.Greek).Text);
            _dead = null;
            if (e.Kind == KeyKind.Space) return;
        }
        switch (e.Kind)
        {
            case KeyKind.Space: _text.Append(' '); return;
            case KeyKind.Enter: _text.Append('\n'); return;
            case KeyKind.Backspace: if (_text.Length > 0) _text.Length--; return;
            case KeyKind.Key: break;
            default: return;
        }
        if (active == Layout.English) { _text.Append(Keyboard.English(e.Key)); return; }
        if (Keyboard.IsDeadKey(e.Key) && _dead == null) { _dead = e.Key; return; }
        Key[] keys = _dead != null ? new[] { _dead.Value, e.Key } : new[] { e.Key };
        _dead = null;
        _text.Append(Keyboard.Type(keys, Layout.Greek) ?? "?");
    }
}
