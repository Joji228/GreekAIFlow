using System.Diagnostics;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>What the engine asks of a spelling model: a word as it should be written (see <see cref="SpellModel.Judge"/>).</summary>
public interface ISpeller
{
    (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure);
    /// <summary>A key is being handled: questions from here on share its time (see <see cref="FixHead.KeyBudgetMs"/>).</summary>
    void NewKey() { }
}

/// <summary>
/// CC1's fix head (gaf/cc1app.py, tools/kaggle/cc1.py): CC1 is one model whose trunk is the keyboard model and whose
/// small fix head, when a word ends, reads the trunk's states of that word and the word before it backwards and
/// labels every character: keep, delete, or replace by a character, and add a character after it. So it fixes
/// typos (missing, extra, swapped or wrong letters) as well as accents and spelling.
/// </summary>
public sealed class FixHead : TrunkReader, ISpeller
{
    private const int Keep = 0, Delete = 1, None = 0;
    private readonly string[] _vocab;
    private readonly int _hidden, _head, _labels;
    private readonly Matrix _wih, _whh, _act, _ins;
    private readonly float[] _bih, _bhh, _bact, _bins;

    /// <summary>A change is made only where CC1 is at least this sure of it (replaces the engine's spelling margin).</summary>
    public double Sure { get; set; } = 0.7;
    /// <summary>The same for a capitalised word in mid-sentence (probably a name).</summary>
    public double NameSure { get; set; } = 0.9;
    /// <summary>
    /// A fix that only adds a missing accent needs only this much: CC1 is far less sure of one missing accent among
    /// accented words (as typed) than in a sentence with none (as in its lessons), e.g. 0.63 against 1.0 for "απο".
    /// Tested 0.7/0.5/0.35: 0.35 adds the most accents and changes no more correct words.
    /// </summary>
    public double AccentSure { get; set; } = 0.35;

    /// <summary>The fix head's weights (the trunk's are counted with the keyboard model).</summary>
    public long HeadParameters => 3L * _head * (_hidden + _head + 2) + (3L + 2 * _labels) * (_hidden + _head + 1);

    private FixHead(CharModel trunk, Gafm.Contents file) : base(trunk)
    {
        _vocab = file.Vocab;
        _hidden = file.Config.GetProperty("hidden").GetInt32();
        _head = file.Config.GetProperty("head").GetInt32();
        _labels = _vocab.Length;
        var t = file.Tensors;
        int g = 3 * _head, F = _hidden + _head;
        _wih = new Matrix(t["back.weight_ih_l0"], g, _hidden, false); _bih = t["back.bias_ih_l0"];
        _whh = new Matrix(t["back.weight_hh_l0"], g, _head, false); _bhh = t["back.bias_hh_l0"];
        _act = new Matrix(t["act.weight"], 2 + _labels, F, false); _bact = t["act.bias"];
        _ins = new Matrix(t["ins.weight"], 1 + _labels, F, false); _bins = t["ins.bias"];
    }

    /// <summary>True if the file is a CC1 model (its header says "kind": "cc1").</summary>
    public static bool IsCc1(string path) => Gafm.Kind(path) == "cc1";

    /// <summary>The keyboard model and the fix head of a CC1 file.</summary>
    /// <param name="int8">Keep the trunk's weights as 8-bit numbers (see <see cref="Matrix"/>): faster, a little less exact.</param>
    public static FixHead Load(string path, bool int8 = false)
    {
        using Stream s = File.OpenRead(path);
        return Load(s, int8);
    }

    public static FixHead Load(Stream stream, bool int8 = false)
    {
        Gafm.Contents file = Gafm.Read(stream);
        if (!file.Config.TryGetProperty("kind", out JsonElement k) || k.GetString() != "cc1") throw new InvalidDataException("not a CC1 model");
        return new FixHead(CharModel.From(file, int8), file);   // the head is small: it stays 32-bit
    }

    /// <summary>
    /// The word text[start..end) as CC1 writes it. <c>Fix</c> makes only the changes it is at least <see cref="Sure"/>
    /// of (and the spelling rules allow); <c>Guess</c> every change it prefers. The engine's own thresholds are not
    /// used: CC1's certainty means something else than the spellcheck model's.
    /// </summary>
    public (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure)
    {
        string word = text[start..end];
        long deadline = Deadline();
        if (LabelProbabilities(text, start, end, deadline) is not var (pa, pi)) { Dropped++; return (word, word); }
        double need = SpellRules.NameLike(text, start) ? Math.Max(Sure, NameSure) : Sure;
        var (f, g) = Read(word, pa, pi, need);
        if (WholeWords)
        {
            // The whole word or nothing: CC1's labels are read one letter at a time, so a fix of several letters
            // (οι → η) can otherwise come out half made ("σποίτια"). Sure of the word = sure of every label in it.
            double joint = Joint(pa, pi);
            f = joint >= need ? g : word;
            if (f == word && joint >= AccentSure && SpellRules.AddsAccentOnly(word, g)) f = g;
        }
        else if (f == word && AccentSure < need)
        {
            string accent = Read(word, pa, pi, AccentSure).Fix;
            if (SpellRules.AddsAccentOnly(word, accent)) f = accent;
        }
        if (f.Length == 0 || !SpellRules.Allowed(text, start, end, f)) f = word;
        if (g.Length == 0 || !SpellRules.Allowed(text, start, end, g)) g = word;
        return (f, g);
    }

