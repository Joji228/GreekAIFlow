using System.Text;

namespace GreekAIFlow;

public enum KeyKind
{
    /// <summary>A key that types something: letters, digits, the accent key, punctuation. Set <see cref="KeyEvent.Key"/>.</summary>
    Key,
    Space,
    Enter,
    Tab,
    Backspace,
    /// <summary>Shift, Ctrl, Alt, Caps Lock, Windows: changes nothing by itself.</summary>
    Modifier,
    /// <summary>Arrows, Home, Delete, a mouse click: the caret may have moved, so start over.</summary>
    Other,
    /// <summary>The user asked to swap the last word to the other language (Shift twice).</summary>
    SwapLastWord,
}

/// <param name="Layout">The keyboard language on when the key was pressed.</param>
/// <param name="WithShortcut">Ctrl, Alt or Windows held (Ctrl+V, Alt+Tab…).</param>
public readonly record struct KeyEvent(KeyKind Kind, Layout Layout, Key Key = default, bool WithShortcut = false);

/// <summary>
/// What to do with a key. If <see cref="Swallow"/> is false it goes through unchanged. Otherwise: first send the
/// same key if <see cref="SendKeyFirst"/> (it completes an accent key waiting in Windows), erase
/// <see cref="Backspaces"/> characters, type <see cref="Text"/>, press Enter or the same key again if asked,
/// and switch the window's keyboard to <see cref="SwitchTo"/> if set.
/// </summary>
public readonly record struct KeyAction(bool Swallow, int Backspaces = 0, string Text = "", bool PressEnter = false,
    bool ReplayKey = false, Layout? SwitchTo = null, bool SendKeyFirst = false)
{
    public static readonly KeyAction PassThrough = new(false);
}

public sealed record LayoutSettings
{
    /// <summary>Nats the other layout's reading must win by for a word to be retyped.</summary>
    public double Margin { get; init; } = 3.0;
    /// <summary>Words just before it are retyped too if the whole stretch then reads this many nats better.</summary>
    public double SpanMargin { get; init; } = 1.0;
    public int MaxSpan { get; init; } = 4;
    /// <summary>
    /// When a word is retyped, all the words before it in the same sentence (typed in the same layout, even ones that
    /// looked right alone) are retyped too if the sentence then reads this many nats better, plus SentencePerWord a word.
    /// </summary>
    public double SentenceMargin { get; init; } = 4.0;
    public double SentencePerWord { get; init; } = 1.0;
    /// <summary>
    /// The first words of a sentence can each read well enough as typed ("to spti": "to" is English, "spti" has a letter
    /// missing) while together they read far better in the other layout. While a sentence is this many words old or
    /// less, they are also judged together, and all retyped (or put back) when that wins by OpeningPerWord nats a word,
    /// plus however much Margin is above its usual 3. 0 words: off.
    /// </summary>
    public int OpeningWords { get; init; } = 4;
    public double OpeningPerWord { get; init; } = 1.0;
    /// <summary>Asked for on top when words typed on the Greek keyboard would turn English: Greek with a typo can read
    /// a little better that way, and must not flip over and back.</summary>
    public double OpeningEnglishExtra { get; init; } = 3.0;
    /// <summary>Speed: not tried when the words, each on its own, read this many nats better as they are.</summary>
    public double OpeningGate { get; init; } = 8.0;
    /// <summary>Speed: the whole sentence is not tried when its words, each on its own, read this many nats better as typed.</summary>
    public double SentenceGate { get; init; } = 20.0;
    /// <summary>Also fix Greek spelling and accents.</summary>
    public bool Spelling { get; init; }
    // Nats a spelling fix must win by, by kind of fix (tuned on the dev split with gaf/spelltune.py).
    /// <summary>An accent on a word typed without one.</summary>
    public double SpellAccentAdd { get; init; } = 3.5;
    /// <summary>The accent moved to another vowel.</summary>
    public double SpellAccentMove { get; init; } = 9.0;
    /// <summary>A vowel sound spelled another way (ι/η/υ/ει/οι, ο/ω, ε/αι).</summary>
    public double SpellLetters { get; init; } = 9.0;
    /// <summary>Extra for a capitalised word in mid-sentence: probably a name.</summary>
    public double SpellNameExtra { get; init; } = 3.0;
    /// <summary>Speed: spelling candidates this many nats behind the best partway through the word are dropped.</summary>
    public double SpellPrune { get; init; } = 12.0;
    /// <summary>Speed: a spelling check that takes longer than this many milliseconds is dropped and the word left as
    /// typed, so a slow computer never holds up typing (0: no limit, as in the tests).</summary>
    public double SpellBudgetMs { get; init; } = 0;
    /// <summary>Judge a word's spelling when the next word ends, with that word as context (call <see
    /// cref="LayoutEngine.Flush"/> when typing stops, so the last word is judged too).</summary>
    public bool SpellLater { get; init; } = true;
    /// <summary>
    /// A word left as typed is still read by the model with the spelling it likes best (when that wins by more than
    /// this many nats), so one unsure word typed without accents does not make the model expect no accents after it.
    /// Negative: off.
    /// </summary>
    public double SpellContextMargin { get; init; } = 0.0;
    // With the spellcheck model (LayoutEngine.Speller), these replace the margins above.
    /// <summary>A Greek word is kept (not retyped as English) when the spellcheck model's spelling of it reads better
    /// than the English by this many nats.</summary>
    public double RespelledMargin { get; init; } = 3.0;
    /// <summary>The spellcheck model must give every change in a word at least this probability.</summary>
    public double SpellSure { get; init; } = 0.9;
    /// <summary>The same for a capitalised word in mid-sentence (probably a name), except for adding a missing accent.</summary>
    public double SpellNameSure { get; init; } = 0.98;
    /// <summary>Letters of text before the word the spellcheck model reads (more changes nothing in tests).</summary>
    public int SpellContextChars { get; init; } = 24;
    /// <summary>With the spellcheck model: a missing accent on a word of two syllables or more is added as soon as the
    /// word ends; everything else waits for the next word.</summary>
    public bool SpellAccentsNow { get; init; } = true;
    /// <summary>Switch the window's keyboard after a fix, so the next words come out right.</summary>
    public bool SwitchKeyboard { get; init; } = true;
    /// <summary>Backspace twice right after a fix puts back what was typed.</summary>
    public bool UndoAndKeepWords { get; init; } = true;
    /// <summary>A word put back by an undo (or swapped back by Shift twice) is never fixed again: it joins the
    /// words left alone, through <see cref="LayoutEngine.WordKeptAsTyped"/>. Off: only that one word stays as typed.</summary>
    public bool RememberUndoneWords { get; init; } = true;
}

