using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>
/// Epsilon 1 Spellcheck (gaf/spellnet.py): reads a piece of Greek text in both directions and says, for every
/// character, what it should be: kept, deleted, or another vowel (with or without an accent, or ει/οι/αι).
/// So it fixes accents and the vowels that sound the same, and never invents other letters.
/// </summary>
public sealed class SpellModel
{
    private readonly int _hidden, _layers, _vocabSize, _labelCount;
    private readonly Dictionary<char, int> _index = new();
    private readonly string[] _labels;
    // Per direction (0 forward, 1 backward): layer 0's input projection per character, W_ih · emb[c] + b_ih.
    private readonly float[][] _inputTable = new float[2][];
    private readonly float[][][] _wih, _whh, _bih, _bhh;   // [direction][layer]
    private readonly float[] _wout, _bout;

    public const int Keep = 0, Delete = 1;
    public int Hidden => _hidden;
    public int Layers => _layers;
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>Use two CPU cores (one per reading direction) when the computer has them.</summary>
    public bool TwoCores { get; set; } = Environment.ProcessorCount >= 2;

    private SpellModel(JsonElement config, string[] vocab, Dictionary<string, float[]> t)
    {
        _hidden = config.GetProperty("hidden").GetInt32();
        _layers = config.GetProperty("layers").GetInt32();
        int emb = config.GetProperty("emb").GetInt32();
        _labels = config.GetProperty("label_names").EnumerateArray().Select(v => v.GetString()!).ToArray();
        _labelCount = _labels.Length;
        _vocabSize = vocab.Length;
        for (int i = 0; i < vocab.Length; i++) if (vocab[i].Length == 1) _index[vocab[i][0]] = i;
        int H = _hidden, g = 3 * H;
        float[] embed = t["emb.weight"];   // (vocab + 1 pad row, emb)
        _wih = new float[2][][]; _whh = new float[2][][]; _bih = new float[2][][]; _bhh = new float[2][][];
        for (int d = 0; d < 2; d++)
        {
            string sfx = d == 0 ? "" : "_reverse";
            _wih[d] = new float[_layers][]; _whh[d] = new float[_layers][]; _bih[d] = new float[_layers][]; _bhh[d] = new float[_layers][];
            for (int l = 0; l < _layers; l++)
            {
                _wih[d][l] = t[$"rnn.weight_ih_l{l}{sfx}"]; _whh[d][l] = t[$"rnn.weight_hh_l{l}{sfx}"];
                _bih[d][l] = t[$"rnn.bias_ih_l{l}{sfx}"]; _bhh[d][l] = t[$"rnn.bias_hh_l{l}{sfx}"];
            }
            float[] wih0 = _wih[d][0], bih0 = _bih[d][0];
            float[] table = new float[_vocabSize * g];
            for (int c = 0; c < _vocabSize; c++)
            {
                ReadOnlySpan<float> e = embed.AsSpan(c * emb, emb);
                for (int r = 0; r < g; r++) table[c * g + r] = TensorPrimitives.Dot(wih0.AsSpan(r * emb, emb), e) + bih0[r];
            }
            _inputTable[d] = table;
        }

        _wout = t["out.weight"]; _bout = t["out.bias"];
    }

    /// <summary>True if the file is a spellcheck model (its header says "kind": "spell").</summary>
    public static bool IsSpellModel(string path)
    {
        try
        {
            using Stream s = File.OpenRead(path);
            using BinaryReader r = new BinaryReader(s);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GAFM" || r.ReadInt32() != 1) return false;
            using JsonDocument header = JsonDocument.Parse(r.ReadBytes(r.ReadInt32()));
            return header.RootElement.GetProperty("config").TryGetProperty("kind", out JsonElement k) && k.GetString() == "spell";
        }
        catch (Exception) { return false; }
    }

