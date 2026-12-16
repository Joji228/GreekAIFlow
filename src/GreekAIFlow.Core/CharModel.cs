using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>
/// The character model: a GRU that reads text one character at a time and gives the probability of the next.
/// Plain C#, no runtime to install. The state after a text can be kept and reused, so scoring a word after
/// what is already on screen costs only that word's characters.
/// </summary>
public sealed class CharModel
{
    private readonly int _hidden, _layers, _vocabSize;
    private readonly Dictionary<char, int> _index = new();
    // Layer 0's input projection for each character, precomputed: W_ih · embed[c] + b_ih.
    private readonly float[] _inputTable;
    private readonly float[][] _wih, _whh, _bih, _bhh;   // per layer (layer 0's W_ih is folded into _inputTable)
    private readonly float[] _wout, _bout;

    public int Hidden => _hidden;
    public int Layers => _layers;
    public int VocabSize => _vocabSize;
    public const int Newline = 1, Unknown = 0;

    private CharModel(int hidden, int layers, string[] vocab, Dictionary<string, float[]> t)
    {
        _hidden = hidden; _layers = layers; _vocabSize = vocab.Length;
        for (int i = 0; i < vocab.Length; i++) if (vocab[i].Length == 1) _index[vocab[i][0]] = i;
        int g = 3 * hidden;
        float[] embed = t["embed.weight"], wih0 = t["rnn.weight_ih_l0"], bih0 = t["rnn.bias_ih_l0"];
        _inputTable = new float[_vocabSize * g];
        for (int c = 0; c < _vocabSize; c++)
        {
            ReadOnlySpan<float> e = embed.AsSpan(c * hidden, hidden);
            for (int r = 0; r < g; r++)
                _inputTable[c * g + r] = TensorPrimitives.Dot(wih0.AsSpan(r * hidden, hidden), e) + bih0[r];
        }
        _wih = new float[layers][]; _whh = new float[layers][]; _bih = new float[layers][]; _bhh = new float[layers][];
        for (int l = 0; l < layers; l++)
        {
            _wih[l] = t[$"rnn.weight_ih_l{l}"]; _whh[l] = t[$"rnn.weight_hh_l{l}"];
            _bih[l] = t[$"rnn.bias_ih_l{l}"]; _bhh[l] = t[$"rnn.bias_hh_l{l}"];
        }
        _wout = t["out.weight"]; _bout = t["out.bias"];
    }

    public static CharModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    public static CharModel Load(Stream stream)
    {
        using BinaryReader r = new BinaryReader(stream);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GAFM") throw new InvalidDataException("not a Greek AI Flow model");
        int version = r.ReadInt32();
        if (version != 1) throw new InvalidDataException($"model format {version} not supported");
        using JsonDocument header = JsonDocument.Parse(r.ReadBytes(r.ReadInt32()));
        JsonElement config = header.RootElement.GetProperty("config");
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
        return new CharModel(config.GetProperty("hidden").GetInt32(), config.GetProperty("layers").GetInt32(), vocab, tensors);
    }

    public int Id(char c) => _index.TryGetValue(c, out int i) ? i : Unknown;

    /// <summary>The model's memory after reading some text: one hidden vector per layer.</summary>
    public sealed class State
    {
        public readonly float[][] H;
        public State(int layers, int hidden) { H = new float[layers][]; for (int l = 0; l < layers; l++) H[l] = new float[hidden]; }
        public State Clone()
        {
            State s = new State(H.Length, H[0].Length);
            for (int l = 0; l < H.Length; l++) H[l].CopyTo(s.H[l], 0);
            return s;
        }
        public void CopyFrom(State other) { for (int l = 0; l < H.Length; l++) other.H[l].CopyTo(H[l], 0); }
    }

    /// <summary>The state at the start of a text (after a newline, as in training).</summary>
    public State Start()
    {
        State s = new State(_layers, _hidden);
        Advance(s, Newline);
        return s;
    }

    /// <summary>Reads text into the state.</summary>
    public void Read(State s, string text)
    {
        foreach (char c in text) Advance(s, Id(c));
    }

    /// <summary>log P(text | state), in nats. The state is left unchanged.</summary>
    public double LogProb(State s, string text)
    {
        State t = s.Clone();
        return LogProbAndRead(t, text);
    }

    /// <summary>log P(text | state), in nats, reading the text into the state.</summary>
    public double LogProbAndRead(State t, string text)
    {
        double total = 0;
        float[] logits = new float[_vocabSize];
        foreach (char c in text)
        {
            int id = Id(c);
            Logits(t, logits);
            total += LogSoftmaxAt(logits, id);
            Advance(t, id);
        }
        return total;
    }

    /// <summary>The scores of each possible next character.</summary>
    public void Logits(State s, float[] logits)
    {
        float[] h = s.H[_layers - 1];
        for (int v = 0; v < _vocabSize; v++) logits[v] = TensorPrimitives.Dot(_wout.AsSpan(v * _hidden, _hidden), h) + _bout[v];
    }