/// <summary>
/// Fixes words typed with the wrong keyboard language, key by key, as a keyboard hook sees them. When a word ends,
/// the model scores the keys as typed and as the other layout types them, in the context of the text before; the
/// other reading must win by <see cref="LayoutSettings.Margin"/>. Same decisions as gaf/engine.py's LayoutEngine.
/// </summary>
public sealed class LayoutEngine
{
    private const int MaxHistory = 8, MaxWordLength = 48;

    private sealed class Word
    {
        public required List<Key> Keys;
        public required Layout TypedIn;
        public Layout Layout;
        public required string Screen;
        public string Sep = "";
        public bool SepPortable = true;
        public bool Settled;
        public bool Locked;                       // kept as typed on purpose: never retyped later
        public bool NoSpell;                      // part of an address, a word left alone, perhaps a password: no spelling fixes either
        public double Lead;                       // how much better the other layout read when it was decided (nats)
        public required CharModel.State After;   // the model's state after Screen (not Sep)
    }

    private sealed record UndoInfo(string Original, string Converted, Layout SwitchBack, List<Key> WordKeys, string WordScreen)
    {
        public string Boundary { get; set; } = "";
    }

    private readonly CharModel _model;
    private readonly HashSet<string> _kept = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Word> _history = new();
    private readonly List<Key> _keys = new();
    private CharModel.State _base;          // state after the text before the words in history
    private Layout _wordLayout;
    private bool _wordInvalid, _keepWord, _inAddress, _freshField = true;
    private bool _lost;                     // the current word: how many characters it has on screen is not known
    private UndoInfo? _undo;
    private string? _spellGuess;            // set by Spell: the spelling the model likes best, when not good enough to show
    private Word? _pending;                 // SpellLater: the word whose spelling is judged when the next word ends
    private Word? _nowPrev;                 // spellcheck model: the waiting word, while the word after it ends
    private string? _nowRaw;                // spellcheck model: that word's letters as typed, when its accent was checked

    public LayoutSettings Settings { get; set; }

    /// <summary>A spelling model (Epsilon 1.1 Spellcheck): when set, Greek spelling is judged by it
    /// instead of by candidates and margins.</summary>
    public ISpeller? Speller { get; set; }
    /// <summary>Typo search (needs <see cref="LayoutSettings.Spelling"/>): asked first when a word is judged; the
    /// speller has its say only when the search leaves the word as it is.</summary>
    public TypoSearch? Search { get; set; }

    /// <summary>Raised when the user undoes a fix or swaps a word back, with the word as typed.</summary>
    public event Action<string>? WordKeptAsTyped;

    /// <summary>Spelling checks dropped for taking longer than <see cref="LayoutSettings.SpellBudgetMs"/>.</summary>
    public int SpellChecksDropped { get; private set; }

    public LayoutEngine(CharModel model, LayoutSettings? settings = null)
    {
        _model = model;
        Settings = settings ?? new LayoutSettings();
        _base = model.Start();
    }

    public void KeepAsTyped(string word) { if (!string.IsNullOrWhiteSpace(word)) _kept.Add(word.Trim()); }
    public void ReplaceKeptWords(IEnumerable<string> words) { _kept.Clear(); foreach (string w in words) KeepAsTyped(w); }

    /// <summary>Forget everything: the caret moved, the window changed, or the engine was switched off.</summary>
    public void Reset()
    {
        _keys.Clear();
        _history.Clear();
        _base = _model.Start();
        _wordInvalid = _lost = _keepWord = _inAddress = false;
        _freshField = true;
        _undo = null;
        _pending = null;
    }

    public KeyAction Process(KeyEvent e)
    {
        if (e.Kind == KeyKind.Modifier) return KeyAction.PassThrough;
        Search?.NewKey();
        if (e.WithShortcut || e.Kind == KeyKind.Other) { Reset(); return KeyAction.PassThrough; }
        switch (e.Kind)
        {
            case KeyKind.Backspace: return Backspace(e.Layout);
            case KeyKind.SwapLastWord: return SwapLastWord();
            case KeyKind.Key when Keyboard.IsWordKey(e.Key):
                if (_keys.Count == 0) { _wordLayout = e.Layout; _wordInvalid = _lost = false; }
                else if (e.Layout != _wordLayout) _wordInvalid = _lost = true;
                if (_keys.Count >= MaxWordLength) _wordInvalid = _lost = true; else _keys.Add(e.Key);
                _undo = null;
                return KeyAction.PassThrough;
            default:
                KeyAction ended = EndWord(e);
                // Tab goes to another box: the words so far are not there, so Backspace must not take them back up.
                if (e.Kind == KeyKind.Tab) ClearHistory();
                return ended;
        }
    }

    // ------------------------------------------------------------------ ending a word