    /// <summary>Take a fix only as a whole word (see <see cref="Judge"/>).</summary>
    public bool WholeWords { get; set; }

    /// <summary>The probability of CC1's preferred labels for the whole word, taken together.</summary>
    private static double Joint(float[][] pa, float[][] pi)
    {
        double log = 0;
        for (int k = 0; k < pa.Length; k++)
        {
            if (k > 0) log += Math.Log(Math.Max(1e-9, pa[k].Max()));
            log += Math.Log(Math.Max(1e-9, pi[k].Max()));
        }
        return Math.Exp(log);
    }

    /// <summary>The word with the changes made where CC1 is at least <paramref name="need"/> sure, and with all it prefers.</summary>
    private (string Fix, string Guess) Read(string word, float[][] pa, float[][] pi, double need)
    {
        var fix = new StringBuilder(word.Length + 2);
        var guess = new StringBuilder(word.Length + 2);
        for (int k = 0; k < pa.Length; k++)   // k = 0: the place just before the word; then its characters
        {
            if (k > 0)
            {
                char c = word[k - 1];
                float[] p = pa[k];
                int best = 1;
                for (int j = 2; j < p.Length; j++) if (p[j] > p[best]) best = j;
                string rep = best == Delete ? "" : _vocab[best - 2];
                guess.Append(p[Keep] < p[best] ? rep : c.ToString());
                fix.Append(1 - p[Keep] >= need ? rep : c.ToString());
            }
            float[] q = pi[k];
            int bi = 1;
            for (int j = 2; j < q.Length; j++) if (q[j] > q[bi]) bi = j;
            if (q[None] < q[bi]) guess.Append(_vocab[bi - 1]);
            if (1 - q[None] >= need) fix.Append(_vocab[bi - 1]);
        }
        return (fix.ToString(), guess.ToString());
    }

    /// <summary>
    /// Action and insert probabilities for the place just before text[start..end) and for each of its characters
    /// (end - start + 1 rows each). The trunk reads a newline, the text, and a space if none follows the word; the
    /// fix head reads the window of tools/kaggle/cc1.py: the word before, the space, the word, the space after it.
    /// </summary>
    public (float[][] Act, float[][] Ins) LabelProbabilities(string text, int start, int end) =>
        LabelProbabilities(text, start, end, long.MaxValue) ?? throw new InvalidOperationException();

    private (float[][] Act, float[][] Ins)? LabelProbabilities(string text, int start, int end, long deadline)
    {
        string x = "\n" + text;
        if (x.IndexOf(' ', end + 1) < 0) x += " ";
        int p0 = start + 1;
        int ws = x.LastIndexOf(' ', p0 - 1) + 1;
        if (ws <= 0) ws = 1;
        int e = x.IndexOf(' ', end + 1);
        int a = ws == 1 ? 0 : Math.Max(1, x.LastIndexOf(' ', ws - 2) + 1);
        float[][]? h = States(x, a, deadline);
        if (h == null || Stopwatch.GetTimestamp() > deadline) return null;
        var (act, ins) = Labels(h, a, e);
        return (act[(start - a)..(end + 1 - a)], ins[(start - a)..(end + 1 - a)]);
    }

    /// <summary>Action and insert probabilities for the window x[a..e] (e: the space after the word).</summary>
    private (float[][] Act, float[][] Ins) Labels(float[][] h, int a, int e)
    {
        int n = e - a + 1, H = _head, g = 3 * H, F = _hidden + _head;
        var act = new float[n][];
        var ins = new float[n][];
        float[] state = new float[H], gx = new float[g], gh = new float[g], f = new float[F];
        for (int step = 0; step < n; step++)   // backwards: from the space after the word to the window's start
        {
            int t = e - step;
            float[] x = h[t];
            for (int r = 0; r < g; r++) gx[r] = _wih.Dot(r, x, null) + _bih[r];
            for (int r = 0; r < g; r++) gh[r] = _whh.Dot(r, state, null) + _bhh[r];
            for (int i = 0; i < H; i++)
            {
                float rg = Sigmoid(gx[i] + gh[i]);
                float zg = Sigmoid(gx[H + i] + gh[H + i]);
                float ng = MathF.Tanh(gx[2 * H + i] + rg * gh[2 * H + i]);
                state[i] = (1 - zg) * ng + zg * state[i];
            }
            x.CopyTo(f, 0);
            state.CopyTo(f, _hidden);
            float[] pa = new float[_act.Rows], pi = new float[_ins.Rows];
            for (int r = 0; r < pa.Length; r++) pa[r] = _act.Dot(r, f, null) + _bact[r];
            for (int r = 0; r < pi.Length; r++) pi[r] = _ins.Dot(r, f, null) + _bins[r];
            TensorPrimitives.SoftMax(pa, pa);
            TensorPrimitives.SoftMax(pi, pi);
            act[t - a] = pa; ins[t - a] = pi;
        }
        return (act, ins);
    }

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));
}
