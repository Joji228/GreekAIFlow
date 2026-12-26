using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>What the engine asks of a spelling model: a word as it should be written (see <see cref="SpellModel.Judge"/>).</summary>
public interface ISpeller
{
    (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure);

    /// <summary>The model can add and remove any letter, so it can fix typos.</summary>
    bool Edits => false;
}

/// <summary>
/// Epsilon 1 Spellcheck (gaf/spellnet.py): reads a piece of Greek text in both directions and says, for every
/// character, what it should be: kept, deleted, or another vowel (with or without an accent, or ει/οι/αι).
/// So it fixes accents and the vowels that sound the same, and never invents other letters.
/// </summary>
public sealed class SpellModel : ISpeller
{
    private readonly int _hidden, _layers, _vocabSize, _labelCount;
    private readonly Dictionary<char, int> _index = new();
    private readonly string[] _labels;
    // Per direction (0 forward, 1 backward): layer 0's input projection per character, W_ih · emb[c] + b_ih.
    private readonly float[][] _inputTable = new float[2][];
    private readonly Matrix?[][] _wih;                     // [direction][layer]; layer 0's is folded into _inputTable
    private readonly Matrix[][] _whh;
    private readonly float[][][] _bih, _bhh;
    private readonly Matrix _wout;                          // the labels; with edit heads, "keep, delete, replace by X"
    private readonly float[] _bout;
    // A spellcheck with edit heads (CC2 Spellcheck) also says, for every character, what to add after it, so it can
    // fix typos: missing, extra and wrong letters. Null for Epsilon 1 Spellcheck.
    private readonly Matrix? _wins;
    private readonly float[]? _bins;
    private readonly string[] _chars;

    /// <summary>True for a model that can add, remove and change any letter (CC2 Spellcheck).</summary>
    public bool Edits => _wins != null;

    /// <summary>For a model with edit heads: how sure it must be to only add a missing accent, when that should
    /// differ from changing letters. Null: the same as for any other fix.</summary>
    public double? AccentSure { get; set; }

    /// <summary>True when the weights are kept as 8-bit numbers (see <see cref="Matrix"/>).</summary>
    public bool Int8 => _wout.Int8;

    public const int Keep = 0, Delete = 1;
    public int Hidden => _hidden;
    public int Layers => _layers;
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>Use two CPU cores (one per reading direction) when the computer has them.</summary>
    public bool TwoCores { get; set; } = Environment.ProcessorCount >= 2;