    private static readonly char[] Punctuation = ".,;:!?·«»\"'()[]".ToCharArray();
    private static bool AddressSeparator(string s) => s is "@" or "/" or "\\" or "_";
    private static bool Joiner(string s) => s is "." or ":";
    /// <summary>Symbols that suggest a password or code rather than text, right after the first word in a box.</summary>
    private const string PasswordSymbols = @"@#$%^&*_+=|\/<>{}[]~";

    /// <summary>
    /// Ends a word. With <see cref="LayoutSettings.SpellLater"/>, the word before it may be respelled too, now that
    /// the model can see this word after it: the two are then erased and typed again in one action.
    /// </summary>
    private KeyAction EndWord(KeyEvent boundary)
    {
        Word? prev = _pending;
        _pending = null;
        _nowRaw = null;
        if (prev == null) return EndWordCore(boundary);
        if (_history.Count == 0 || _history[^1] != prev) return EndWordCore(boundary);
        if (_keys.Count == 0)
        {
            // No word: Enter or Tab end the text here (judge the waiting word now); punctuation joins its separator.
            if (boundary.Kind is KeyKind.Enter or KeyKind.Tab)
            {
                _pending = prev;
                KeyAction flushed = Flush();
                KeyAction rest = EndWordCore(boundary);
                return flushed.Swallow ? flushed with { PressEnter = boundary.Kind == KeyKind.Enter, ReplayKey = boundary.Kind == KeyKind.Tab } : rest;
            }
            KeyAction a = EndWordCore(boundary);
            if (_history.Count > 0 && _history[^1] == prev) _pending = prev;
            return a;
        }

        int pi = _history.Count - 1;
        CharModel.State prevBefore = StateBefore(pi);
        string prevToken = TokenBefore(pi), prevScreen = prev.Screen;
        // Now: ending the word below may drop the oldest word from the history, which moves every index by one.
        string prevLeft = Speller != null || Search != null ? TextBefore(pi) : "";
        var (shown, eats) = Keyboard.Render(_keys, _wordLayout);
        Layout active = boundary.Layout;
        _nowPrev = prev;
        KeyAction action;
        try { action = EndWordCore(boundary); } finally { _nowPrev = null; }
        if (shown == null || eats || action.SendKeyFirst || prev.Layout != Layout.Greek || prev.Screen != prevScreen) return action;
        if (action.Swallow && action.Backspaces != shown.Length) return action;   // it retyped words before it too

        // What the current word becomes, and what follows it, as the box will show them.
        string newCur, curWord;
        if (action.Swallow)
        {
            newCur = action.Text;
            curWord = _history.Count > 0 && _history[^1] != prev ? _history[^1].Screen : action.Text.TrimEnd(' ');
        }
        else
        {
            string typedSep = boundary.Kind switch
            {
                KeyKind.Space => " ",
                KeyKind.Key => (active == Layout.English ? Keyboard.English(boundary.Key) : Keyboard.Greek(boundary.Key))?.ToString() ?? "\0",
                _ => "",
            };
            if (typedSep == "\0") return action;
            newCur = shown + typedSep;
            curWord = shown;
        }
        string tail = boundary.Kind == KeyKind.Space ? " " : "";
        // A next word typed without accents would pull the model towards none here: judge the word without it then.
        string after = Spelling.LacksAccent(curWord) ? prev.Sep : prev.Sep + curWord + tail;
        string? fixedPrev = Spell(prevBefore, prevScreen, after, prevToken, prevLeft, prev.Sep + (_nowRaw ?? curWord));
        string? read = fixedPrev ?? _spellGuess;
        if (read == null) return action;

        if (fixedPrev != null) prev.Screen = fixedPrev;
        prev.After = prevBefore.Clone();
        _model.Read(prev.After, read);
        int at = _history.IndexOf(prev);
        if (at >= 0 && at + 1 < _history.Count)
        {
            Word cur = _history[at + 1];
            cur.After = prev.After.Clone();
            _model.Read(cur.After, prev.Sep);
            _model.Read(cur.After, cur.Screen);
        }
        if (fixedPrev == null) return action;   // only the model's reading changed
        _undo = null;
        return new KeyAction(true, prevScreen.Length + prev.Sep.Length + shown.Length, fixedPrev + prev.Sep + newCur,
            PressEnter: action.PressEnter || (!action.Swallow && boundary.Kind == KeyKind.Enter),
            ReplayKey: action.ReplayKey || (!action.Swallow && boundary.Kind == KeyKind.Tab),
            SwitchTo: action.SwitchTo);
    }

    /// <summary>
    /// With <see cref="LayoutSettings.SpellLater"/>: judge the waiting word now, with nothing after it. Call it when
    /// typing stops (a pause, Enter, the window losing focus). Returns the fix to apply, or PassThrough.
    /// </summary>
    public KeyAction Flush()
    {
        Search?.NewKey();
        Word? p = _pending;
        _pending = null;
        if (p == null || _history.Count == 0 || _history[^1] != p || _keys.Count > 0) return KeyAction.PassThrough;
        int pi = _history.Count - 1;
        CharModel.State before = StateBefore(pi);
        string? fixedWord = Spell(before, p.Screen, "", TokenBefore(pi), TextBefore(pi), "");
        if (fixedWord == null)
        {
            if (_spellGuess != null) { p.After = before.Clone(); _model.Read(p.After, _spellGuess); }
            return KeyAction.PassThrough;
        }
        string old = p.Screen;
        p.Screen = fixedWord;
        p.After = before.Clone();
        _model.Read(p.After, fixedWord);
        _undo = null;
        return new KeyAction(true, old.Length + p.Sep.Length, fixedWord + p.Sep);
    }

