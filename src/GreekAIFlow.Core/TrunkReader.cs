using System.Diagnostics;

namespace GreekAIFlow;

/// <summary>
/// What CC1's and CC2's fix heads share: the trunk (the keyboard model) and its states over the text being typed,
/// kept between questions, and the time each question may take.
/// </summary>
public abstract class TrunkReader
{
    protected readonly CharModel _trunk;
    public CharModel Trunk => _trunk;

    protected TrunkReader(CharModel trunk) { _trunk = trunk; }

    // ------------------------------------------------------------------ trunk states, reused while typing goes on
    // The engine asks about a few words of text at a time, cut a little further on each time. The trunk's states of
    // the last text read are kept: when the new text starts with a piece that ended the last one, those states (read
    // with more text before them) are reused and only what follows is read.
    private string _cacheText = "";
    private float[][] _cacheH = [];
    private CharModel.State? _cacheEnd;

    /// <summary>Reuse only a piece at least this long, so a common short piece ("και ") is not taken for the same text.</summary>
    private const int MinReuse = 12;

    /// <summary>Characters the trunk has read (for the speed tests).</summary>
    public long CharsRead { get; private set; }

    /// <summary>Reuse the trunk states of the last text read (off: every question is read from its start).</summary>
    public bool ReuseStates { get; set; } = true;

    /// <summary>
    /// Most time one question may take (0: no limit). The app asks inside the keyboard hook, where Windows stops
    /// waiting after a while; past this the word stays as typed. What was read is kept, so the next question goes on
    /// from there.
    /// </summary>
    public double BudgetMs { get; set; }
    /// <summary>Most time all the questions of one key may take together (0: no limit): a word end can ask three.</summary>
    public double KeyBudgetMs { get; set; }
    private long _keyDeadline = long.MaxValue;

    public void NewKey() =>
        _keyDeadline = KeyBudgetMs > 0 ? Stopwatch.GetTimestamp() + (long)(KeyBudgetMs * Stopwatch.Frequency / 1000) : long.MaxValue;

    /// <summary>Questions left unanswered for want of time.</summary>
    public long Dropped { get; protected set; }

    /// <summary>Top-layer trunk states for every character of x (x[0] is the newline); entries before
    /// <paramref name="need"/> may be left null. Null when the deadline passed first.</summary>
    protected float[][]? States(string x, int need, long deadline)
    {
        var h = new float[x.Length][];
        int from = 0;
        CharModel.State s;
        // the longest end of the last text read that appears in x starting at or before `need`
        int bestO = 0, bestQ = -1;
        if (_cacheEnd != null && ReuseStates)
        {
            string c = _cacheText;
            for (int o = Math.Min(c.Length, x.Length); o >= MinReuse && bestQ < 0; o--)
            {
                int q = x.IndexOf(c[^o..], StringComparison.Ordinal);
                if (q >= 0 && q <= need) { bestO = o; bestQ = q; }
            }
        }
        if (bestQ >= 0)
        {
            for (int i = 0; i < bestO; i++) h[bestQ + i] = _cacheH[_cacheH.Length - bestO + i];
            s = _cacheEnd!.Clone();
            from = bestQ + bestO;
        }
        else
        {
            s = _trunk.Start();
            h[0] = (float[])s.H[^1].Clone();
            from = 1;
        }
        int stop = x.Length;
        for (int i = from; i < x.Length; i++)
        {
            if (Stopwatch.GetTimestamp() > deadline) { stop = i; break; }
            _trunk.Advance(s, _trunk.Id(x[i]));
            h[i] = (float[])s.H[^1].Clone();
            CharsRead++;
        }
        int first = Array.FindIndex(h, v => v != null);
        _cacheText = x[first..stop];   // out of time: what was read is kept for the next question
        _cacheH = h[first..stop];
        _cacheEnd = s;
        return stop == x.Length ? h : null;
    }

    /// <summary>Forget the text read so far (a new text field, or the tests).</summary>
    public void Reset() { _cacheText = ""; _cacheH = []; _cacheEnd = null; }


    /// <summary>When the question now being asked must be answered by (<see cref="BudgetMs"/>, <see cref="KeyBudgetMs"/>).</summary>
    protected long Deadline() => Math.Min(_keyDeadline,
        BudgetMs > 0 ? Stopwatch.GetTimestamp() + (long)(BudgetMs * Stopwatch.Frequency / 1000) : long.MaxValue);
}