    private SpellModel(JsonElement config, string[] vocab, Dictionary<string, float[]> t, bool int8)
    {
        _hidden = config.GetProperty("hidden").GetInt32();
        _layers = config.GetProperty("layers").GetInt32();
        int emb = config.GetProperty("emb").GetInt32();
        bool edits = config.TryGetProperty("edits", out JsonElement e2) && e2.GetBoolean();
        _chars = vocab;
        _labels = edits ? Array.Empty<string>() : config.GetProperty("label_names").EnumerateArray().Select(v => v.GetString()!).ToArray();
        _labelCount = edits ? 2 + vocab.Length : _labels.Length;
        _vocabSize = vocab.Length;
        for (int i = 0; i < vocab.Length; i++) if (vocab[i].Length == 1) _index[vocab[i][0]] = i;
        int H = _hidden, g = 3 * H;
        float[] embed = t["emb.weight"];   // (vocab + 1 pad row, emb)
        _wih = new Matrix?[2][]; _whh = new Matrix[2][]; _bih = new float[2][][]; _bhh = new float[2][][];
        for (int d = 0; d < 2; d++)
        {
            string sfx = d == 0 ? "" : "_reverse";
            _wih[d] = new Matrix?[_layers]; _whh[d] = new Matrix[_layers]; _bih[d] = new float[_layers][]; _bhh[d] = new float[_layers][];
            for (int l = 0; l < _layers; l++)
            {
                if (l > 0) _wih[d][l] = new Matrix(t[$"rnn.weight_ih_l{l}{sfx}"], g, 2 * H, int8);
                _whh[d][l] = new Matrix(t[$"rnn.weight_hh_l{l}{sfx}"], g, H, int8);
                _bih[d][l] = t[$"rnn.bias_ih_l{l}{sfx}"]; _bhh[d][l] = t[$"rnn.bias_hh_l{l}{sfx}"];
            }
            float[] wih0 = t[$"rnn.weight_ih_l0{sfx}"], bih0 = _bih[d][0];
            float[] table = new float[_vocabSize * g];
            for (int c = 0; c < _vocabSize; c++)
            {
                ReadOnlySpan<float> e = embed.AsSpan(c * emb, emb);
                for (int r = 0; r < g; r++) table[c * g + r] = TensorPrimitives.Dot(wih0.AsSpan(r * emb, emb), e) + bih0[r];
            }
            _inputTable[d] = table;
        }

        string head = edits ? "act" : "out";
        _wout = new Matrix(t[$"{head}.weight"], _labelCount, 2 * H, int8); _bout = t[$"{head}.bias"];
        if (edits) { _wins = new Matrix(t["ins.weight"], 1 + vocab.Length, 2 * H, int8); _bins = t["ins.bias"]; }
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

    /// <param name="int8">Keep the weights as 8-bit numbers: a quarter of the memory and faster (see <see cref="Matrix"/>).</param>
    public static SpellModel Load(string path, bool int8 = false)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream, int8);
    }

    public static SpellModel Load(Stream stream, bool int8 = false)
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
        return new SpellModel(config.Clone(), vocab, tensors, int8);
    }

    private int Id(char c) => _index.TryGetValue(c, out int i) ? i : 0;

    // The last text read and its probabilities: when a word ends, the same text answers for the word before it
    // (judged now that it has a word after it) and for the word just typed (its accent, with nothing after it).
    private string? _lastText;
    private float[][]? _lastProbs;

    /// <summary>Times the model actually ran (a repeated text is answered from memory).</summary>
    public int Runs { get; private set; }

    /// <summary>Label probabilities for the characters text[from..to), one row of <see cref="Labels"/> each; with edit
    /// heads, one row of 2 + characters (keep, delete, replace by each) followed by 1 + characters (add nothing,
    /// add each after it).</summary>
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
        short[] xq = Quantized(x);
        for (int t = 0; t < T; t++)
        {
            int adds = _wins == null ? 0 : 1 + _vocabSize;
            float[] row = new float[_labelCount + adds];
            ReadOnlySpan<float> h = x.AsSpan(t * 2 * H, 2 * H);
            ReadOnlySpan<short> hq = xq.Length == 0 ? default : xq.AsSpan(t * 2 * H, 2 * H);
            for (int k = 0; k < _labelCount; k++) row[k] = _wout.Dot(k, h, hq) + _bout[k];
            TensorPrimitives.SoftMax(row.AsSpan(0, _labelCount), row.AsSpan(0, _labelCount));
            if (_wins != null)
            {
                for (int k = 0; k < adds; k++) row[_labelCount + k] = _wins.Dot(k, h, hq) + _bins![k];
                TensorPrimitives.SoftMax(row.AsSpan(_labelCount), row.AsSpan(_labelCount));
            }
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
            MatMat(_wih[d][l]!, input, T, inSize, _bih[d][l], gx, g);
        }
        Matrix whh = _whh[d][l]; float[] bhh = _bhh[d][l];
        float[] h = new float[H], gh = new float[g];
        short[] hq = new short[whh.Int8 ? H : 0];
        for (int step = 0; step < T; step++)
        {
            int t = d == 0 ? step : T - 1 - step;
            if (whh.Int8) Matrix.Quantize(h, hq);
            for (int r = 0; r < g; r++) gh[r] = whh.Dot(r, h, hq) + bhh[r];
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
    /// For every letter t: y[t] = W·x[t] + b. Each weight row is used for all letters before the next one is read,
    /// so the weights come from memory once per text, not once per letter.
    /// </summary>
    private static void MatMat(Matrix w, float[] x, int T, int cols, float[] b, float[] y, int rows)
    {
        short[] xq = new short[w.Int8 ? x.Length : 0];
        if (w.Int8) Matrix.Quantize(x, xq);
        for (int r = 0; r < rows; r++)
            for (int t = 0; t < T; t++)
                y[t * rows + r] = w.Dot(r, x.AsSpan(t * cols, cols), w.Int8 ? xq.AsSpan(t * cols, cols) : default) + b[r];
    }

    /// <summary>x as 16-bit numbers (all of it; hidden states are between -1 and 1).</summary>
    private short[] Quantized(float[] x)
    {
        if (!_wout.Int8) return Array.Empty<short>();
        short[] q = new short[x.Length];
        Matrix.Quantize(x, q);
        return q;
    }

    /// <summary>
    /// The word text[start..end) as the model would write it. <paramref name="fix"/> is what to show: the
    /// model's version if it is sure enough of every change and the rules allow it, else the word as typed.
    /// <paramref name="guess"/> is the model's version whatever its certainty (the rules still apply).
    /// </summary>
    public (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure)
    {
        if (_wins != null) return JudgeEdits(text, start, end, sure, nameSure);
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
        return Ruled(text, start, end, sb.ToString(), least, sure, nameSure);
    }

    /// <summary>Judge for a model with edit heads. It was taught on a text between a new line and a space
    /// (tools/kaggle/cc2_spell.py), so it reads it that way: a missing first letter is "added after" the character
    /// before the word.</summary>
    private (string Fix, string Guess) JudgeEdits(string text, int start, int end, double sure, double nameSure)
    {
        string word = text[start..end];
        // rows[0] is the character before the word, rows[1..] are the word's own.
        float[][] rows = Probabilities("\n" + text + " ", start, end + 1);
        var sb = new StringBuilder(word.Length + 4);
        double least = 1.0;
        bool changes = false;
        for (int i = 0; i <= word.Length; i++)
        {
            float[] row = rows[i];
            if (i > 0)
            {
                int act = Best(row, 0, _labelCount);
                if (act == Keep) sb.Append(word[i - 1]);
                else
                {
                    changes = true;
                    least = Math.Min(least, row[act]);
                    if (act != Delete) sb.Append(_chars[act - 2]);
                }
            }
            int add = Best(row, _labelCount, 1 + _vocabSize);
            if (add == 0) continue;
            changes = true;
            least = Math.Min(least, row[_labelCount + add]);
            sb.Append(_chars[add - 1]);
        }
        if (!changes) return (word, word);
        string guess = sb.ToString();
        if (!SpellRules.Touchable(guess)) return (word, word);     // never a space, a digit or an empty word
        if (AccentSure is double a && SpellRules.AddsAccentOnly(word, guess)) sure = a;
        return Ruled(text, start, end, guess, least, sure, nameSure);
    }

    private static int Best(float[] row, int from, int count)
    {
        int best = 0;
        for (int k = 1; k < count; k++) if (row[from + k] > row[from + best]) best = k;
        return best;
    }

    private static (string Fix, string Guess) Ruled(string text, int start, int end, string guess, double least, double sure, double nameSure)
    {
        string word = text[start..end];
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

    /// <summary>Two ways of writing the same sounds: they differ only in accents, in ι η υ ει οι, in ο ω, in ε αι, in a
    /// doubled letter or in the form of sigma.</summary>
    public static bool SameSound(string a, string b) => Sounds(a) == Sounds(b);

    private static string Sounds(string word)
    {
        string low = Strip(word.ToLowerInvariant());
        var sb = new StringBuilder(low.Length);
        foreach (char c in low)                              // a doubled consonant sounds as one
        {
            char one = c switch { 'η' or 'ϊ' or 'ϋ' => 'ι', 'ω' => 'ο', 'ς' => 'σ', _ => c };
            if (sb.Length == 0 || one != sb[^1] || Vowels.Contains(one)) sb.Append(one);
        }
        sb.Replace("ει", "ι").Replace("οι", "ι").Replace("υι", "ι").Replace("αι", "ε");
        for (int i = 0; i < sb.Length; i++)
            if (sb[i] == 'υ' && (i == 0 || sb[i - 1] is not ('ο' or 'α' or 'ε'))) sb[i] = 'ι';   // not ου, αυ, ευ
        return sb.ToString();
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

    private static readonly HashSet<string> Enclitics = new()
    {
        "μου", "σου", "του", "της", "τον", "την", "τη", "το", "μας", "σας", "τους", "των", "τις", "τα", "με", "σε",
    };

    /// <summary>A word with a second accent that may well be right: on its last syllable, and the next word one
    /// that leans on it ("τηλέφωνό σας") or not typed yet. <paramref name="after"/> is what follows the word.</summary>
    public static bool LeansOnNext(string word, string after)
    {
        int accents = 0;
        foreach (char c in word) if (c is 'ΐ' or 'ΰ' || (c != 'ϊ' && c != 'ϋ' && Plain.ContainsKey(c))) accents++;
        if (accents < 2) return false;
        int i = word.Length - 1;
        while (i >= 0 && !Vowels.Contains(word[i])) i--;       // back over a final ς or ν
        bool last = false;
        while (i >= 0 && Vowels.Contains(word[i])) last |= Plain.ContainsKey(word[i--]);
        if (!last) return false;
        if (after.Trim().Length == 0) return true;
        if (after[0] != ' ') return false;                      // punctuation: nothing leans across it
        int n = 1;
        while (n < after.Length && char.IsLetter(after[n])) n++;
        return Enclitics.Contains(Strip(after[1..n].ToLowerInvariant()));
    }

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