    /// <summary>The token just before history[index] (the previous word with what follows it), "" if none.</summary>
    private string TokenBefore(int index)
    {
        if (index == 0) return "";
        string last = (_history[index - 1].Screen + _history[index - 1].Sep).TrimEnd(' ');
        return last.Length == 0 ? "" : last[(last.LastIndexOf(' ') + 1)..];
    }

    private KeyAction EndWordCore(KeyEvent boundary)
    {
        string sep;
        bool portable;
        switch (boundary.Kind)
        {
            case KeyKind.Space: sep = " "; portable = true; break;
            case KeyKind.Key:
                string en = Keyboard.English(boundary.Key)?.ToString() ?? "", el = Keyboard.Greek(boundary.Key)?.ToString() ?? "";
                sep = boundary.Layout == Layout.English ? en : el;
                portable = en == el && sep.Length == 1;
                break;
            default: sep = ""; portable = false; break;   // Enter, Tab
        }
        bool lineEnds = boundary.Kind == KeyKind.Enter;

        // A box just clicked or tabbed into is "fresh" until a Space: a password has none.
        bool fresh = _freshField;
        if (boundary.Kind == KeyKind.Tab) _freshField = true;
        else if (boundary.Kind == KeyKind.Space) _freshField = false;
        bool inAddress = _inAddress;
        if (boundary.Kind != KeyKind.Key) _inAddress = false;
        else if (AddressSeparator(sep) || (_keys.Count > 0 && Joiner(sep))) _inAddress = true;

        if (_keys.Count == 0)
        {
            _undo = null;
            if (lineEnds || sep.Length == 0) { ClearHistory(); return KeyAction.PassThrough; }
            if (_history.Count > 0) { _history[^1].Sep += sep; _history[^1].SepPortable &= portable; }
            else _model.Read(_base, sep);
            return KeyAction.PassThrough;
        }

        List<Key> keys = new(_keys);
        Layout typedIn = _wordLayout;
        bool invalid = _wordInvalid;
        bool keepAsTyped = _keepWord || inAddress || AddressSeparator(sep)
            || (fresh && boundary.Kind is KeyKind.Enter or KeyKind.Tab)                       // perhaps a password
            || (fresh && boundary.Kind == KeyKind.Key && sep.Length == 1 && PasswordSymbols.Contains(sep[0]));   // "pass#word"
        _keys.Clear();
        _keepWord = false;
        _undo = null;

        var (screen, eatsSpace) = Keyboard.Render(keys, typedIn);
        bool sendKeyFirst = false;
        // An accent key still waiting: only a Space can be dealt with. Enter or Tab would have to be sent before the
        // fix, which then lands after the message was sent or in the next box.
        if (screen == null || invalid || eatsSpace && boundary.Kind != KeyKind.Space) { ClearHistory(); return KeyAction.PassThrough; }
        if (eatsSpace)
        {
            // "Email:" on the Greek keyboard: the colon is an accent key there, and the Space shows it as ¨.
            if (boundary.Kind == KeyKind.Space) sep = "";
            sendKeyFirst = true;
        }
        string tail = sep == " " ? " " : "";

        CharModel.State context = ContextState();
        Word word = new Word { Keys = keys, TypedIn = typedIn, Layout = typedIn, Screen = screen, After = context,
            // The waiting accent is not on screen until the Space: no spelling change may erase it.
            NoSpell = eatsSpace || keepAsTyped || _kept.Contains(screen) || _kept.Contains(screen.Trim(Punctuation)) };
        Layout target = Keyboard.Other(typedIn);
        string? alt = keepAsTyped || _kept.Contains(screen) ? null : Retype(keys, target, sep);

        if (alt == null || alt == screen || !(screen + alt).Any(char.IsLetter))
        {
            word.Settled = !screen.Any(char.IsLetter) || alt == null;
            word.Locked = alt == null;
            return Keep(word, context, sep, portable, lineEnds, tail, typedIn);
        }

        double a = _model.LogProb(context, screen + tail), b = _model.LogProb(context, alt + tail);
        // A misspelled Greek word can read worse than its keys on the English keyboard ("δαιν" and "dain"): with the
        // spellcheck model, read it as the model would spell it before deciding it was English.
        if (b - a >= Settings.Margin && Speller != null && Settings.Spelling && typedIn == Layout.Greek
            && SpellerSpelling(screen) is string respelled
            && _model.LogProb(context, respelled + tail) - b > Settings.RespelledMargin)
            a = b;   // the respelled Greek reads clearly better than the English: keep it Greek
        word.Lead = b - a;
        int span = 0;
        if (b - a < Settings.Margin)
        {
            span = Opening(typedIn, target, 0, screen + tail, alt + tail, word.Lead);
            if (span == 0)
            {
                word.Settled = a - b > Settings.Margin;
                return Keep(word, context, sep, portable, lineEnds, tail, typedIn);
            }
        }
        // Retype it; and the unsettled words just before it, typed in the same layout, if the stretch reads better.
        else
        {
            span = ChooseSpan(typedIn, target, alt + tail);
            span = Math.Max(span, Opening(typedIn, target, span, alt + tail, alt + tail, word.Lead));
        }
        StringBuilder original = new(), converted = new();
        int first = _history.Count - span;
        CharModel.State state = StateBefore(first);
        for (int i = first; i < _history.Count; i++)
        {
            Word w = _history[i];
            original.Append(w.Screen).Append(w.Sep);
            w.Screen = Retype(w.Keys, target, w.Sep)!;
            w.Layout = target;
            w.Settled = true;
            _model.Read(state, w.Screen);
            w.After = state.Clone();
            _model.Read(state, w.Sep);
            converted.Append(w.Screen).Append(w.Sep);
        }
        string readAs = alt;
        if (target == Layout.Greek)
        {
            if (Spell(state, alt, tail) is string better) alt = readAs = better;
            else if (_spellGuess != null) readAs = _spellGuess;
        }
        original.Append(screen);
        converted.Append(alt);
        word.Screen = alt;
        word.Layout = target;
        word.Settled = true;
        word.After = state.Clone();
        _model.Read(word.After, readAs);

        string boundaryText = "";
        bool replay = false;
        switch (boundary.Kind)
        {
            case KeyKind.Space: boundaryText = " "; break;   // typed again if an accent key had used it up
            case KeyKind.Tab: replay = true; break;
            case KeyKind.Key:
                string? t = (target == Layout.Greek ? Keyboard.Greek(boundary.Key) : Keyboard.English(boundary.Key))?.ToString();
                if (string.IsNullOrEmpty(t)) replay = true; else boundaryText = t;
                break;
        }
        AddToHistory(word, boundaryText, portable, lineEnds);
        if (!lineEnds && !replay)
            _undo = new UndoInfo(original.ToString(), converted.ToString(), typedIn, keys, screen) { Boundary = boundaryText };
        return new KeyAction(true, original.Length, converted + boundaryText, PressEnter: lineEnds, ReplayKey: replay,
            SwitchTo: Settings.SwitchKeyboard ? target : null, SendKeyFirst: sendKeyFirst);
    }

