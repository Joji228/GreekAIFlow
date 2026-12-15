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
        using BinaryReader r = new BinaryReader(File.OpenRead(path));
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
                for (int r = 0; r < g; r++)
                {
                    ReadOnlySpan<float> w = _wih[l].AsSpan(r * H, H);
                    float bias = _bih[l][r];
                    for (int b = 0; b < n; b++) gx[b * g + r] = TensorPrimitives.Dot(w, input[b]) + bias;
                }
            for (int r = 0; r < g; r++)
            {
                ReadOnlySpan<float> w = _whh[l].AsSpan(r * H, H);
                float bias = _bhh[l][r];
                for (int b = 0; b < n; b++) gh[b * g + r] = TensorPrimitives.Dot(w, states[b].H[l]) + bias;
            }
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
        for (int v = 0; v < V; v++)
        {
            ReadOnlySpan<float> w = _wout.AsSpan(v * H, H);
            for (int b = 0; b < n; b++) logp[b * V + v] = TensorPrimitives.Dot(w, states[b].H[_layers - 1]) + _bout[v];
        }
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

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));
}
