// Runs Greek AI Flow's C# engine on the test sets, typing each case into a simulated text box the same way the
// GreekReFlow benchmark runner and gaf/evaluate.py do. Writes {"id", "got"} per case.
// Usage: dotnet run -c Release -- MODEL.gafm [--spelling] [--speller SPELL.gafm] [--margin 3] [--skip DONE.jsonl] SET.jsonl... > results.jsonl
// A CC1 model (gaf/cc1app.py) is also the spelling model: --cc1_sure, --cc1_name_sure.
// So is a CC2 model (gaf/cc2app.py): --cc2_margin, --cc2_name_margin, --cc2_accent_margin, --cc2_beam, --cc2_no_quick,
// --cc2_agree M (both heads must agree; the writer margin may be as low as M), --cc2_agree_name M, --cc2_writer_only.
// --speller: judge spelling with Epsilon 1 Spellcheck (--spell_sure, --spell_name_sure, --spell_context_chars,
// --spell_wait: no accents at once, --one_core: the spellcheck model on one core).
// --search: the typo search (--search_margin, --search_gate, --search_width, --search_letters, --search_keep,
// --search_budget: ms).
// --stream N: type N cases one after another into the same text box, without starting over (long texts).
// --key_times FILE: the engine's time for every key, one "ms word_end(0/1)" per line (for typing-speed checks).
// --skip: cases whose id is already in DONE.jsonl are not run again (to continue an interrupted run with >>).
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GreekAIFlow;