    private KeyAction Keep(Word word, CharModel.State context, string sep, bool portable, bool lineEnds, string tail, Layout typedIn)
    {
        _spellGuess = null;   // set again below by a spelling check, if one runs
        string typed = word.Screen;
        // A word typed with σ at the end (the S key, not W): with spelling on, it gets its ς at once.
        if (typedIn == Layout.Greek && Settings.Spelling && !word.NoSpell) word.Screen = FinalSigma(word.Screen, sep);
        if (typedIn == Layout.Greek && Settings.Spelling && Settings.SpellLater && !lineEnds && sep.Length > 0 && !word.NoSpell)
        {
            // With the spellcheck model, a missing accent is added now; the rest waits for the next word.
            string? now = null;
            string read = word.Screen;
            if (Speller != null && Settings.SpellAccentsNow) { now = AccentNow(word.Screen); read = now ?? _spellGuess ?? word.Screen; }
            word.After = context.Clone();
            _model.Read(word.After, read);
            if (now != null) word.Screen = now;
            AddToHistory(word, sep, portable, lineEnds);
            _pending = word;   // judged when the next word ends, or at Flush
            return word.Screen == typed ? KeyAction.PassThrough : new KeyAction(true, typed.Length, word.Screen + sep);
        }
        if (typedIn == Layout.Greek && !word.NoSpell && Spell(context, word.Screen, tail) is string better)
        {
            word.Screen = better;
            word.After = context.Clone();
            _model.Read(word.After, better);
            AddToHistory(word, sep, portable, lineEnds);
            return new KeyAction(true, typed.Length, better + sep, PressEnter: lineEnds);
        }
        word.After = context.Clone();
        _model.Read(word.After, typedIn == Layout.Greek && Settings.Spelling ? _spellGuess ?? word.Screen : word.Screen);
        AddToHistory(word, sep, portable, lineEnds);
        return word.Screen == typed ? KeyAction.PassThrough : new KeyAction(true, typed.Length, word.Screen + sep, PressEnter: lineEnds);
    }

    private int ChooseSpan(Layout typedIn, Layout target, string altWithTail)
    {
        // Near: the unsettled words just before it. Far: every word back to the start of the sentence, settled or not.
        int near = 0, far = 0;
        for (int k = 1; k <= _history.Count; k++)
        {
            Word w = _history[^k];
            if (w.Locked || w.Layout != typedIn || w.Sep.Length == 0 || !w.SepPortable
                || Retype(w.Keys, target, w.Sep) == null) break;   // some keys have no character on the other layout
            if (near == k - 1 && k <= Settings.MaxSpan && !(w.Settled && w.Screen.Any(char.IsLetter))) near = k;
            if (far == k - 1 && !EndsSentence(w)) far = k;
            if (near < k && far < k) break;
        }
        if (far < 2 || Settings.SentenceMargin < 0 || far <= near) far = 0;   // one word back is the near span's job
        if (far > 0)
        {
            // Words that read clearly better as typed, each on its own, make the whole sentence retyped a long shot:
            // do not spend the time.
            double lead = 0;
            for (int k = near + 1; k <= far; k++) lead += _history[^k].Lead;
            if (lead < -Settings.SentenceGate) far = 0;
        }
        int span = 0;
        double best = 0;   // the best reading of the near words and this one, from just before the near words
        if (near > 0)
        {
            int start = _history.Count - near;
            CharModel.State ctx = StateBefore(start);
            double none = _model.LogProb(ctx, Stretch(start, near, 0, target) + altWithTail);
            best = none;
            for (int k = 1; k <= near; k++)
            {
                double s = _model.LogProb(ctx, Stretch(start, near, k, target) + altWithTail);
                if (s - none > Settings.SpanMargin && s > best) { span = k; best = s; }
            }
        }
        if (far > 0)
        {
            // The whole sentence retyped, against the best near choice: both read from just before the sentence;
            // the near choice is the words left as they are (already read by the model) and then its own reading.
            int start = _history.Count - far;
            CharModel.State ctx = StateBefore(start);
            double all = _model.LogProb(ctx, Stretch(start, far, far, target) + altWithTail);
            double keep = near > 0
                ? _model.LogProb(ctx, Stretch(start, far - near, 0, target)) + best
                : _model.LogProb(ctx, Stretch(start, far, 0, target) + altWithTail);
            if (all - keep > Settings.SentenceMargin + Settings.SentencePerWord * far) span = far;
        }
        return span;
    }