    public static SpellModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    public static SpellModel Load(Stream stream)
    {
        using BinaryReader r = new BinaryReader(stream);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GAFM") throw new InvalidDataException("not a Greek AI Flow model");
        int version = r.ReadInt32();
        if (version != 1) throw new InvalidDataException($"model format {version} not supported");
        using JsonDocument header = JsonDocument.Parse(r.ReadBytes(r.ReadInt32()));
        JsonElement config = header.RootElement.GetProperty("config");
        if (!config.TryGetProperty("kind", out JsonElement kind) || kind.GetString() != "spell")
            throw new InvalidDataException("not a spellcheck model");
        string[] vocab = header.RootElement.GetProperty("vocab").EnumerateArray().Select(v => v.GetString()!).ToArray();
        var tensors = new Dictionary<string, float[]>();
        foreach (JsonElement t in header.RootElement.GetProperty("tensors").EnumerateArray())
        {
            int n = t.GetProperty("shape").EnumerateArray().Aggregate(1, (a, d) => a * d.GetInt32());
            float[] data = new float[n];
            byte[] bytes = r.ReadBytes(n * 4);
            Buffer.BlockCopy(bytes, 0, data, 0, bytes.Length);
            tensors[t.GetProperty("name").GetString()!] = data;
        }
        return new SpellModel(config.Clone(), vocab, tensors);
    }

    private int Id(char c) => _index.TryGetValue(c, out int i) ? i : 0;

    // The last text read and its probabilities: when a word ends, the same text answers for the word before it
    // (judged now that it has a word after it) and for the word just typed (its accent, with nothing after it).
    private string? _lastText;
    private float[][]? _lastProbs;

    /// <summary>Times the model actually ran (a repeated text is answered from memory).</summary>
    public int Runs { get; private set; }

    /// <summary>Label probabilities for the characters text[from..to), one row of <see cref="Labels"/> each.</summary>
    public float[][] Probabilities(string text, int from, int to)
    {
        if (text != _lastText)
        {
            _lastProbs = Run(text);
            _lastText = text;
        }
        return _lastProbs![from..to];
    }

    private float[][] Run(string text)
    {
        Runs++;
        int T = text.Length, H = _hidden, g = 3 * H;
        int[] ids = new int[T];
        for (int i = 0; i < T; i++) ids[i] = Id(text[i]);
        // Each layer's output: forward and backward hidden vectors side by side, 2H per character.
        float[] x = Array.Empty<float>();
        for (int l = 0; l < _layers; l++)
        {
            float[] y = new float[T * 2 * H];
            float[] input = x;
            int layer = l;
            if (TwoCores && T >= 8) Parallel.Invoke(() => Direction(0, layer, ids, input, y), () => Direction(1, layer, ids, input, y));
            else { Direction(0, layer, ids, input, y); Direction(1, layer, ids, input, y); }
            x = y;
        }
        var result = new float[T][];
        for (int t = 0; t < T; t++)
        {
            float[] row = new float[_labelCount];
            ReadOnlySpan<float> h = x.AsSpan(t * 2 * H, 2 * H);
            for (int k = 0; k < _labelCount; k++) row[k] = TensorPrimitives.Dot(_wout.AsSpan(k * 2 * H, 2 * H), h) + _bout[k];
            TensorPrimitives.SoftMax(row, row);
            result[t] = row;
        }
        return result;
    }

