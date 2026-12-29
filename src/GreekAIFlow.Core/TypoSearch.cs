using System.Diagnostics;

namespace GreekAIFlow;

/// <summary>
/// Typo and spelling fixes by search (the C# side of gaf/search.py). The keyboard model spells out the words that may
/// have been meant, at most one slip from what was typed (missing, extra, swapped or wrong-key letter, sound-alike
/// letters such as ο/ω and ι/η/ει, accents), and keeps the one that reads best with what follows it. No dictionary
/// proposes words: a word list (<see cref="Known"/>) only decides how sure the picker must be.
/// </summary>
public sealed class TypoSearch
{
    private readonly CharModel _model;

    /// <summary>A word changes only when the new one is better by more than this (nats).</summary>
    public double Margin { get; set; } = 1.0;
    /// <summary>Guesses kept at each step of the search: more finds more, and costs more time.</summary>
    public int Width { get; set; } = 64;
    /// <summary>Letters tried as a wrong or missing one at each place (the model's likeliest).</summary>
    public int Letters { get; set; } = 14;
    /// <summary>Candidate words scored again together with what follows.</summary>
    public int Keep { get; set; } = 24;
    /// <summary>Search only a word that reads at least this badly as typed (nats); 0: every word.</summary>
    public double Gate { get; set; }
    /// <summary>A search still running after this many milliseconds is given up and the word stays as typed, so a
    /// key never waits long; 0: no limit.</summary>
    public double BudgetMs { get; set; }

    /// <summary>Choose with the picker (learned from real typos, gaf/picker.py) instead of by score and <see cref="Margin"/>.</summary>
    public bool UsePicker { get; set; } = true;
    /// <summary>With the picker: how much surer of another word than of the typed one it must be.</summary>
    public double PickerMargin { get; set; } = 1.0;
    /// <summary>Added to the margin for a capitalised word in mid-sentence: probably a name.</summary>
    public double NameMargin { get; set; } = 2.0;
    /// <summary>Words that exist. A typed word that is not among them is probably a mistake, so with the picker
    /// <see cref="UnknownMargin"/> is enough to change it, and the picker counts which words are in the list
    /// (<see cref="PickerWeights.Words"/>). Null: <see cref="PickerMargin"/> for every word, and nothing counted.</summary>
    public WordList? Known { get; set; }
    /// <summary>With <see cref="Known"/>: the margin for a typed word that is not in it.</summary>
    public double UnknownMargin { get; set; } = 1.5;

    /// <summary>Words searched, words let through by <see cref="Gate"/> without one, and letters of GRU steps.</summary>
    public long Searched { get; private set; }
    public long Skipped { get; private set; }
    public long Steps { get; private set; }
    /// <summary>The most all the searches of one key may take together (see <see cref="NewKey"/>); 0: no limit.
    /// A key can need two: the word just typed and the one before it.</summary>
    public double KeyBudgetMs { get; set; }
    private long _keyDeadline = long.MaxValue;
    /// <summary>A key is being handled: the searches from here on share its time.</summary>
    public void NewKey() =>
        _keyDeadline = KeyBudgetMs > 0 ? Stopwatch.GetTimestamp() + (long)(KeyBudgetMs * Stopwatch.Frequency / 1000) : long.MaxValue;

    /// <summary>Words whose search ran past <see cref="BudgetMs"/> or the key's time.</summary>
    public long GaveUp { get; private set; }

    public TypoSearch(CharModel model)
    {
        _model = model;
    }

    private const string Lower = "αβγδεζηθικλμνξοπρσςτυφχψω";
    private const string Vowels = "αεηιουωΑΕΗΙΟΥΩ", Accented = "άέήίόύώΆΈΉΊΌΎΏ";

    private static char Bare(char c) { int i = Accented.IndexOf(c); return i < 0 ? c : Vowels[i]; }
    private static bool IsLetter(char c) => Lower.Contains(char.ToLowerInvariant(c)) || Accented.Contains(c) || c is 'ϊ' or 'ϋ' or 'ΐ' or 'ΰ';

    // Typed letters that sound the same as other ones: (typed, meant), both without accents.
    private static readonly (string Typed, string Meant)[] Sounds =
    {
        ("ο", "ω"), ("ω", "ο"), ("ι", "η"), ("η", "ι"), ("ι", "ει"), ("ει", "ι"), ("η", "ει"), ("ει", "η"), ("ι", "οι"), ("οι", "ι"),
        ("η", "οι"), ("οι", "η"), ("ει", "οι"), ("οι", "ει"), ("υ", "ι"), ("ι", "υ"), ("υ", "η"), ("η", "υ"), ("ε", "αι"), ("αι", "ε"),
    };