Console.OutputEncoding = new UTF8Encoding(false);
// A CC1 file is the keyboard model and the spelling model in one: both are used (--cc1_sure sets its certainty).
FixHead? cc1 = FixHead.IsCc1(args[0]) ? FixHead.Load(args[0], args.Contains("--int8")) : null;
WriterHead? cc2 = cc1 == null && WriterHead.IsCc2(args[0]) ? WriterHead.Load(args[0], args.Contains("--int8")) : null;
TrunkReader? head = (TrunkReader?)cc1 ?? cc2;
CharModel model = head?.Trunk ?? CharModel.Load(args[0], args.Contains("--int8"));
LayoutSettings settings = new LayoutSettings();
SpellModel? speller = null;
SpellModel? speller2 = null;      // --speller2: a second spellcheck asked only when the first leaves a word alone
double speller2Sure = 0.95;
List<string> files = new();
HashSet<string> skip = new();
int stream = 1;
string? keyTimes = null;
string? frames = null;
string[] keep = [];
bool search = false;
string? searchDump = null;
double searchMargin = 1.0, searchGate = 0, searchBudget = 0, searchKeyBudget = 0, nameMargin = 2.0;
int searchWidth = 64, searchLetters = 14, searchKeep = 24;
bool picker = true;
double pickerMargin = 1.0;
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
        case "--cc1_sure": cc1!.Sure = double.Parse(args[++i]); break;
        case "--cc1_name_sure": cc1!.NameSure = double.Parse(args[++i]); break;
        case "--speller": speller = SpellModel.Load(args[++i], args.Contains("--int8")); break;
        case "--one_core": if (speller != null) speller.TwoCores = false; break;
        case "--speller2": speller2 = SpellModel.Load(args[++i], args.Contains("--int8")); break;
        case "--speller2_sure": speller2Sure = double.Parse(args[++i]); break;
        case "--spell_accent_sure": speller!.AccentSure = double.Parse(args[++i]); break;
        case "--spell_sure": settings = settings with { SpellSure = double.Parse(args[++i]) }; break;
        case "--spell_name_sure": settings = settings with { SpellNameSure = double.Parse(args[++i]) }; break;
        case "--spell_context_chars": settings = settings with { SpellContextChars = int.Parse(args[++i]) }; break;
        case "--cc1_fresh": head!.ReuseStates = false; break;
        case "--cc2_margin": cc2!.Margin = double.Parse(args[++i]); break;
        case "--cc2_name_margin": cc2!.NameMargin = double.Parse(args[++i]); break;
        case "--cc2_accent_margin": cc2!.AccentMargin = double.Parse(args[++i]); break;
        case "--cc2_beam": cc2!.Beam = int.Parse(args[++i]); break;
        case "--cc2_no_quick": cc2!.QuickKeep = false; break;
        case "--cc2_agree": cc2!.Agree = double.Parse(args[++i]); break;
        case "--cc2_agree_name": cc2!.AgreeName = double.Parse(args[++i]); break;
        case "--cc2_writer_only": cc2!.UseAgree = false; break;
        case "--cc2_alone": cc2!.Alone = double.Parse(args[++i]); break;
        case "--cc1_whole": cc1!.WholeWords = true; break;
        case "--cc1_budget": head!.BudgetMs = double.Parse(args[++i]); break;
        case "--cc1_key_budget": head!.KeyBudgetMs = double.Parse(args[++i]); break;
        case "--cc1_accent_sure": cc1!.AccentSure = double.Parse(args[++i]); break;
        case "--spell_wait": settings = settings with { SpellAccentsNow = false }; break;
        case "--time_speller":
            // ms for one look at a window of N letters, on one core
            int n = int.Parse(args[++i]);
            string w = string.Concat(Enumerable.Repeat("Θα σε παρω τηλεφωνο αυριο το πρωι ", 10))[..n];
            speller!.TwoCores = false;
            for (int k = 0; k < 20; k++) speller.Probabilities(w, 0, 8);
            var clock = Stopwatch.StartNew();
            for (int k = 0; k < 200; k++) speller.Probabilities(w, 0, 8);
            Console.Error.WriteLine($"{n} letters: {clock.Elapsed.TotalMilliseconds / 200:F2} ms");
            return;
        case "--respelled_margin": settings = settings with { RespelledMargin = double.Parse(args[++i]) }; break;
        case "--keep": keep = args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries); break;
        case "--stream": stream = int.Parse(args[++i]); break;
        case "--key_times": keyTimes = args[++i]; break;
        case "--search": search = true; break;
        case "--search_dump": search = true; searchDump = args[++i]; break;
        case "--no_picker": picker = false; break;
        case "--picker_margin": pickerMargin = double.Parse(args[++i]); break;
        case "--search_margin": searchMargin = double.Parse(args[++i]); break;
        case "--search_gate": searchGate = double.Parse(args[++i]); break;
        case "--search_budget": searchBudget = double.Parse(args[++i]); break;
        case "--search_key_budget": searchKeyBudget = double.Parse(args[++i]); break;
        case "--name_margin": nameMargin = double.Parse(args[++i]); break;
        case "--search_width": searchWidth = int.Parse(args[++i]); break;
        case "--search_letters": searchLetters = int.Parse(args[++i]); break;
        case "--search_keep": searchKeep = int.Parse(args[++i]); break;
        case "--too_slow": Box.TooSlowMs = double.Parse(args[++i]); break;   // as the app: a slower key goes through untouched
        case "--int8": break;   // read above, when the model is loaded
        case "--frames": frames = args[++i]; Box.Frames = new(); break;
        case "--skip":
            string done = args[++i];
            if (File.Exists(done))
                foreach (string l in File.ReadLines(done))
                    try { skip.Add(JsonDocument.Parse(l).RootElement.GetProperty("id").GetString()!); } catch (JsonException) { }
            break;
        default: files.Add(args[i]); break;
    }
}
TypoSearch? typos = search ? new TypoSearch(model) { Margin = searchMargin, Gate = searchGate, BudgetMs = searchBudget, Width = searchWidth, Letters = searchLetters, Keep = searchKeep, UsePicker = picker, PickerMargin = pickerMargin, NameMargin = nameMargin, KeyBudgetMs = searchKeyBudget } : null;
// --search_dump: every searched word and its candidates, with the case it came from (what the picker learns from).
StreamWriter? dump = searchDump == null ? null : new StreamWriter(searchDump, false, new UTF8Encoding(false));
string caseId = "";
if (dump != null)
    typos!.Seen = (core, tail, cands) => dump.WriteLine(string.Join('\t',
        new[] { caseId, core, tail }.Concat(cands.Select(c => $"{c.Word}|{c.Lm:F3}|{c.After:F3}|{c.Slips:x}"))));
long words = 0, wordEnds = 0, dropped = 0;
Stopwatch engineTime = new();
double worst = 0;
var cases = new List<(string Id, string Text, string Typed, Layout Start)>();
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
        cases.Add((c.GetProperty("id").GetString()!, text, typed, c.GetProperty("start").GetString() == "el" ? Layout.Greek : Layout.English));
    }