    /// <summary>
    /// Early in a sentence, the words so far judged together: how many words before this one to retype with it, because
    /// the sentence so far reads far better that way. That is all of them, or 0. <paramref name="already"/> of them are
    /// going to be retyped anyway; <paramref name="kept"/> is this word as it would be left, <paramref name="other"/>
    /// as it would be retyped.
    /// </summary>
    private int Opening(Layout typedIn, Layout target, int already, string kept, string other, double lead)
    {
        if (!Plausible("", other)) return 0;
        int n = 0;
        double extra = 0;
        while (n < _history.Count)
        {
            Word w = _history[^(n + 1)];
            if (EndsSentence(w)) break;
            if (++n >= Settings.OpeningWords || w.Locked || w.Layout != typedIn || w.Sep.Length == 0 || !w.SepPortable
                || Retype(w.Keys, target, w.Sep) is not string changed || !Plausible(w.Screen, changed))
                return 0;   // no longer the opening, or not all of it can change
            lead += w.TypedIn == typedIn ? w.Lead : -w.Lead;   // Lead is measured away from how the word was typed
            if (target == Layout.English && w.TypedIn == Layout.Greek) extra = Settings.OpeningEnglishExtra;
        }
        if (n <= already || lead < -Settings.OpeningGate) return 0;
        int start = _history.Count - n;
        CharModel.State ctx = StateBefore(start);
        double keep = _model.LogProb(ctx, Stretch(start, n, already, target) + kept);
        double all = _model.LogProb(ctx, Stretch(start, n, n, target) + other);
        double careful = Math.Max(0, Settings.Margin - 3.0);
        int changing = n - already + (kept == other ? 0 : 1);   // words that change only if this says so
        return all - keep > careful + extra + Settings.OpeningPerWord * changing ? n : 0;
    }

    /// <summary>
    /// Whether a word may change only because of the words around it: not a lone "I", not an acronym, and not into
    /// stray accent marks ("TYWMC" is not "ΤΥ΅ΜΨ").
    /// </summary>
    private static bool Plausible(string typed, string other)
    {
        if (other.AsSpan().IndexOfAny('΅', '¨', '΄') >= 0) return false;
        string core = typed.Trim(Punctuation);
        return core != "I" && !(core.Length > 1 && core.All(char.IsUpper));
    }

    /// <summary>History words [start, start+count) with their separators, the last k of them retyped in the target layout.</summary>
    private string Stretch(int start, int count, int k, Layout target)
    {
        StringBuilder sb = new();
        for (int i = 0; i < count; i++)
        {
            Word w = _history[start + i];
            sb.Append(i >= count - k ? Retype(w.Keys, target, w.Sep) : w.Screen).Append(w.Sep);
        }
        return sb.ToString();
    }

    /// <summary>Whether a sentence ends after this word (its separator, or the word's own last character, is . ! or ?).</summary>
    private static bool EndsSentence(Word w)
    {
        foreach (char c in w.Sep) if (c is '.' or '!' or '?' or ';' or '·' or '\n' or '\r') return true;
        string t = w.Screen.TrimEnd();
        return t.Length > 0 && t[^1] is '.' or '!' or '?';
    }

    /// <summary>
    /// With the spellcheck model, when a word ends: the word with a missing accent added (a word of two syllables or
    /// more, nothing else changed), or null. Uses only the text before the word.
    /// </summary>
    private string? AccentNow(string text)
    {
        _spellGuess = null;
        int start = 0, end = text.Length;
        while (start < end && !char.IsLetter(text[start])) start++;
        while (end > start && !char.IsLetter(text[end - 1])) end--;
        string core = text[start..end];
        if (!SpellRules.Touchable(core) || SpellRules.Strip(core) != core || SpellRules.Syllables(core) < 2) return null;
        if (!SpellRules.Allowed(text, start, end, core)) return null;   // an abbreviation ("επιμ.")
        // The same text the word before it is judged on in a moment (see EndWord), so the model runs once.
        string left;
        if (_nowPrev != null && _history.Count > 0 && _history[^1] == _nowPrev)
            left = Cut(TextBefore(_history.Count - 1)) + _nowPrev.Screen + _nowPrev.Sep;
        else left = Cut(TextBefore(_history.Count));
        _nowRaw = core;
        var (fix, guess) = Speller!.Judge(left + core, left.Length, left.Length + core.Length, Settings.SpellSure, Settings.SpellNameSure);
        if (guess != core) _spellGuess = text[..start] + guess + text[end..];
        return SpellRules.AddsAccentOnly(core, fix) ? text[..start] + fix + text[end..] : null;
    }

    /// <summary>The spellcheck model's spelling of a Greek word (punctuation kept), whatever its certainty; null
    /// when it would not change it.</summary>
    private string? SpellerSpelling(string text)
    {
        int start = 0, end = text.Length;
        while (start < end && !char.IsLetter(text[start])) start++;
        while (end > start && !char.IsLetter(text[end - 1])) end--;
        string core = text[start..end];
        if (!SpellRules.Touchable(core)) return null;
        string left = Cut(TextBefore(_history.Count));
        var (_, guess) = Speller!.Judge(left + core, left.Length, left.Length + core.Length, Settings.SpellSure, Settings.SpellNameSure);
        // A model that can add and remove letters can turn gibberish into a shorter word that reads better only for being
        // shorter: here it may only spell the same sounds another way, as a model that cannot add letters does.
        if (guess == core || Speller.Edits && !SpellRules.SameSound(core, guess)) return null;
        return text[..start] + guess + text[end..];
    }

    private string Cut(string left) => left.Length > Settings.SpellContextChars ? left[^Settings.SpellContextChars..] : left;

