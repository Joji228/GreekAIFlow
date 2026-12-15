using System.Text;

namespace GreekAIFlow;

public sealed record GreeklishSettings
{
    /// <summary>Readings kept at each point of the word.</summary>
    public int Beam { get; init; } = 12;
    /// <summary>A word stays as typed (English, a name) if it scores this many nats better than the best Greek.</summary>
    public double KeepMargin { get; init; } = 2.0;
    public int ContextChars { get; init; } = 200;
}

/// <summary>
/// Greeklish to Greek, one word at a time: a beam search over what each Latin letter or pair can stand for
/// (i → ι η υ ει οι, th → θ...), with at most one accent, scored by the model in the context of the text before.
/// Same decisions as gaf/engine.py's GreeklishEngine.
/// </summary>
public sealed class GreeklishEngine(CharModel model, GreeklishSettings? settings = null)
{
    public GreeklishSettings Settings { get; set; } = settings ?? new GreeklishSettings();

    private static readonly Dictionary<string, (string Greek, double Cost)[]> Multi = new()
    {
        ["th"] = [("θ", 0)], ["ch"] = [("χ", 0)], ["kh"] = [("χ", 0)], ["ps"] = [("ψ", 0), ("πσ", 2)], ["ks"] = [("ξ", 0), ("κσ", 2)],
        ["ou"] = [("ου", 0)], ["oy"] = [("ου", 0), ("οι", 1)], ["ei"] = [("ει", 0), ("ι", 2)], ["oi"] = [("οι", 0)], ["ai"] = [("αι", 0)],
        ["au"] = [("αυ", 0), ("αου", 2)], ["av"] = [("αυ", 0), ("αβ", 0.5)], ["af"] = [("αυ", 0.5), ("αφ", 0)],
        ["eu"] = [("ευ", 0), ("εου", 2)], ["ev"] = [("ευ", 0), ("εβ", 0.5)], ["ef"] = [("ευ", 0.5), ("εφ", 0)],
        ["mp"] = [("μπ", 0)], ["nt"] = [("ντ", 0)], ["gk"] = [("γκ", 0)], ["gg"] = [("γγ", 0), ("γκ", 1)], ["ng"] = [("γγ", 0.5), ("νγ", 0.5)],
        ["ts"] = [("τσ", 0)], ["tz"] = [("τζ", 0)],
    };
    private static readonly Dictionary<char, (string Greek, double Cost)[]> Single = new()
    {
        ['a'] = [("α", 0)], ['b'] = [("β", 0), ("μπ", 0.5)], ['c'] = [("ψ", 1), ("κ", 1), ("σ", 1.5)], ['d'] = [("δ", 0), ("ντ", 0.5)],
        ['e'] = [("ε", 0), ("αι", 0.5), ("η", 2)], ['f'] = [("φ", 0)], ['g'] = [("γ", 0), ("γκ", 1)], ['h'] = [("η", 0), ("χ", 0.5)],
        ['i'] = [("ι", 0), ("η", 0), ("υ", 0), ("ει", 0), ("οι", 0)], ['j'] = [("ξ", 0.5), ("τζ", 1)], ['k'] = [("κ", 0)], ['l'] = [("λ", 0)],
        ['m'] = [("μ", 0)], ['n'] = [("ν", 0)], ['o'] = [("ο", 0), ("ω", 0)], ['p'] = [("π", 0)], ['q'] = [("ς", 2), ("κ", 2)], ['r'] = [("ρ", 0)],
        ['s'] = [("σ", 0)], ['t'] = [("τ", 0)], ['u'] = [("υ", 0), ("ου", 0), ("θ", 1)], ['v'] = [("β", 0), ("ω", 1), ("υ", 1)],
        ['w'] = [("ω", 0), ("ς", 0.5)], ['x'] = [("χ", 0), ("ξ", 0)], ['y'] = [("υ", 0), ("ι", 0.5), ("η", 1)], ['z'] = [("ζ", 0)],
        ['8'] = [("θ", 0)], ['9'] = [("θ", 0.5)], ['3'] = [("ξ", 0.5)], ['4'] = [("ψ", 0.5)], ['0'] = [("ο", 1.5)],
    };
    private static readonly Dictionary<char, char> Accent = new()
        { ['α'] = 'ά', ['ε'] = 'έ', ['η'] = 'ή', ['ι'] = 'ί', ['ο'] = 'ό', ['υ'] = 'ύ', ['ω'] = 'ώ' };
    private static readonly Dictionary<char, char> Dialytika = new() { ['ι'] = 'ϊ', ['υ'] = 'ϋ' };

    private sealed record Hyp(double Score, string Text, bool Accented, CharModel.State State);