for (int first = 0; first < cases.Count; first += stream)
{
    var group = cases.Skip(first).Take(stream).ToList();
    caseId = group[0].Id;
    head?.Reset();
    LayoutEngine engine = new LayoutEngine(model, settings) { Speller = speller2 != null ? new PairSpeller(speller!, speller2, speller2Sure) : (ISpeller?)speller ?? (ISpeller?)cc1 ?? cc2, Search = typos };
    engine.ReplaceKeptWords(keep);
    Box box = new Box(engine, group[0].Start);
    // One long text: each case's words follow the last case's, as if typed in one go.
    box.TypeText(string.Join(" ", group.Select(g => g.Typed)));
    box.Flush();
    string[] all = box.Text.TrimEnd(' ').Split(' ');
    int at = 0;
    foreach (var g in group)
    {
        int n = g.Typed.Split(' ').Length;
        string got = at + n <= all.Length ? string.Join(" ", all[at..(at + n)]) : string.Join(" ", all[Math.Min(at, all.Length)..]);
        at += n;
        words += g.Text.Split(' ').Length;
        Console.WriteLine(Row(g.Id, got));
    }
    wordEnds += box.WordEnds;
    dropped += engine.SpellChecksDropped;
    worst = Math.Max(worst, box.Worst);
}
dump?.Dispose();
if (frames != null) File.WriteAllLines(frames, Box.Frames!.Select(f => Row(f.Layout == Layout.Greek ? "el" : "en", f.Text)));
if (keyTimes != null) File.WriteAllLines(keyTimes, Box.KeyTimes.Select(k => $"{k.Ms:F3} {(k.End ? 1 : 0)}"));
Box.Times.Sort();
double Pct(double q) => Box.Times.Count == 0 ? 0 : Box.Times[Math.Min(Box.Times.Count - 1, (int)(q * Box.Times.Count))];
Console.Error.WriteLine($"{words} words; engine {Box.TotalMs / Math.Max(1, wordEnds):F2} ms per word end on average, " +
                        $"99% under {Pct(0.99):F1} ms, 99.9% under {Pct(0.999):F1} ms, worst {worst:F1} ms" +
                        (Box.TooSlowMs > 0 ? $"; {Box.SlowKeys} keys over {Box.TooSlowMs} ms thrown away" : "") +
                        (dropped > 0 ? $"; {dropped} spelling checks dropped for time" : "") +
                        (head != null ? $"; trunk read {head.CharsRead / (double)Math.Max(1, wordEnds):F1} characters per word end for fixes, {head.Dropped} checks out of time" : "") +
                        (typos != null ? $"; typo search ran on {typos.Searched} words ({typos.Skipped} skipped, {typos.GaveUp} given up at the time limit), {typos.Steps / (double)Math.Max(1, typos.Searched):F0} model steps each" : "") +
                        (speller != null ? $"; spellcheck model ran {speller.Runs / (double)Math.Max(1, wordEnds):F2} times per word end" : ""));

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
    public static double TotalMs, TooSlowMs;
    public static long SlowKeys;
    public static readonly List<double> Times = new();
    public static readonly List<(double Ms, bool End)> KeyTimes = new();
    /// <summary>With --frames: the text and keyboard after every key (and after the pause at the end).</summary>
    public static List<(string Text, Layout Layout)>? Frames;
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
        if (a.Swallow)
        {
            _text.Length -= Math.Min(a.Backspaces, _text.Length);
            _text.Append(a.Text);
        }
        Frames?.Add((Text, active));
    }

    private void Press(KeyEvent e)
    {
        PressCore(e);
        if (e.Kind != KeyKind.Other) Frames?.Add((Text, active));
    }

    private void PressCore(KeyEvent e)
    {
        e = e with { Layout = active };
        bool ends = e.Kind != KeyKind.Key || !Keyboard.IsWordKey(e.Key);
        long t0 = Stopwatch.GetTimestamp();
        KeyAction a = engine.Process(e);
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        if (ends) { WordEnds++; TotalMs += ms; Times.Add(ms); Worst = Math.Max(Worst, ms); }
        KeyTimes.Add((ms, ends));
        if (TooSlowMs > 0 && ms > TooSlowMs) { SlowKeys++; engine.Reset(); Apply(e); return; }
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

/// <summary>Two spellchecks: the first decides as usual; where it leaves a word as typed, the second may still fix it,
/// at its own certainty. A test of whether today's spellcheck plus a typo model beats either alone (and at what cost).</summary>
sealed class PairSpeller(ISpeller first, ISpeller second, double secondSure) : ISpeller
{
    public (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure)
    {
        var a = first.Judge(text, start, end, sure, nameSure);
        if (a.Fix != text[start..end]) return a;
        var b = second.Judge(text, start, end, secondSure, Math.Max(secondSure, nameSure));
        return b.Fix != text[start..end] ? b : a;
    }
}