    // Neighbouring keys of the Greek keyboard.
    private static readonly Dictionary<char, string> Near = Neighbours();
    private static Dictionary<char, string> Neighbours()
    {
        string[] rows = { "ςερτυθιοπ", "ασδφγηξκλ", "ζχψωβνμ" };
        var near = new Dictionary<char, string>();
        for (int r = 0; r < rows.Length; r++)
            for (int i = 0; i < rows[r].Length; i++)
            {
                var set = new HashSet<char>();
                for (int o = r - 1; o <= r + 1; o++)
                    if (o >= 0 && o < rows.Length)
                        for (int k = Math.Max(0, i - 1); k < Math.Min(rows[o].Length, i + 2); k++) set.Add(rows[o][k]);
                set.Remove(rows[r][i]);
                near[rows[r][i]] = new string(set.ToArray());
            }
        return near;
    }

    /// <summary>The kinds of slip, in the order of <see cref="Candidate.Slips"/>, and what each costs (nats).</summary>
    private const int Accent = 0, Sound = 1, NearKey = 2, FarKey = 3, Missing = 4, MissingDouble = 5, Extra = 6, ExtraDouble = 7, Swap = 8;
    public const int Kinds = 9;
    private static readonly float[] Costs = { 2.0f, 3.5f, 4.5f, 6.5f, 4.5f, 3.5f, 4.5f, 3.5f, 4.0f };
    private static long One(int kind) => 1L << (4 * kind);   // the counts are packed, four bits a kind

    /// <summary>A word that may have been meant: the model's log-probability of the word itself and of what follows
    /// it after that word, and the slips that separate it from what was typed.</summary>
    public readonly record struct Candidate(string Word, double Lm, double After, long Slips)
    {
        public int Count(int kind) => (int)(Slips >> (4 * kind)) & 15;
        public double Cost { get { double c = 0; for (int k = 0; k < Kinds; k++) c += Count(k) * Costs[k]; return c; } }
    }

    /// <summary>Sees every searched word with its candidates (to collect what the picker learns from).</summary>
    public Action<string, string, IReadOnlyList<Candidate>>? Seen { get; set; }

    private sealed record Guess(double Lm, float Cost, long Slips, string Out, int J, bool Edited, string Pending, CharModel.State State);

    private readonly record struct Option(double Priority, int Parent, int Id, double Lm, float Cost, long Slips, char Letter,
                                          int J, bool Edited, string Pending);

    /// <summary>
    /// The word <paramref name="core"/> (Greek letters only) as it was probably meant, or itself.
    /// <paramref name="context"/> is the model's state just before it (not changed); <paramref name="tail"/> is what
    /// follows it: punctuation and, if known, the next words.
    /// </summary>
    public string Fix(CharModel.State context, string core, string tail, double extraMargin = 0)
    {
        if (core.Length < 2 || !core.All(IsLetter)) return core;
        if (tail.Length == 0) tail = " ";
        if (Gate > 0 && -_model.LogProb(context, core + tail[..1]) < Gate) { Skipped++; return core; }
        Searched++;
        long deadline = Math.Min(_keyDeadline,
            BudgetMs > 0 ? Stopwatch.GetTimestamp() + (long)(BudgetMs * Stopwatch.Frequency / 1000) : long.MaxValue);
        var done = Words(context, core, deadline);
        if (done == null) { GaveUp++; return core; }
        if (!done.ContainsKey(core))
        {
            CharModel.State st = context.Clone();
            done[core] = (_model.LogProbAndRead(st, core), 0f, 0L, st);
            Steps += core.Length;
        }
        var top = done.OrderByDescending(d => d.Value.Lm - d.Value.Cost).Take(Keep).Select(d => d.Key).ToList();
        if (!top.Contains(core)) top[^1] = core;
        var (after, _) = _model.ReadMany(top.Select(c => done[c].State).ToList(), top.Select(_ => tail).ToList());
        Steps += top.Count * tail.Length;
        var candidates = top.Select((c, i) => new Candidate(c, done[c].Lm, after[i], done[c].Slips)).ToList();
        Seen?.Invoke(core, tail, candidates);
        if (UsePicker) return Pick(core, tail, candidates, MarginFor(core) + extraMargin);
        string best = core;
        double bestScore = double.NegativeInfinity, typedScore = 0;
        foreach (Candidate c in candidates)
        {
            double score = c.Lm + c.After - c.Cost;
            if (score > bestScore) { bestScore = score; best = c.Word; }
            if (c.Word == core) typedScore = score;
        }
        return bestScore - typedScore > Margin + extraMargin ? best : core;
    }

