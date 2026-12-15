// Greek AI Flow benchmark: runs GreekReFlow's engine on the test sets.
// Licensed under the GNU General Public License v3.0, as it links GreekReFlow's GreekFlow.Core.
//
// Usage: dotnet run -c Release -- SET.jsonl... > results.jsonl
// For each test case it types the text into a simulated text box, word by word, each word on the keys of its
// own language, starting with the layout in "start"; applies the engine's fixes and keyboard switches as the
// app does; and writes {"id", "got"} with what ends up in the box. Greeklish cases type "input" instead.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GreekFlow.Core;
using GreekFlow.Core.Layouts;

Console.OutputEncoding = new UTF8Encoding(false);
Stopwatch load = Stopwatch.StartNew();
LayoutLexicon lexicon = LayoutLexicon.LoadEmbedded();
Lazy<GreeklishConverter> converter = new(() => GreeklishConverter.LoadEmbedded());
Console.Error.WriteLine($"lexicon loaded in {load.ElapsedMilliseconds} ms");

long words = 0;
Stopwatch engineTime = new Stopwatch();
foreach (string path in args)
{
    foreach (string line in File.ReadLines(path))
    {
        if (string.IsNullOrWhiteSpace(line)) continue;
        using JsonDocument doc = JsonDocument.Parse(line);
        JsonElement c = doc.RootElement;
        string id = c.GetProperty("id").GetString()!;
        string text = c.GetProperty("text").GetString()!;
        string got;
        if (c.TryGetProperty("input", out JsonElement input))
            got = Greeklish.Run(converter.Value, input.GetString()!, engineTime);
        else
            got = Layout.Run(lexicon, c.TryGetProperty("typed", out JsonElement typed) ? typed.GetString()! : text, c.GetProperty("start").GetString() == "el" ? KeyboardLanguage.Greek : KeyboardLanguage.English, engineTime);
        words += text.Split(' ').Length;
        Console.WriteLine(JsonSerializer.Serialize(new { id, got }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
Console.Error.WriteLine($"{words} words, engine time {engineTime.Elapsed.TotalMilliseconds / Math.Max(1, words):F3} ms per word");

static class Layout
{
    private static readonly GreekKeyboard Greek = GreekKeyboard.Standard;
    private static readonly Dictionary<char, PhysicalKey[]> GreekKeys = BuildGreekKeys();

    public static string Run(LayoutLexicon lexicon, string text, KeyboardLanguage start, Stopwatch engineTime)
    {
        LayoutFixer fixer = new LayoutFixer(lexicon, Greek);
        Box box = new Box(fixer, start, engineTime);
        KeyboardLanguage meant = text.Any(IsGreekLetter) ? KeyboardLanguage.Greek : KeyboardLanguage.English;
        // A click into the box first, as when someone starts typing, then the words, then a final space
        // so the last word is judged too.
        box.Press(new LayoutKeyPress(LayoutKeyType.Other, start));
        foreach (string token in (text + " ").Split(' '))
        {
            if (token.Any(IsGreekLetter)) meant = KeyboardLanguage.Greek;
            else if (token.Any(char.IsAsciiLetter)) meant = KeyboardLanguage.English;
            foreach (char ch in token)
                foreach (PhysicalKey key in KeysFor(ch, meant) ?? KeysFor(ch, Other(meant)) ?? throw new ArgumentException($"can't type {ch}"))
                    box.Press(new LayoutKeyPress(LayoutKeyType.Key, start, key));
            box.Press(new LayoutKeyPress(LayoutKeyType.Space, start));
        }
        return box.Text.TrimEnd(' ');
    }

    private static KeyboardLanguage Other(KeyboardLanguage l) => l == KeyboardLanguage.Greek ? KeyboardLanguage.English : KeyboardLanguage.Greek;
    private static bool IsGreekLetter(char c) => c is >= 'Ͱ' and <= 'Ͽ';

    private static PhysicalKey[]? KeysFor(char c, KeyboardLanguage layout)
    {
        if (layout == KeyboardLanguage.Greek) return GreekKeys.GetValueOrDefault(c);
        for (char code = ' '; code < 127; code++)
            foreach (bool shift in new[] { false, true })
                if (EnglishKeyboard.Char(new PhysicalKey(code, shift)) == c) return new[] { new PhysicalKey(code, shift) };
        return null;
    }

    private static Dictionary<char, PhysicalKey[]> BuildGreekKeys()
    {
        var keys = new Dictionary<char, PhysicalKey[]>();
        var all = new List<PhysicalKey>();
        for (char code = ' '; code < 127; code++)
            foreach (bool shift in new[] { false, true })
                if (Greek.Knows(new PhysicalKey(code, shift))) all.Add(new PhysicalKey(code, shift));
        foreach (PhysicalKey k in all.Where(k => !Greek.IsDeadKey(k)))
            if (Greek.Type(new[] { k }) is { Length: 1 } s) keys.TryAdd(s[0], new[] { k });
        foreach (PhysicalKey d in all.Where(Greek.IsDeadKey))
            foreach (PhysicalKey k in all.Where(k => !Greek.IsDeadKey(k)))
                if (Greek.Type(new[] { d, k }) is { Length: 1 } s) keys.TryAdd(s[0], new[] { d, k });
        return keys;
    }

    /// <summary>A text box with Windows' keyboard behaviour, and the engine's actions applied as the app applies them.</summary>
    private sealed class Box(LayoutFixer fixer, KeyboardLanguage active, Stopwatch engineTime)
    {
        private readonly StringBuilder _text = new StringBuilder();
        private PhysicalKey? _dead;
        public string Text => _text.ToString();

        public void Press(LayoutKeyPress press)
        {
            press = press with { Language = active };
            engineTime.Start();
            LayoutAction action = fixer.Process(press);
            engineTime.Stop();
            if (!action.Swallow) { Apply(press); return; }
            if (action.SendKeyFirst) Apply(press);
            _dead = null;
            _text.Length -= Math.Min(action.Backspaces, _text.Length);
            _text.Append(action.Text);
            if (action.PressEnter) _text.Append('\n');
            if (action.ReplayKey) Apply(press);
            if (action.SwitchTo is KeyboardLanguage to) active = to;
        }

        private void Apply(LayoutKeyPress press)
        {
            if (_dead != null && press.Type is LayoutKeyType.Space or LayoutKeyType.Enter or LayoutKeyType.Tab)
            {
                // An accent key then Space types the accent alone, and no space.
                _text.Append(Greek.AccentAlone(_dead.Value));
                _dead = null;
                if (press.Type == LayoutKeyType.Space) return;
            }
            switch (press.Type)
            {
                case LayoutKeyType.Space: _text.Append(' '); return;
                case LayoutKeyType.Enter: _text.Append('\n'); return;
                case LayoutKeyType.Backspace: if (_text.Length > 0) _text.Length--; return;
                case LayoutKeyType.Key: break;
                default: return;
            }
            if (active == KeyboardLanguage.English) { _text.Append(EnglishKeyboard.Char(press.Key)); return; }
            if (Greek.IsDeadKey(press.Key) && _dead == null) { _dead = press.Key; return; }
            PhysicalKey[] keys = _dead != null ? new[] { _dead.Value, press.Key } : new[] { press.Key };
            _dead = null;
            _text.Append(Greek.Type(keys) ?? "?");
        }
    }
}

static class Greeklish
{
    public static string Run(GreeklishConverter converter, string input, Stopwatch engineTime)
    {
        KeystrokeProcessor processor = new KeystrokeProcessor(converter) { GreekQuestionMark = true };
        StringBuilder box = new StringBuilder();
        processor.Reset();
        foreach (char ch in input + " ")
        {
            KeyPress key = Classify(ch);
            engineTime.Start();
            KeyAction action = processor.Process(key);
            engineTime.Stop();
            if (!action.Swallow) { box.Append(ch); continue; }
            box.Length -= Math.Min(action.Backspaces, box.Length);
            box.Append(action.Text);
            if (action.PressEnter) box.Append('\n');
            if (action.ReplayKey) box.Append(ch);
        }
        return box.ToString().TrimEnd(' ');
    }

    // As the app classifies keys on the English layout.
    private static KeyPress Classify(char c) => c switch
    {
        ' ' => new KeyPress(KeyType.Space, ' '),
        _ when char.IsAsciiLetterOrDigit(c) => new KeyPress(KeyType.WordChar, c),
        '.' or '>' or ',' or '<' or ';' or ':' or '/' or '?' or '!' => new KeyPress(KeyType.Punctuation, c),
        '\'' => new KeyPress(KeyType.WordEnd, '\''),
        _ => new KeyPress(KeyType.WordEnd, '\0'),
    };
}
