using System.Diagnostics;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>
/// CC2's word writer (gaf/writer.py, gaf/cc2app.py, tools/kaggle/cc2.py). CC2 is one model whose trunk is the keyboard
/// model; when a word ends, the writer reads the trunk's states over the word (with the character before it and the
/// one after it) backwards, then writes the word as it should be, letter by letter, looking back at the typed places
/// and copying from them or writing from the alphabet. The word is changed only when the best word it can write is
/// more likely than the typed one by <see cref="Margin"/> (natural log): a whole word or nothing, so a fix of several
/// letters is never left half made.
/// </summary>
public sealed class WriterHead : TrunkReader, ISpeller
{
    private readonly string[] _vocab;
    private readonly int _v, _hidden, _enc, _dec, _emb;
    private readonly Matrix _bih, _bhh, _mem, _init, _cih, _chh, _q, _out;
    private readonly float[] _bbih, _bbhh, _bmem, _binit, _embW, _bcih, _bchh, _bout, _gen;
    private readonly float _bgen;

    /// <summary>How much more likely (natural log) the written word must be than the typed one.</summary>
    public double Margin { get; set; } = 2.0;
    /// <summary>The same for a capitalised word in mid-sentence (probably a name).</summary>
    public double NameMargin { get; set; } = 4.0;
    /// <summary>The same when the change only adds a missing accent.</summary>
    public double AccentMargin { get; set; } = 1.0;
    /// <summary>Words kept in one decoder pass when the writer, choosing its likeliest letter each time, writes the
    /// word as typed (most words); only the others are searched (<see cref="Beam"/> words at a time).</summary>
    public bool QuickKeep { get; set; } = true;
    public int Beam { get; set; } = 4;

    public long HeadParameters { get; }

    private WriterHead(CharModel trunk, Gafm.Contents file, bool int8) : base(trunk)
    {
        _vocab = file.Vocab;
        _v = _vocab.Length;
        JsonElement c = file.Config;
        _hidden = c.GetProperty("hidden").GetInt32();
        _enc = c.GetProperty("enc").GetInt32();
        _dec = c.GetProperty("dec").GetInt32();
        _emb = c.GetProperty("emb").GetInt32();
        if (c.TryGetProperty("beam", out JsonElement b)) Beam = b.GetInt32();
        var t = file.Tensors;
        int H = _hidden, E = _enc, D = _dec;
        float[] T(string n) => t["writer." + n];
        _bih = new Matrix(T("back.weight_ih_l0"), 3 * E, H, int8); _bbih = T("back.bias_ih_l0");
        _bhh = new Matrix(T("back.weight_hh_l0"), 3 * E, E, false); _bbhh = T("back.bias_hh_l0");
        _mem = new Matrix(T("mem.weight"), D, H + E, int8); _bmem = T("mem.bias");
        _init = new Matrix(T("init.weight"), D, H + E, int8); _binit = T("init.bias");
        _embW = T("emb.weight");
        _cih = new Matrix(T("cell.weight_ih"), 3 * D, _emb + D, false); _bcih = T("cell.bias_ih");
        _chh = new Matrix(T("cell.weight_hh"), 3 * D, D, false); _bchh = T("cell.bias_hh");
        _q = new Matrix(T("q.weight"), D, D, false);
        _out = new Matrix(T("out.weight"), _v + 1, 2 * D, false); _bout = T("out.bias");
        _gen = T("gen.weight"); _bgen = T("gen.bias")[0];
        HeadParameters = HEADS.Sum(n => (long)t["writer." + n].Length);
    }

    private static readonly string[] HEADS = ["back.weight_ih_l0", "back.weight_hh_l0", "back.bias_ih_l0", "back.bias_hh_l0",
        "mem.weight", "mem.bias", "init.weight", "init.bias", "emb.weight", "cell.weight_ih", "cell.weight_hh", "cell.bias_ih",
        "cell.bias_hh", "q.weight", "out.weight", "out.bias", "gen.weight", "gen.bias"];

    /// <summary>True if the file is a CC2 model (its header says "kind": "cc2").</summary>
    public static bool IsCc2(string path) => Gafm.Kind(path) == "cc2";

    public static WriterHead Load(string path, bool int8 = false)
    {
        using Stream s = File.OpenRead(path);
        return Load(s, int8);
    }

    /// <param name="int8">Keep the trunk's weights, and the writer's that read the trunk, as 8-bit numbers.</param>
    public static WriterHead Load(Stream stream, bool int8 = false)
    {
        Gafm.Contents file = Gafm.Read(stream);
        if (!file.Config.TryGetProperty("kind", out JsonElement k) || k.GetString() != "cc2") throw new InvalidDataException("not a CC2 model");
        return new WriterHead(CharModel.From(file, int8), file, int8);
    }