    /// <summary>How much surer of another word than of <paramref name="core"/>, as typed, the picker must be.</summary>
    public double MarginFor(string core) => Known?.Contains(core) == false ? UnknownMargin : PickerMargin;

    /// <summary>The picker's choice: a tiny network over a few numbers per candidate (the same numbers, in the same
    /// order, as gaf/picker.py's features).</summary>
    private string Pick(string core, string tail, List<Candidate> cands, double margin)
    {
        Candidate typed = cands.First(c => c.Word == core);
        int top = 0;
        for (int i = 1; i < cands.Count; i++)
            if (cands[i].Lm + cands[i].After - cands[i].Cost > cands[top].Lm + cands[top].After - cands[top].Cost) top = i;
        double surprise = -typed.Lm / core.Length / 3, nextWord = tail.Any(char.IsLetter) ? 1 : 0;
        static float Clip(double v) => (float)(Math.Clamp(v, -40, 40) / 5);
        Span<float> x = stackalloc float[PickerWeights.Inputs];
        float typedListed = Known?.Contains(core) == true ? 1 : 0;
        string best = core;
        float bestScore = float.NegativeInfinity, typedScore = 0;
        for (int i = 0; i < cands.Count; i++)
        {
            Candidate c = cands[i];
            double other = c.Word != core ? 1 : 0;
            int k = 0;
            x[k++] = Clip(c.Lm + c.After - typed.Lm - typed.After);
            x[k++] = Clip(c.Lm - typed.Lm);
            x[k++] = Clip(c.After - typed.After);
            for (int s = 0; s < Kinds; s++) x[k++] = c.Count(s);
            x[k++] = (float)(1 - other);
            x[k++] = (float)(other * surprise);
            x[k++] = (float)(other * Math.Min(core.Length, 12) / 10);
            x[k++] = (float)(other * (char.IsUpper(core[0]) ? 1 : 0));
            x[k++] = (float)(other * nextWord);
            x[k++] = i == top ? 1 : 0;
            x[k++] = (float)(c.Cost / 5);
            float score = 0;
            for (int n = 0; n < k; n++) score += PickerWeights.Line[n] * x[n];
            if (Known != null)   // the word list's numbers, in the order of gaf/picker.py's word_numbers
            {
                float listed = Known.Contains(c.Word) ? 1 : 0, unlisted = (float)other * (1 - typedListed);
                ReadOnlySpan<float> words = [listed, unlisted, unlisted * listed];
                for (int n = 0; n < words.Length; n++) score += PickerWeights.Words[n] * words[n];
            }
            for (int h = 0; h < PickerWeights.Hidden; h++)
            {
                float a = PickerWeights.ABias[h];
                for (int n = 0; n < k; n++) a += PickerWeights.A[h * k + n] * x[n];
                score += PickerWeights.B[h] * MathF.Tanh(a);
            }
            if (score > bestScore) { bestScore = score; best = c.Word; }
            if (c.Word == core) typedScore = score;
        }
        return bestScore - typedScore > margin ? best : core;
    }

