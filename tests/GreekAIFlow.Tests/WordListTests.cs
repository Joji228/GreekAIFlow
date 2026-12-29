using GreekAIFlow;
using Xunit;

namespace GreekAIFlow.Tests;

public class WordListTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");

    [Theory]
    [InlineData("και", true)]
    [InlineData("καλημέρα", true)]
    [InlineData("Καλημέρα", true)]                 // capitals do not matter
    [InlineData("ΛΌΓΟΣ", true)]                    // nor which sigma ends it
    [InlineData("αστθνομικούς", false)]            // typos
    [InlineData("τηλέφωοαρ", false)]
    public void KnowsGreekWords(string word, bool known) =>
        Assert.Equal(known, WordList.Load(Path.Combine(Data, "greek-words.gafw")).Contains(word));

    /// <summary>A list of eight bits, all set (every word is "listed") or all clear (none is).</summary>
    private static WordList Filled(byte bits)
    {
        var file = new MemoryStream();
        using (var w = new BinaryWriter(file, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            foreach (uint n in new uint[] { 0x57464147, 1, 8, 1, 0 }) w.Write(n);
            w.Write(bits);
        }
        file.Position = 0;
        return WordList.Load(file);
    }

    [Fact]
    public void AnUnlistedWordNeedsALesserLead()
    {
        var search = new TypoSearch(CharModel.Load(Path.Combine(Data, "parity.gafm"))) { PickerMargin = 2.0, UnknownMargin = 1.5 };
        Assert.Equal(2.0, search.MarginFor("καλημερα"));      // no list: every word alike
        search.Known = Filled(0xFF);
        Assert.Equal(2.0, search.MarginFor("καλημερα"));      // listed
        search.Known = Filled(0x00);
        Assert.Equal(1.5, search.MarginFor("καλημερα"));      // not listed: probably a typo
    }
}