    // ------------------------------------------------------------------ the engine's question
    public (string Fix, string Guess) Judge(string text, int start, int end, double sure, double nameSure)
    {
        string word = text[start..end];
        if (Scores(text, start, end, Deadline(), QuickKeep) is not var (typed, cands)) { Dropped++; return (word, word); }
        string f = word, g = word;
        foreach (var (w, lp) in cands)
        {
            if (w == word) continue;
            double d = lp - typed;
            double need = SpellRules.NameLike(text, start) ? Math.Max(Margin, NameMargin) : Margin;
            if (SpellRules.AddsAccentOnly(word, w)) need = Math.Min(need, AccentMargin);
            if (d >= need) f = w;
            if (d > 0) g = w;
            break;
        }
        if (f.Length == 0 || !SpellRules.Allowed(text, start, end, f)) f = word;
        if (g.Length == 0 || !SpellRules.Allowed(text, start, end, g)) g = word;
        return (f, g);
    }

    /// <summary>The log-probability of the word text[start..end) as typed, and the writer's best words with theirs, best
    /// first (gaf/cc2app.py scores). With <paramref name="quick"/>, a word the writer writes as typed when it picks
    /// its likeliest letter each time comes back alone.</summary>
    public (double Typed, List<(string Word, double LogP)> Words) Scores(string text, int start, int end, bool quick = false) =>
        Scores(text, start, end, long.MaxValue, quick) ?? throw new InvalidOperationException();

    private (double, List<(string, double)>)? Scores(string text, int start, int end, long deadline, bool quick)
    {
        string x = "\n" + text;
        if (x.Length <= end + 1) x += " ";
        int a = start, e = end + 1;
        float[][]? h = States(x, a, deadline);
        if (h == null || Stopwatch.GetTimestamp() > deadline) return null;
        Encoded enc = Encode(h, x, a, e);
        string word = text[start..end];
        if (quick)
        {
            var greedy = Search(enc, word.Length + 3, 1, deadline);
            if (greedy == null) return null;
            if (greedy.Count > 0 && greedy[0].Item1 == word) return (greedy[0].Item2, greedy);
        }
        double? typed = TypedLogP(enc, word, deadline);
        if (typed == null) return null;
        var beams = Search(enc, word.Length + 3, Beam, deadline);
        if (beams == null) return null;
        return (typed.Value, beams);
    }

    // ------------------------------------------------------------------ reading the typed word
    private sealed class Encoded
    {
        public required float[][] M;      // memory, one row per window place (last character first)
        public required int[] Ids;        // the typed character at each place
        public required float[] Start;    // the decoder's first state
    }

    private Encoded Encode(float[][] h, string x, int a, int e)
    {
        int L = e - a + 1, H = _hidden, E = _enc, D = _dec;
        var m = new float[L][];
        var ids = new int[L];
        float[] o = new float[E], gx = new float[3 * E], gh = new float[3 * E], f = new float[H + E];
        short[]? hq = _bih.NeedsQuantized ? new short[H] : null, fq = _mem.NeedsQuantized ? new short[H + E] : null;
        float[] he = h[e];
        for (int j = 0; j < L; j++)
        {
            int t = e - j;
            float[] ht = h[t];
            if (hq != null) Matrix.Quantize(ht, hq);
            for (int r = 0; r < 3 * E; r++) gx[r] = _bih.Dot(r, ht, hq) + _bbih[r];
            for (int r = 0; r < 3 * E; r++) gh[r] = _bhh.Dot(r, o, null) + _bbhh[r];
            Gru(gx, gh, o, E);
            ht.CopyTo(f, 0); o.CopyTo(f, H);
            if (fq != null) Matrix.Quantize(f, fq);
            var mj = new float[D];
            for (int r = 0; r < D; r++) mj[r] = MathF.Tanh(_mem.Dot(r, f, fq) + _bmem[r]);
            m[j] = mj;
            ids[j] = _trunk.Id(x[t]);
        }
        he.CopyTo(f, 0); o.CopyTo(f, H);                 // the trunk after the window, the backward reader after it all
        if (fq != null) Matrix.Quantize(f, fq);
        var st = new float[D];
        for (int r = 0; r < D; r++) st[r] = MathF.Tanh(_init.Dot(r, f, fq) + _binit[r]);
        return new Encoded { M = m, Ids = ids, Start = st };
    }

    /// <summary>PyTorch's GRU update of state s from input gates gx and hidden gates gh.</summary>
    private static void Gru(float[] gx, float[] gh, float[] s, int n)
    {
        for (int i = 0; i < n; i++)
        {
            float rg = Sigmoid(gx[i] + gh[i]);
            float zg = Sigmoid(gx[n + i] + gh[n + i]);
            float ng = MathF.Tanh(gx[2 * n + i] + rg * gh[2 * n + i]);
            s[i] = (1 - zg) * ng + zg * s[i];
        }
    }