    private static double LogSoftmaxAt(float[] logits, int id)
    {
        float max = TensorPrimitives.Max(logits);
        double sum = 0;
        foreach (float x in logits) sum += Math.Exp(x - max);
        return logits[id] - max - Math.Log(sum);
    }

    /// <summary>One GRU step on a character, updating every layer (PyTorch's equations; gates r, z, n).</summary>
    public void Advance(State s, int id)
    {
        int H = _hidden, g = 3 * H;
        float[] gx = new float[g], gh = new float[g];
        float[]? input = null;
        for (int l = 0; l < _layers; l++)
        {
            if (l == 0) Array.Copy(_inputTable, id * g, gx, 0, g);
            else
                for (int r = 0; r < g; r++) gx[r] = TensorPrimitives.Dot(_wih[l].AsSpan(r * H, H), input) + _bih[l][r];
            float[] h = s.H[l];
            for (int r = 0; r < g; r++) gh[r] = TensorPrimitives.Dot(_whh[l].AsSpan(r * H, H), h) + _bhh[l][r];
            for (int i = 0; i < H; i++)
            {
                float rg = Sigmoid(gx[i] + gh[i]);
                float zg = Sigmoid(gx[H + i] + gh[H + i]);
                float ng = MathF.Tanh(gx[2 * H + i] + rg * gh[2 * H + i]);
                h[i] = (1 - zg) * ng + zg * h[i];
            }
            input = h;
        }
    }

    /// <summary>
    /// One GRU step for many states at once (each with its own next character). Faster than one at a time:
    /// each weight row is loaded once and used for every state.
    /// </summary>
    public void AdvanceBatch(IReadOnlyList<State> states, IReadOnlyList<int> ids)
    {
        int n = states.Count, H = _hidden, g = 3 * H;
        if (n == 0) return;
        float[] gx = new float[n * g], gh = new float[n * g];
        float[][] input = new float[n][];
        for (int l = 0; l < _layers; l++)
        {
            if (l == 0)
                for (int b = 0; b < n; b++) Array.Copy(_inputTable, ids[b] * g, gx, b * g, g);
            else
            {
                float[] wih = _wih[l], bih = _bih[l];
                Rows(g, n, (r0, r1) =>
                {
                    for (int r = r0; r < r1; r++)
                    {
                        ReadOnlySpan<float> w = wih.AsSpan(r * H, H);
                        for (int b = 0; b < n; b++) gx[b * g + r] = TensorPrimitives.Dot(w, input[b]) + bih[r];
                    }
                });
            }
            float[] whh = _whh[l], bhh = _bhh[l];
            int layer = l;
            Rows(g, n, (r0, r1) =>
            {
                for (int r = r0; r < r1; r++)
                {
                    ReadOnlySpan<float> w = whh.AsSpan(r * H, H);
                    for (int b = 0; b < n; b++) gh[b * g + r] = TensorPrimitives.Dot(w, states[b].H[layer]) + bhh[r];
                }
            });
            for (int b = 0; b < n; b++)
            {
                float[] h = states[b].H[l];
                int o = b * g;
                for (int i = 0; i < H; i++)
                {
                    float rg = Sigmoid(gx[o + i] + gh[o + i]);
                    float zg = Sigmoid(gx[o + H + i] + gh[o + H + i]);
                    float ng = MathF.Tanh(gx[o + 2 * H + i] + rg * gh[o + 2 * H + i]);
                    h[i] = (1 - zg) * ng + zg * h[i];
                }
                input[b] = h;
            }
        }
    }

    /// <summary>log-softmax of the next character for many states at once, into rows of <paramref name="logp"/>.</summary>
    public void LogSoftmaxBatch(IReadOnlyList<State> states, float[] logp)
    {
        int n = states.Count, V = _vocabSize, H = _hidden;
        int top = _layers - 1;
        Rows(V, n, (v0, v1) =>
        {
            for (int v = v0; v < v1; v++)
            {
                ReadOnlySpan<float> w = _wout.AsSpan(v * H, H);
                for (int b = 0; b < n; b++) logp[b * V + v] = TensorPrimitives.Dot(w, states[b].H[top]) + _bout[v];
            }
        });
        for (int b = 0; b < n; b++)
        {
            Span<float> row = logp.AsSpan(b * V, V);
            float max = TensorPrimitives.Max(row);
            double sum = 0;
            foreach (float x in row) sum += Math.Exp(x - max);
            float lse = max + (float)Math.Log(sum);
            TensorPrimitives.Subtract(row, lse, row);
        }
    }