    /// <summary>The text on screen before history[index] (only its end: the spellcheck model reads a few words).</summary>
    private string TextBefore(int index)
    {
        var sb = new StringBuilder();
        for (int i = index - 1; i >= 0 && sb.Length < 2 * Settings.SpellContextChars; i--)
            sb.Insert(0, _history[i].Screen + _history[i].Sep);
        return sb.ToString();
    }

    /// <summary>
    /// A better spelling of a Greek word (punctuation stuck to it kept), or null. With the spellcheck model it reads
    /// <paramref name="left"/> (text before the word) and <paramref name="right"/> (what follows it, up to the end of
    /// the next word); otherwise it scores candidates after <paramref name="context"/> followed by <paramref name="tail"/>.
    /// </summary>
    private string? Spell(CharModel.State context, string text, string tail, string? prevToken = null, string? left = null, string? right = null)
    {
        _spellGuess = null;
        if (!Settings.Spelling) return null;
        int start = 0, end = text.Length;
        while (start < end && !char.IsLetter(text[start])) start++;
        while (end > start && !char.IsLetter(text[end - 1])) end--;
        if (Search != null && SearchWord(context, text, start, end, left ?? TextBefore(_history.Count), right ?? tail) is string found) return found;
        if (Speller != null) return SpellWithModel(text, start, end, left ?? TextBefore(_history.Count), right ?? tail);
        string core = text[start..end];
        List<string> cands = Spelling.Candidates(core);
        if (cands.Count < 2) return null;
        // Spellings already far behind partway through the word cannot win by a margin at its end: stop reading them.
        long deadline = Settings.SpellBudgetMs > 0
            ? System.Diagnostics.Stopwatch.GetTimestamp() + (long)(Settings.SpellBudgetMs * System.Diagnostics.Stopwatch.Frequency / 1000)
            : 0;
        double[]? scores = _model.LogProbMany(context, cands.Select(c => text[..start] + c + text[end..] + tail).ToList(), Settings.SpellPrune, deadline);
        if (scores == null) { SpellChecksDropped++; return null; }
        string prev = prevToken ?? TokenBefore(_history.Count);
        string best = Spelling.Choose(core, cands, scores, Spelling.SentenceStart(prev), Settings);
        if (best == core && Settings.SpellContextMargin >= 0)
        {
            int top = 0;
            for (int i = 1; i < scores.Length; i++) if (scores[i] > scores[top]) top = i;
            if (top > 0 && scores[top] - scores[0] > Settings.SpellContextMargin) _spellGuess = text[..start] + cands[top] + text[end..];
        }
        return best == core ? null : text[..start] + best + text[end..];
    }

    /// <summary>The word as the typo search writes it, or null when it leaves it alone. A capital in mid-sentence
    /// (probably a name) needs a surer fix; <paramref name="right"/> is what follows the word on screen.</summary>
    private string? SearchWord(CharModel.State context, string text, int start, int end, string left, string right)
    {
        string core = text[start..end];
        if (!SpellRules.Touchable(core)) return null;
        bool named = char.IsUpper(core[0]) && SpellRules.NameLike(left + text, left.Length + start);
        // A second accent may be right before a word that leans back ("ερωτήματός σας"). A full stop after a consonant other than ς
        // or ν: an abbreviation ("δισ."). Stuck to a digit or a hyphen: part of a longer term ("4-φωσφο...").
        string after = text[end..] + right;
        if (SpellRules.LeansOnNext(core, after)) return null;
        if (after.StartsWith('.') && !"αεηιουωάέήίόύώςνϊϋ".Contains(char.ToLowerInvariant(core[^1]))) return null;
        if (start > 0 && (text[start - 1] == '-' || char.IsDigit(text[start - 1]))) return null;
        CharModel.State state = context;
        if (start > 0) { state = context.Clone(); _model.Read(state, text[..start]); }
        int last = right.Length;
        while (last > 0 && !char.IsLetter(right[last - 1])) last--;
        string fix = Search!.Fix(state, core, text[end..] + right[..last], named ? Search.NameMargin : 0);
        if (fix == core || !SpellRules.Allowed(text, start, end, fix)) return null;
        return text[..start] + fix + text[end..];
    }

    private string? SpellWithModel(string text, int start, int end, string left, string right)
    {
        string core = text[start..end];
        if (!SpellRules.Touchable(core)) return null;
        left = Cut(left);
        int last = right.Length;
        while (last > 0 && !char.IsLetter(right[last - 1])) last--;
        string window = left + text + right[..last];
        int at = left.Length + start;
        var (fix, guess) = Speller!.Judge(window, at, at + core.Length, Settings.SpellSure, Settings.SpellNameSure);
        if (guess != core) _spellGuess = text[..start] + guess + text[end..];
        return fix == core ? null : text[..start] + fix + text[end..];
    }

    /// <summary>
    /// The keys as the layout types them; in Greek a σ that ends the word is ς (no Greek word ends in σ),
    /// unless a period follows (abbreviations: "δισ.").
    /// </summary>
    public static string? Retype(IReadOnlyList<Key> keys, Layout layout, string after = "")
    {
        string? text = Keyboard.Type(keys, layout);
        return layout != Layout.Greek || text == null ? text : FinalSigma(text, after);
    }

    /// <summary>A Greek word's last σ written as ς (no Greek word ends in σ), unless a period follows: "δισ.".</summary>
    public static string FinalSigma(string text, string after = "")
    {
        int last = text.Length - 1;
        while (last >= 0 && !char.IsLetter(text[last])) last--;
        string next = text[(last + 1)..] + after;
        if (next.StartsWith('.') || next.StartsWith('\'') || next.StartsWith('’')) return text;   // σελ. 4, δώσ' μου
        return last >= 1 && text[last] == 'σ' && char.IsLetter(text[last - 1]) ? text[..last] + "ς" + text[(last + 1)..] : text;
    }