    /// <summary>One direction of one layer over the whole text, into its half of y (PyTorch's GRU equations).</summary>
    private void Direction(int d, int l, int[] ids, float[] input, float[] y)
    {
        int T = ids.Length, H = _hidden, g = 3 * H, inSize = 2 * H;
        float[] gx = new float[T * g];
        if (l == 0)
            for (int t = 0; t < T; t++) Array.Copy(_inputTable[d], ids[t] * g, gx, t * g, g);
        else
        {
            float[] wih = _wih[d][l], bih = _bih[d][l];
            MatMat(wih, input, T, inSize, bih, gx, g);
        }
        float[] whh = _whh[d][l], bhh = _bhh[d][l];
        float[] h = new float[H], gh = new float[g];
        for (int step = 0; step < T; step++)
        {
            int t = d == 0 ? step : T - 1 - step;
            MatVec(whh, h, bhh, gh);
            int o = t * g;
            for (int i = 0; i < H; i++)
            {
                float rg = Sigmoid(gx[o + i] + gh[i]);
                float zg = Sigmoid(gx[o + H + i] + gh[H + i]);
                float ng = MathF.Tanh(gx[o + 2 * H + i] + rg * gh[2 * H + i]);
                h[i] = (1 - zg) * ng + zg * h[i];
            }
            h.CopyTo(y, t * 2 * H + d * H);
        }
    }

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));

    /// <summary>
    /// y = W·v + b for a row-major W (rows × v.Length), four rows at a time so each piece of v is loaded once
    /// for four rows (the hot loop of the model: about 4 million multiply-adds a letter for 384×2).
    /// </summary>
    /// <summary>
    /// For every letter t: y[t] = W·x[t] + b. Four weight rows at a time, used for all letters before the next
    /// four are loaded, so the 3.5 MB of weights are read from memory once, not once per letter.
    /// </summary>
    private static void MatMat(float[] w, float[] x, int T, int cols, float[] b, float[] y, int rows)
    {
        ReadOnlySpan<float> ws = w, xs = x;
        int r = 0;
        for (; r + 4 <= rows; r += 4)
        {
            ReadOnlySpan<float> w0 = ws.Slice(r * cols, cols), w1 = ws.Slice((r + 1) * cols, cols),
                                w2 = ws.Slice((r + 2) * cols, cols), w3 = ws.Slice((r + 3) * cols, cols);
            for (int t = 0; t < T; t++)
            {
                ReadOnlySpan<float> xt = xs.Slice(t * cols, cols);
                int o = t * rows + r;
                y[o] = TensorPrimitives.Dot(w0, xt) + b[r];
                y[o + 1] = TensorPrimitives.Dot(w1, xt) + b[r + 1];
                y[o + 2] = TensorPrimitives.Dot(w2, xt) + b[r + 2];
                y[o + 3] = TensorPrimitives.Dot(w3, xt) + b[r + 3];
            }
        }
        for (; r < rows; r++)
            for (int t = 0; t < T; t++) y[t * rows + r] = TensorPrimitives.Dot(ws.Slice(r * cols, cols), xs.Slice(t * cols, cols)) + b[r];
    }

    /// <summary>y = W·v + b for a row-major W (rows × v.Length).</summary>
    private static void MatVec(float[] w, ReadOnlySpan<float> v, float[] b, Span<float> y)
    {
        ReadOnlySpan<float> ws = w;
        int cols = v.Length;
        for (int r = 0; r < y.Length; r++) y[r] = TensorPrimitives.Dot(ws.Slice(r * cols, cols), v) + b[r];
    }

    /// <summary>
    /// The word text[start..end) as the model would write it. <paramref name="fix"/> is what to show: the
    /// model's version if it is sure enough of every change and the rules allow it, else the word as typed.
    /// <paramref name="guess"/> is the model's version whatever its certainty (the rules still apply).
    /// </summary>
    public (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure)
    {
        string word = text[start..end];
        float[][] p = Probabilities(text, start, end);
        var sb = new StringBuilder(word.Length + 2);
        double least = 1.0;
        bool changes = false;
        for (int i = 0; i < word.Length; i++)
        {
            int best = 0;
            for (int k = 1; k < _labelCount; k++) if (p[i][k] > p[i][best]) best = k;
            if (best == Keep) { sb.Append(word[i]); continue; }
            changes = true;
            least = Math.Min(least, p[i][best]);
            if (best != Delete) sb.Append(_labels[best]);
        }
        if (!changes) return (word, word);
        string guess = sb.ToString();
        if (!SpellRules.Allowed(text, start, end, guess)) return (word, word);
        if (SpellRules.NameLike(text, start) && !SpellRules.AddsAccentOnly(word, guess)) sure = Math.Max(sure, nameSure);
        return (least >= sure ? guess : word, guess);
    }
}