    /// <summary>
    /// log P(text | state) in nats for many texts at once, all after the same state (the state is not changed).
    /// The texts are read as a prefix tree, one depth at a time: a prefix they share is read once, and the
    /// different continuations are stepped together with <see cref="AdvanceBatch"/>. Same numbers as calling
    /// <see cref="LogProb"/> on each text, several times faster for the spelling candidates of a word.
    /// </summary>
    /// <param name="prune">If set, a prefix more than this many nats behind the best prefix of the same length is
    /// dropped (its texts score -infinity), except the prefix of texts[0], which is always scored in full.</param>
    /// <param name="deadline">If set (a <see cref="System.Diagnostics.Stopwatch"/> timestamp), gives up once it has
    /// passed and returns null, so a slow computer never holds up typing.</param>
    public double[]? LogProbMany(State context, IReadOnlyList<string> texts, double prune = double.PositiveInfinity, long deadline = 0)
    {
        var result = new double[texts.Count];
        // A frontier node: a prefix shared by some texts, the state after reading it, and its log-probability so far.
        var frontier = new List<(State State, double LogP, List<int> Texts)> { (context, 0.0, Enumerable.Range(0, texts.Count).ToList()) };
        int V = _vocabSize;
        for (int depth = 0; frontier.Count > 0; depth++)
        {
            if (deadline != 0 && System.Diagnostics.Stopwatch.GetTimestamp() > deadline) return null;
            // Texts that end here are done; the rest need the next character's probability.
            var open = new List<(State State, double LogP, List<int> Texts)>();
            foreach (var node in frontier)
            {
                var going = new List<int>();
                foreach (int t in node.Texts)
                    if (texts[t].Length == depth) result[t] = node.LogP; else going.Add(t);
                if (going.Count > 0) open.Add((node.State, node.LogP, going));
            }
            if (open.Count == 0) break;
            float[] logp = new float[open.Count * V];
            LogSoftmaxBatch(open.Select(n => n.State).ToList(), logp);
            // Children: one per distinct next character of each open node.
            var childStates = new List<State>();
            var childIds = new List<int>();
            var next = new List<(State State, double LogP, List<int> Texts)>();
            for (int k = 0; k < open.Count; k++)
            {
                foreach (var group in open[k].Texts.GroupBy(t => texts[t][depth]))
                {
                    int id = Id(group.Key);
                    double lp = open[k].LogP + logp[k * V + id];
                    var members = group.ToList();
                    if (members.All(t => texts[t].Length == depth + 1))
                    {
                        foreach (int t in members) result[t] = lp;   // nothing more to read after this character
                        continue;
                    }
                    State child = open[k].State.Clone();
                    childStates.Add(child);
                    childIds.Add(id);
                    next.Add((child, lp, members));
                }
            }
            if (!double.IsPositiveInfinity(prune) && next.Count > 1)
            {
                double best = next.Max(n => n.LogP);
                var kept = new List<int>();
                for (int k = 0; k < next.Count; k++)
                {
                    if (next[k].LogP >= best - prune || next[k].Texts.Contains(0)) kept.Add(k);
                    else foreach (int t in next[k].Texts) result[t] = double.NegativeInfinity;
                }
                if (kept.Count < next.Count)
                {
                    childStates = kept.Select(k => childStates[k]).ToList();
                    childIds = kept.Select(k => childIds[k]).ToList();
                    next = kept.Select(k => next[k]).ToList();
                }
            }
            AdvanceBatch(childStates, childIds);
            frontier = next;
        }
        return result;
    }

    /// <summary>
    /// For each (start state, text): log P(text | start) in nats, and the state after reading it. All are read
    /// together, one character position at a time (texts may differ in length). The start states are not changed.
    /// </summary>
    public (double[] LogP, State[] After) ReadMany(IReadOnlyList<State> starts, IReadOnlyList<string> texts)
    {
        int n = texts.Count, V = _vocabSize;
        var logp = new double[n];
        var after = new State[n];
        for (int i = 0; i < n; i++) after[i] = starts[i].Clone();
        int longest = texts.Count == 0 ? 0 : texts.Max(t => t.Length);
        for (int pos = 0; pos < longest; pos++)
        {
            var active = new List<int>();
            for (int i = 0; i < n; i++) if (pos < texts[i].Length) active.Add(i);
            var states = active.Select(i => after[i]).ToList();
            float[] lp = new float[active.Count * V];
            LogSoftmaxBatch(states, lp);
            var ids = new List<int>(active.Count);
            for (int k = 0; k < active.Count; k++)
            {
                int id = Id(texts[active[k]][pos]);
                logp[active[k]] += lp[k * V + id];
                ids.Add(id);
            }
            AdvanceBatch(states, ids);
        }
        return (logp, after);
    }

    /// <summary>Use at most this many CPU cores for big batches (1 = never in parallel).</summary>
    public int Threads { get; set; } = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));

    /// <summary>Runs body over [0, rows) in blocks, on several cores when the batch is big enough to pay for it.</summary>
    private void Rows(int rows, int batch, Action<int, int> body)
    {
        if (Threads <= 1 || batch < 8) { body(0, rows); return; }
        int blocks = Threads * 4, size = (rows + blocks - 1) / blocks;
        Parallel.For(0, blocks, new ParallelOptions { MaxDegreeOfParallelism = Threads },
            k => { int r0 = k * size, r1 = Math.Min(rows, r0 + size); if (r0 < r1) body(r0, r1); });
    }

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));
}
