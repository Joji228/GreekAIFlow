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
bool greeklishOn = false;
double glMs = 0;
long glCount = 0;
for (int i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--spelling": settings = settings with { Spelling = true }; break;
        case "--margin": settings = settings with { Margin = double.Parse(args[++i]) }; break;
        case "--span_margin": settings = settings with { SpanMargin = double.Parse(args[++i]) }; break;
        case "--spell_accent_add": settings = settings with { SpellAccentAdd = double.Parse(args[++i]) }; break;
        case "--spell_accent_move": settings = settings with { SpellAccentMove = double.Parse(args[++i]) }; break;
        case "--spell_letters": settings = settings with { SpellLetters = double.Parse(args[++i]) }; break;
        case "--greeklish": greeklishOn = true; break;
        case "--spell_later": settings = settings with { SpellLater = true }; break;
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
GreeklishEngine greeklish = new GreeklishEngine(model);
var json = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
long words = 0, wordEnds = 0;
Stopwatch engineTime = new();
double worst = 0;
foreach (string path in files)
    foreach (string line in File.ReadLines(path))
    {
        if (string.IsNullOrWhiteSpace(line)) continue;
        using JsonDocument doc = JsonDocument.Parse(line);
        JsonElement c = doc.RootElement;
        if (skip.Contains(c.GetProperty("id").GetString()!)) continue;
        if (c.TryGetProperty("input", out JsonElement latin))
        {
            if (!greeklishOn) continue;
            long g0 = Stopwatch.GetTimestamp();
            string gotGl = TypeGreeklish(greeklish, latin.GetString()!, out int glWords);
            glMs += Stopwatch.GetElapsedTime(g0).TotalMilliseconds;
            glCount += glWords;
            Console.WriteLine(JsonSerializer.Serialize(new { id = c.GetProperty("id").GetString(), got = gotGl }, json));
            continue;
        }
        string text = c.GetProperty("text").GetString()!;
        string typed = c.TryGetProperty("typed", out JsonElement t) ? t.GetString()! : text;
        Layout start = c.GetProperty("start").GetString() == "el" ? Layout.Greek : Layout.English;
        LayoutEngine engine = new LayoutEngine(model, settings);
        Box box = new Box(engine, start);
        box.TypeText(typed);
        box.Flush();
        words += text.Split(' ').Length;
        wordEnds += box.WordEnds;
        worst = Math.Max(worst, box.Worst);
        engineTime.Elapsed.Add(box.Time);
        Console.WriteLine(JsonSerializer.Serialize(new { id = c.GetProperty("id").GetString(), got = box.Text.TrimEnd(' ') }, json));
    }
if (glCount > 0) Console.Error.WriteLine($"Greeklish: {glCount} words, {glMs / glCount:F1} ms per word");
Console.Error.WriteLine($"{words} words; engine {Box.TotalMs / Math.Max(1, wordEnds):F2} ms per word end on average, worst {worst:F1} ms");

/// <summary>Types Greeklish word by word as gaf/evaluate.py's type_greeklish does: each Latin word is converted
/// when it ends, in the context of the text so far; a "?" right after a Greek word becomes the Greek ";".</summary>
static string TypeGreeklish(GreeklishEngine engine, string typed, out int count)
{
    var screen = new StringBuilder();
    int pos = 0;
    bool lastGreek = false;
    count = 0;
    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(typed, "[A-Za-z0-9]+"))
    {
        string between = typed[pos..m.Index];
        if (lastGreek && between.StartsWith('?')) between = ";" + between[1..];
        screen.Append(between);
        int endAt = m.Index + m.Length;
        string next = endAt < typed.Length ? typed[endAt].ToString() : " ";
        string output = engine.Convert(screen.ToString(), m.Value, next == " " ? " " : next);
        lastGreek = output != m.Value;
        screen.Append(output);
        pos = endAt;
        count++;
    }
    string rest = typed[pos..];
    if (lastGreek && rest.StartsWith('?')) rest = ";" + rest[1..];
    return screen + rest;
}

/// <summary>A text box with Windows' keyboard behaviour; the engine's actions applied as the app applies them.</summary>
sealed class Box(LayoutEngine engine, Layout active)
{
    private readonly StringBuilder _text = new();
    private Key? _dead;
    public string Text => _text.ToString();
    public static double TotalMs;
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
        if (ends) { WordEnds++; TotalMs += ms; Worst = Math.Max(Worst, ms); }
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