    /// <summary>The words one slip from <paramref name="w"/> that the model finds likeliest, each with the model's
    /// log-probability, the cost and counts of the slips, and the state after the word.</summary>
    private Dictionary<string, (double Lm, float Cost, long Slips, CharModel.State State)>? Words(CharModel.State context, string w, long deadline)
    {
        int n = w.Length, V = _model.VocabSize;
        var done = new Dictionary<string, (double Lm, float Cost, long Slips, CharModel.State State)>();
        var guesses = new List<Guess> { new(0, 0, 0L, "", 0, false, "", context) };
        var letters = new List<(char C, int Id)>();
        foreach (char c in Lower + Lower.ToUpperInvariant() + Accented)
            if (_model.Id(c) != CharModel.Unknown && !letters.Any(l => l.C == c)) letters.Add((c, _model.Id(c)));
        string bare = new string(w.Select(Bare).ToArray()).ToLowerInvariant();

        for (int it = 0; it < n + 3 && guesses.Count > 0; it++)
        {
            if (Stopwatch.GetTimestamp() > deadline) return null;
            float[] logp = new float[guesses.Count * V];
            _model.LogSoftmaxBatch(guesses.Select(g => g.State).ToList(), logp);
            var options = new List<Option>();
            for (int h = 0; h < guesses.Count; h++)
            {
                Guess g = guesses[h];
                int row = h * V;

                // One more letter for this guess: c, or (when c is a vowel) with or without the accent.
                void Emit(char c, float cost, long slips, int j, bool edited, string pending, char typed = '\0')
                {
                    char b = Bare(c);
                    int v = Vowels.IndexOf(b);
                    for (int k = 0; k < (v < 0 ? 1 : 2); k++)
                    {
                        char x = v < 0 ? c : k == 0 ? b : Accented[v];
                        bool accent = typed != '\0' && x != typed && (Bare(x) == Bare(typed) || Accented.Contains(x));
                        long counts = accent ? slips + One(Accent) : slips;
                        int id = _model.Id(x);
                        if ((counts & 15) > 2 || id == CharModel.Unknown) continue;
                        double lm = g.Lm + logp[row + id];
                        float total = accent ? cost + Costs[Accent] : cost;
                        options.Add(new Option(lm - total, h, id, lm, total, counts, x, j, edited, pending));
                    }
                }

                if (g.Pending.Length > 0) { Emit(g.Pending[0], g.Cost, g.Slips, g.J, g.Edited, g.Pending[1..]); continue; }

                // From here, or (once) with the typed letter at J taken as extra.
                for (int drop = 0; drop < 2; drop++)
                {
                    int j = g.J;
                    float cost = g.Cost;
                    long slips = g.Slips;
                    bool edited = g.Edited;
                    if (drop == 1)
                    {
                        if (g.Edited || g.J >= n) break;
                        int kind = (j > 0 && w[j] == w[j - 1]) || (j + 1 < n && w[j] == w[j + 1]) ? ExtraDouble : Extra;
                        cost += Costs[kind];
                        slips += One(kind);
                        j++;
                        edited = true;
                    }
                    if (j == n)
                    {
                        if (!done.TryGetValue(g.Out, out var had) || had.Lm - had.Cost < g.Lm - cost)
                            done[g.Out] = (g.Lm, cost, slips, g.State);
                    }
                    else Emit(w[j], cost, slips, j + 1, edited, "", w[j]);
                    if (edited) continue;

                    void Slip(int kind, char c, int next, string pending = "") => Emit(c, cost + Costs[kind], slips + One(kind), next, true, pending);

                    int tried = 0;
                    foreach (var (c, _) in letters.OrderByDescending(l => logp[row + l.Id]))
                    {
                        if (tried++ == Letters) break;
                        char b = Bare(c);
                        if (j < n && Bare(w[j]) != b)
                        {
                            bool near = Near.TryGetValue(char.ToLowerInvariant(Bare(w[j])), out string? keys) && keys.Contains(char.ToLowerInvariant(b));
                            Slip(near ? NearKey : FarKey, b, j + 1);
                        }
                        bool doubled = (g.Out.Length > 0 && Bare(g.Out[^1]) == b) || (j < n && Bare(w[j]) == b);
                        Slip(doubled ? MissingDouble : Missing, b, j);
                    }
                    if (j + 1 < n && Bare(w[j]) != Bare(w[j + 1])) Slip(Swap, w[j + 1], j + 2, w[j].ToString());
                    foreach (var (typed, meant) in Sounds)
                        if (j < n && bare.AsSpan(j).StartsWith(typed))
                        {
                            char first = char.IsUpper(w[j]) ? char.ToUpperInvariant(meant[0]) : meant[0];
                            Slip(Sound, first, j + typed.Length, meant[1..]);
                        }
                }
            }
            if (options.Count == 0) break;

            options.Sort((a, b) => b.Priority.CompareTo(a.Priority));
            var kept = new List<Option>(Width);
            var seen = new HashSet<(string, int, bool, string)>();
            var states = new List<CharModel.State>(Width);
            var next = new List<Guess>(Width);
            foreach (Option o in options)
            {
                string text = guesses[o.Parent].Out + o.Letter;
                if (!seen.Add((text, o.J, o.Edited, o.Pending))) continue;
                CharModel.State state = guesses[o.Parent].State.Clone();
                states.Add(state);
                kept.Add(o);
                next.Add(new Guess(o.Lm, o.Cost, o.Slips, text, o.J, o.Edited, o.Pending, state));
                if (kept.Count == Width) break;
            }
            _model.AdvanceBatch(states, kept.Select(o => o.Id).ToList());
            Steps += states.Count;
            guesses = next;
        }
        return done;
    }
}
