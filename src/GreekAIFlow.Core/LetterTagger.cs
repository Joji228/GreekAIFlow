using System.Numerics.Tensors;
using System.Text;

namespace GreekAIFlow;

/// <summary>
/// CC1's letter head, also inside CC2 (tools/kaggle/cc1.py, tools/kaggle/cc2.py fixes): it reads the trunk's states
/// of a word and the word before it backwards and labels every character: keep, delete, or replace by a character,
/// and add a character after it. Used by <see cref="FixHead"/> (CC1) and <see cref="WriterHead"/> (CC2).
/// </summary>
internal sealed class LetterTagger
{
    public const int Keep = 0, Delete = 1, None = 0;
    private readonly string[] _vocab;
    private readonly int _hidden, _head;
    private readonly Matrix _wih, _whh, _act, _ins;
    private readonly float[] _bih, _bhh, _bact, _bins;

    public LetterTagger(IReadOnlyDictionary<string, float[]> t, string[] vocab, int hidden, int head)
    {
        _vocab = vocab; _hidden = hidden; _head = head;
        int g = 3 * head, F = hidden + head, V = vocab.Length;
        _wih = new Matrix(t["back.weight_ih_l0"], g, hidden, false); _bih = t["back.bias_ih_l0"];
        _whh = new Matrix(t["back.weight_hh_l0"], g, head, false); _bhh = t["back.bias_hh_l0"];
        _act = new Matrix(t["act.weight"], 2 + V, F, false); _bact = t["act.bias"];
        _ins = new Matrix(t["ins.weight"], 1 + V, F, false); _bins = t["ins.bias"];
    }

    public static bool In(IReadOnlyDictionary<string, float[]> t) => t.ContainsKey("act.weight");

    public long Parameters => 3L * _head * (_hidden + _head + 2) + (3L + 2 * _vocab.Length) * (_hidden + _head + 1);

    /// <summary>
    /// The text the trunk reads for the word text[start..end) (a newline, the text, and a space if none follows the
    /// word), and the window of tools/kaggle/cc1.py in it: from the word before (or the newline) to the space after.
    /// </summary>
    public static (string X, int A, int E) Window(string text, int start, int end)
    {
        string x = "\n" + text;
        if (x.IndexOf(' ', end + 1) < 0) x += " ";
        int p0 = start + 1;
        int ws = x.LastIndexOf(' ', p0 - 1) + 1;
        if (ws <= 0) ws = 1;
        int e = x.IndexOf(' ', end + 1);
        int a = ws == 1 ? 0 : Math.Max(1, x.LastIndexOf(' ', ws - 2) + 1);
        return (x, a, e);
    }

    /// <summary>Action and insert probabilities for the place just before text[start..end) and for each of its
    /// characters, from the trunk states h of the window x[a..e].</summary>
    public (float[][] Act, float[][] Ins) WordLabels(float[][] h, int a, int e, int start, int end)
    {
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

    /// <summary>The probability of the preferred labels for the whole word, taken together.</summary>
    public static double Joint(float[][] pa, float[][] pi)
    {
        double log = 0;
        for (int k = 0; k < pa.Length; k++)
        {
            if (k > 0) log += Math.Log(Math.Max(1e-9, pa[k].Max()));
            log += Math.Log(Math.Max(1e-9, pi[k].Max()));
        }
        return Math.Exp(log);
    }

    /// <summary>The word with the changes made where the tagger is at least <paramref name="need"/> sure, and with
    /// all it prefers.</summary>
    public (string Fix, string Guess) Read(string word, float[][] pa, float[][] pi, double need)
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

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));
}
