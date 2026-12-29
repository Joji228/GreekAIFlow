using System.Text;

namespace GreekAIFlow;

/// <summary>
/// Which Greek words exist: a Bloom filter over every word seen a few times in the Greek Wikipedia
/// (tools/make_word_list.py writes it). A listed word is always found; about 1 in 300 words that are not listed is
/// found too. No text can be read back from it.
/// </summary>
public sealed class WordList
{
    private readonly byte[] _bits;
    private readonly uint _size;
    private readonly int _hashes;

    /// <summary>How many words went in.</summary>
    public int Count { get; }

    private WordList(byte[] bits, uint size, int hashes, int count) =>
        (_bits, _size, _hashes, Count) = (bits, size, hashes, count);

    public static WordList Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    public static WordList Load(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (r.ReadUInt32() != 0x57464147 || r.ReadUInt32() != 1) throw new InvalidDataException("Not a word list."); // "GAFW"
        uint size = r.ReadUInt32();
        int hashes = (int)r.ReadUInt32(), count = (int)r.ReadUInt32();
        byte[] bits = r.ReadBytes((int)(size / 8));
        if (size == 0 || size % 8 != 0 || bits.Length != size / 8) throw new InvalidDataException("The word list is cut short.");
        return new WordList(bits, size, hashes, count);
    }

    /// <summary>Whether the word is in the list, in any capitals.</summary>
    public bool Contains(string word)
    {
        string low = word.ToLowerInvariant();
        // A final Σ lowers to σ here; the list writes it ς.
        return Has(low) || low.EndsWith('σ') && Has(low[..^1] + 'ς');
    }

    private bool Has(string word)
    {
        ulong h = 14695981039346656037;
        foreach (char c in word) h = (h ^ c) * 1099511628211;
        h = (h ^ (h >> 33)) * 0xff51afd7ed558ccd;
        h = (h ^ (h >> 33)) * 0xc4ceb9fe1a85ec53;
        h ^= h >> 33;
        ulong a = (uint)h, b = (h >> 32) | 1;
        for (int i = 0; i < _hashes; i++)
        {
            ulong j = (a + (ulong)i * b) % _size;
            if ((_bits[j >> 3] & (1 << (int)(j & 7))) == 0) return false;
        }
        return true;
    }
}