    // ------------------------------------------------------------------ model state of the text on screen

    /// <summary>The state after all the text so far (the words in history and their separators).</summary>
    private CharModel.State ContextState() => StateBefore(_history.Count);

    /// <summary>The state after the text before history[index].</summary>
    private CharModel.State StateBefore(int index)
    {
        if (index == 0) return _base.Clone();
        Word w = _history[index - 1];
        CharModel.State s = w.After.Clone();
        _model.Read(s, w.Sep);
        return s;
    }

    private void AddToHistory(Word word, string sep, bool portable, bool lineEnds)
    {
        if (lineEnds) { ClearHistory(); return; }
        word.Sep = sep;
        word.SepPortable = portable;
        _history.Add(word);
        if (_history.Count > MaxHistory)
        {
            _base = StateBefore(1);
            _history.RemoveAt(0);
        }
    }

    private void ClearHistory()
    {
        _pending = null;
        _history.Clear();
        _base = _model.Start();
    }

    // ------------------------------------------------------------------ Backspace, undo, swap

    private KeyAction Backspace(Layout keyboard)
    {
        _pending = null;
        if (_keys.Count > 0)
        {
            // Never retype earlier words from a count that may be wrong.
            if (_lost) ClearHistory();
            RemoveLastKey();
            _undo = null;
            return KeyAction.PassThrough;
        }
        if (_undo != null && Settings.UndoAndKeepWords)
        {
            if (_undo.Boundary.Length > 0)
            {
                // An ordinary Backspace deletes the space; undo is one more Backspace away.
                _undo.Boundary = "";
                if (_history.Count > 0) _history[^1].Sep = "";
                return KeyAction.PassThrough;
            }
            UndoInfo u = _undo;
            Reset();
            TakeUp(u.WordKeys, u.SwitchBack, u.WordScreen, u.SwitchBack);
            _keepWord = true;
            _freshField = false;
            if (Settings.RememberUndoneWords) { KeepAsTyped(u.WordScreen); WordKeptAsTyped?.Invoke(u.WordScreen); }
            return new KeyAction(true, u.Converted.Length, u.Original, SwitchTo: Settings.SwitchKeyboard ? u.SwitchBack : null);
        }
        if (_history.Count > 0)
        {
            Word last = _history[^1];
            if (last.Sep.Length > 0) { last.Sep = last.Sep[..^1]; return KeyAction.PassThrough; }
            // Back into the previous word: keep following it.
            _history.RemoveAt(_history.Count - 1);
            TakeUp(last.Keys, last.Layout, last.Screen, keyboard);
            RemoveLastKey();
        }
        return KeyAction.PassThrough;
    }

    /// <summary>Takes up a word already on screen, so Backspace can go on into it and past it.</summary>
    private void TakeUp(List<Key> keys, Layout layout, string screen, Layout keyboard)
    {
        _lost = false;
        _wordInvalid = Keyboard.Type(keys, layout) != screen;
        _wordLayout = _wordInvalid ? keyboard : layout;
        // A word the app respelled no longer matches its keys: leave it alone, counting one "key" per character.
        _keys.AddRange(_wordInvalid ? Enumerable.Repeat(new Key('a', false), screen.Length) : keys);
    }

    private void RemoveLastKey()
    {
        if (_keys.Count == 0) return;
        if (_wordLayout == Layout.Greek)
        {
            if (Keyboard.IsDeadKey(_keys[^1])) { _wordInvalid = _lost = true; return; }
            if (_keys.Count >= 2 && Keyboard.IsDeadKey(_keys[^2]))
            {
                // ά is one character; an accent that did not join its letter (΅ε) is two, and cannot be followed.
                if (Keyboard.Type(new[] { _keys[^2], _keys[^1] }, Layout.Greek)?.Length != 1) { _wordInvalid = _lost = true; return; }
                _keys.RemoveAt(_keys.Count - 1);
            }
        }
        _keys.RemoveAt(_keys.Count - 1);
    }

    /// <summary>Shift twice: the word being typed, or the last one, in the other language.</summary>
    private KeyAction SwapLastWord()
    {
        _pending = null;
        _undo = null;
        if (_keys.Count > 0)
        {
            if (_wordInvalid) return KeyAction.PassThrough;
            Layout other = Keyboard.Other(_wordLayout);
            string? screen = Keyboard.Type(_keys, _wordLayout), swapped = Keyboard.Type(_keys, other);
            if (screen == null || swapped == null) return KeyAction.PassThrough;
            _wordLayout = other;
            _keepWord = true;
            return new KeyAction(true, screen.Length, swapped, SwitchTo: Settings.SwitchKeyboard ? other : null);
        }
        if (_history.Count > 0)
        {
            Word last = _history[^1];
            Layout other = Keyboard.Other(last.Layout);
            string? swapped = other == last.TypedIn ? Keyboard.Type(last.Keys, other) : Retype(last.Keys, other, last.Sep);
            if (swapped == null || !last.SepPortable) return KeyAction.PassThrough;
            if (other == last.TypedIn && Settings.UndoAndKeepWords && Settings.RememberUndoneWords) { KeepAsTyped(swapped); WordKeptAsTyped?.Invoke(swapped); }
            KeyAction action = new KeyAction(true, last.Screen.Length + last.Sep.Length, swapped + last.Sep,
                SwitchTo: Settings.SwitchKeyboard ? other : null);
            CharModel.State s = StateBefore(_history.Count - 1);
            _model.Read(s, swapped);
            last.Screen = swapped;
            last.Layout = other;
            last.Settled = true;
            last.After = s;
            return action;
        }
        return KeyAction.PassThrough;
    }
}
