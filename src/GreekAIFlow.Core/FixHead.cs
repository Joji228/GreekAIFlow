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
    private readonly LetterTagger _tagger;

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
    public long HeadParameters => _tagger.Parameters;

    private FixHead(CharModel trunk, Gafm.Contents file) : base(trunk)
    {
        _tagger = new LetterTagger(file.Tensors, file.Vocab, file.Config.GetProperty("hidden").GetInt32(), file.Config.GetProperty("head").GetInt32());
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
        var (f, g) = _tagger.Read(word, pa, pi, need);
        if (WholeWords)
        {
            // The whole word or nothing: CC1's labels are read one letter at a time, so a fix of several letters
            // (οι → η) can otherwise come out half made ("σποίτια"). Sure of the word = sure of every label in it.
            double joint = LetterTagger.Joint(pa, pi);
            f = joint >= need ? g : word;
            if (f == word && joint >= AccentSure && SpellRules.AddsAccentOnly(word, g)) f = g;
        }
        else if (f == word && AccentSure < need)
        {
            string accent = _tagger.Read(word, pa, pi, AccentSure).Fix;
            if (SpellRules.AddsAccentOnly(word, accent)) f = accent;
        }
        if (f.Length == 0 || !SpellRules.Allowed(text, start, end, f)) f = word;
        if (g.Length == 0 || !SpellRules.Allowed(text, start, end, g)) g = word;
        return (f, g);
    }

    /// <summary>Take a fix only as a whole word (see <see cref="Judge"/>).</summary>
    public bool WholeWords { get; set; }

    /// <summary>
    /// Action and insert probabilities for the place just before text[start..end) and for each of its characters
    /// (end - start + 1 rows each). The trunk reads a newline, the text, and a space if none follows the word; the
    /// fix head reads the window of tools/kaggle/cc1.py: the word before, the space, the word, the space after it.
    /// </summary>
    public (float[][] Act, float[][] Ins) LabelProbabilities(string text, int start, int end) =>
        LabelProbabilities(text, start, end, long.MaxValue) ?? throw new InvalidOperationException();

    private (float[][] Act, float[][] Ins)? LabelProbabilities(string text, int start, int end, long deadline)
    {
        var (x, a, e) = LetterTagger.Window(text, start, end);
        float[][]? h = States(x, a, deadline);
        if (h == null || Stopwatch.GetTimestamp() > deadline) return null;
        return _tagger.WordLabels(h, a, e, start, end);
    }
}