/// <summary>The rules on top of the spellcheck model; same as fix_span in gaf/spellnet.py.</summary>
public static class SpellRules
{
    private static readonly Dictionary<char, char> Plain = new()
    {
        ['ά'] = 'α', ['έ'] = 'ε', ['ή'] = 'η', ['ί'] = 'ι', ['ό'] = 'ο', ['ύ'] = 'υ', ['ώ'] = 'ω', ['ΐ'] = 'ϊ', ['ΰ'] = 'ϋ',
        ['Ά'] = 'Α', ['Έ'] = 'Ε', ['Ή'] = 'Η', ['Ί'] = 'Ι', ['Ό'] = 'Ο', ['Ύ'] = 'Υ', ['Ώ'] = 'Ω',
    };
    private const string Vowels = "αεηιουωΑΕΗΙΟΥΩϊϋάέήίόύώΆΈΉΊΌΎΏΐΰ";
    private static readonly string[] Digraphs = { "ει", "οι", "υι", "αι", "ου", "αυ", "ευ" };

    /// <summary>One-syllable words (the ι joins the next vowel): correct with no accent, so never given one.</summary>
    public static readonly HashSet<string> NoAccentNeeded = new()
    {
        "μια", "μιας", "δυο", "για", "πια", "πιο", "γεια", "τια",
        "ποιος", "ποια", "ποιο", "ποιου", "ποιον", "ποιοι", "ποιες", "ποιων", "ποιους",
        "γιος", "γιου", "γιο", "γιοι", "γιων", "γιους", "πιω", "πιεις", "πιει", "πιουν",
    };

    public static string Strip(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) sb.Append(Plain.TryGetValue(c, out char p) ? p : c);
        return sb.ToString();
    }

    public static bool IsGreek(char c) => c is >= 'Ͱ' and <= 'Ͽ' or >= 'ἀ' and <= '῿';

    /// <summary>A word the model may touch: Greek letters only, not all capitals.</summary>
    public static bool Touchable(string word) =>
        word.Length > 0 && word.All(c => IsGreek(c) && char.IsLetter(c)) && word.Any(char.IsLower);

    public static int Syllables(string word)
    {
        string low = Strip(word.ToLowerInvariant());
        int n = 0, i = 0;
        while (i < low.Length)
        {
            if (i + 1 < low.Length && Digraphs.Contains(low.Substring(i, 2))) { n++; i += 2; }
            else { if (Vowels.Contains(low[i])) n++; i++; }
        }
        return n;
    }

    /// <summary>The fix only adds an accent to a word typed with none.</summary>
    public static bool AddsAccentOnly(string word, string fix) => Strip(word) == word && Strip(fix) == word && fix != word;

    /// <summary>A capitalised word in mid-sentence: probably a name.</summary>
    public static bool NameLike(string text, int start)
    {
        if (!char.IsUpper(text[start])) return false;
        string before = text[..start].TrimEnd();
        return before.Length > 0 && before[^1] is not ('.' or '!' or '?' or ';' or '·' or '\n');
    }

    /// <summary>The word lost its first letter ('κουσε for άκουσε): its accent went with it, so it gets no fix.</summary>
    public static bool Elided(string text, int start) =>
        start > 0 && text[start - 1] is '\'' or '’' && (start == 1 || !char.IsLetter(text[start - 2]));

    /// <summary>False when a rule forbids the fix: abbreviations, accents on one-syllable words, two accents.</summary>
    public static bool Allowed(string text, int start, int end, string fix)
    {
        string word = text[start..end];
        char last = char.ToLowerInvariant(word[^1]);
        if (end < text.Length && text[end] == '.' && !Vowels.Contains(last) && last is not ('ς' or 'ν')) return false;
        if (NoAccentNeeded.Contains(word.ToLowerInvariant()) && Strip(fix) == word) return false;
        if (Elided(text, start)) return false;
        int accents = 0;
        foreach (char c in fix) if (c != 'ϊ' && c != 'ϋ' && Plain.ContainsKey(c)) accents++;
        return accents <= 1;
    }
}