    private static List<(int Consumed, string Greek, double Cost)> Options(string word, int pos)
    {
        var res = new List<(int, string, double)>();
        string low = word.ToLowerInvariant();
        if (pos + 2 <= low.Length && Multi.TryGetValue(low.Substring(pos, 2), out var two))
            foreach (var (g, c) in two) res.Add((2, g, c));
        if (Single.TryGetValue(low[pos], out var one))
            foreach (var (g, c) in one) res.Add((1, g, c));
        if (res.Count == 0) res.Add((1, word[pos].ToString(), 0));   // digits, hyphens...: as typed
        return res;
    }

    /// <summary>The reading with one accent on its last vowel (ου → ού), and dialytika variants (αϊ).</summary>
    private static List<string> Accented(string greek)
    {
        var res = new List<string>();
        for (int i = greek.Length - 1; i >= 0; i--)
            if (Accent.TryGetValue(greek[i], out char a)) { res.Add(greek[..i] + a + greek[(i + 1)..]); break; }
        if (greek.Length == 2 && "αεο".Contains(greek[0]) && Dialytika.TryGetValue(greek[1], out char d))
        {
            res.Add(greek[0].ToString() + d);
            res.Add(Accent[greek[0]].ToString() + greek[1]);
        }
        return res;
    }

    /// <summary>Python's str.isupper: has a cased letter, and every cased letter is upper case.</summary>
    private static bool IsUpper(string s) => s.Any(char.IsUpper) && !s.Any(char.IsLower);

    private static string ApplyCase(string latinPiece, string greek)
    {
        if (latinPiece.Length > 0 && char.IsUpper(latinPiece[0]))
            return latinPiece.Length > 1 && IsUpper(latinPiece) ? greek.ToUpperInvariant() : char.ToUpperInvariant(greek[0]) + greek[1..];
        return greek;
    }

    /// <summary>The Greek for one Greeklish word, or the word itself if it reads better as typed.</summary>
    /// <param name="context">The text before the word.</param>
    /// <param name="after">What follows the word (a space, punctuation).</param>
    public string Convert(string context, string word, string after = " ")
    {
        if (!word.Any(char.IsLetter)) return word;
        CharModel.State start = model.Start();
        model.Read(start, context.Length > Settings.ContextChars ? context[^Settings.ContextChars..] : context);
        var beams = new Dictionary<int, List<Hyp>> { [0] = [new Hyp(0, "", false, start)] };
        int n = word.Length;
        bool allCaps = IsUpper(word) && word.Length > 1;
        for (int pos = 0; pos < n; pos++)
        {
            if (!beams.Remove(pos, out var hyps) || hyps.Count == 0) continue;
            var ext = new List<(double Score, string Text, string G, bool A, CharModel.State Parent, int Next)>();
            foreach (Hyp h in hyps)
                foreach (var (consumed, greek, cost) in Options(word, pos))
                {
                    if (pos + consumed > n) continue;
                    string piece = word.Substring(pos, consumed);
                    bool end = pos + consumed == n;
                    var variants = new List<(string, bool)> { (greek, h.Accented) };
                    if (!h.Accented) variants.AddRange(Accented(greek).Select(g => (g, true)));
                    foreach (var (g0, a) in variants)
                    {
                        string g = g0;
                        if (end && g.EndsWith('σ')) g = g[..^1] + "ς";
                        g = allCaps ? g.ToUpperInvariant() : pos == 0 || (piece.Length > 0 && char.IsUpper(piece[0])) ? ApplyCase(piece, g) : g;
                        ext.Add((h.Score - cost, h.Text, g, a, h.State, pos + consumed));
                    }
                }
            var (lp, states) = model.ReadMany(ext.Select(e => e.Parent).ToList(), ext.Select(e => e.G).ToList());
            for (int i = 0; i < ext.Count; i++)
            {
                var e = ext[i];
                if (!beams.TryGetValue(e.Next, out var list)) beams[e.Next] = list = new List<Hyp>();
                list.Add(new Hyp(e.Score + lp[i], e.Text + e.G, e.A, states[i]));
            }
            foreach (int p in beams.Keys.ToList())
                beams[p] = beams[p].OrderByDescending(h => h.Score).Take(Settings.Beam).ToList();   // stable, as Python's sort
        }
        if (!beams.TryGetValue(n, out var finals) || finals.Count == 0) return word;
        string tail = string.IsNullOrEmpty(after) ? " " : after;
        var (tailLp, _) = model.ReadMany(finals.Select(f => f.State).ToList(), finals.Select(_ => tail).ToList());
        double bestScore = double.NegativeInfinity;
        string best = word;
        for (int i = 0; i < finals.Count; i++)
        {
            double sc = finals[i].Score + tailLp[i];
            // Python's max over (score, text): on a tie, the larger text wins.
            if (sc > bestScore || (sc == bestScore && string.CompareOrdinal(finals[i].Text, best) > 0)) { bestScore = sc; best = finals[i].Text; }
        }
        double keep = model.LogProb(start, word + tail);
        return keep - bestScore > Settings.KeepMargin ? word : best;
    }
}