    // ------------------------------------------------------------------ writing
    /// <summary>One letter: from the previous letter, state st and context c (both updated), the log-probabilities of
    /// the next letter (V + 1: the last is the end of the word).</summary>
    private float[] Step(Encoded enc, int prev, float[] st, float[] c)
    {
        int D = _dec, P = _emb, L = enc.M.Length;
        var inp = new float[P + D];
        Array.Copy(_embW, prev * P, inp, 0, P);
        c.CopyTo(inp, P);
        float[] gx = new float[3 * D], gh = new float[3 * D];
        for (int r = 0; r < 3 * D; r++) gx[r] = _cih.Dot(r, inp, null) + _bcih[r];
        for (int r = 0; r < 3 * D; r++) gh[r] = _chh.Dot(r, st, null) + _bchh[r];
        Gru(gx, gh, st, D);
        var q = new float[D];
        for (int r = 0; r < D; r++) q[r] = _q.Dot(r, st, null);
        var att = new float[L];
        for (int j = 0; j < L; j++) att[j] = TensorPrimitives.Dot(enc.M[j], q);
        TensorPrimitives.SoftMax(att, att);
        Array.Clear(c);
        for (int j = 0; j < L; j++) TensorPrimitives.MultiplyAdd(enc.M[j], att[j], c, c);
        var f = new float[2 * D];
        st.CopyTo(f, 0); c.CopyTo(f, D);
        var p = new float[_v + 1];
        for (int r = 0; r <= _v; r++) p[r] = _out.Dot(r, f, null) + _bout[r];
        TensorPrimitives.SoftMax(p, p);
        float gsum = _bgen + TensorPrimitives.Dot(_gen.AsSpan(0, 2 * D), f) + TensorPrimitives.Dot(_gen.AsSpan(2 * D, P), inp.AsSpan(0, P));
        float pg = Sigmoid(gsum);
        TensorPrimitives.Multiply(p, pg, p);
        for (int j = 0; j < L; j++) p[enc.Ids[j]] += (1 - pg) * att[j];
        for (int r = 0; r <= _v; r++) p[r] = MathF.Log(p[r] + 1e-9f);
        return p;
    }

    private double? TypedLogP(Encoded enc, string word, long deadline)
    {
        float[] st = (float[])enc.Start.Clone(), c = new float[_dec];
        int prev = _v;
        double lp = 0;
        for (int i = 0; i <= word.Length; i++)
        {
            if (Stopwatch.GetTimestamp() > deadline) return null;
            float[] p = Step(enc, prev, st, c);
            int y = i < word.Length ? _trunk.Id(word[i]) : _v;
            lp += p[y];
            prev = y;
        }
        return lp;
    }

    /// <summary>Beam search, as gaf/writer.py's beam does it: the k likeliest words, best first, each ended.</summary>
    private List<(string, double)>? Search(Encoded enc, int maxLen, int k, long deadline)
    {
        const double Dead = -1e9;
        var score = new double[k]; var done = new bool[k]; var toks = new List<int>[k];
        var st = new float[k][]; var c = new float[k][];
        for (int b = 0; b < k; b++) { score[b] = b == 0 ? 0 : Dead; toks[b] = []; st[b] = (float[])enc.Start.Clone(); c[b] = new float[_dec]; }
        var cand = new List<(double S, int B, int Tok)>(k * (_v + 1));
        for (int t = 0; t <= maxLen; t++)
        {
            if (Stopwatch.GetTimestamp() > deadline) return null;
            cand.Clear();
            var stepped = new float[k][];
            for (int b = 0; b < k; b++)
            {
                if (done[b]) { cand.Add((score[b], b, _v)); continue; }
                if (score[b] <= Dead / 2) continue;
                float[] p = Step(enc, toks[b].Count > 0 ? toks[b][^1] : _v, st[b], c[b]);
                stepped[b] = p;
                if (t >= maxLen) { cand.Add((score[b] + p[_v], b, _v)); continue; }
                for (int v = 0; v <= _v; v++) cand.Add((score[b] + p[v], b, v));
            }
            cand.Sort((x, y) => y.S.CompareTo(x.S));
            int n = Math.Min(k, cand.Count);
            var nScore = new double[k]; var nDone = new bool[k]; var nToks = new List<int>[k];
            var nSt = new float[k][]; var nC = new float[k][];
            for (int i = 0; i < k; i++)
            {
                if (i >= n) { nScore[i] = Dead; nDone[i] = true; nToks[i] = []; nSt[i] = st[0]; nC[i] = c[0]; continue; }
                var (s, b, tok) = cand[i];
                nScore[i] = s;
                nDone[i] = done[b] || tok == _v;
                nToks[i] = done[b] ? toks[b] : [.. toks[b], tok];
                nSt[i] = (float[])st[b].Clone(); nC[i] = (float[])c[b].Clone();
            }
            score = nScore; done = nDone; toks = nToks; st = nSt; c = nC;
            if (done.All(d => d)) break;
        }
        var res = new List<(string, double)>();
        for (int b = 0; b < k; b++)
        {
            if (!done[b] || score[b] <= Dead / 2) continue;
            var sb = new StringBuilder();
            foreach (int tok in toks[b]) if (tok < _v) sb.Append(_vocab[tok]);
            res.Add((sb.ToString(), score[b]));
        }
        return res;
    }

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));
}
