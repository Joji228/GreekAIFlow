using System.Text;
using System.Text.Json;

namespace GreekAIFlow;

/// <summary>
/// A .gafm model file: "GAFM", an int32 format, an int32 header length, a UTF-8 JSON header (config, vocab, and the
/// tensors' names and shapes, in order), then every tensor's numbers in that order, little-endian. Format 1 keeps
/// them as 32-bit floats (gaf/export.py, gaf/spellexport.py); format 2 as 16-bit floats (gaf/cc1app.py).
/// </summary>
public static class Gafm
{
    public sealed record Contents(JsonElement Config, string[] Vocab, Dictionary<string, float[]> Tensors);

    public static Contents Read(Stream stream)
    {
        using BinaryReader r = new BinaryReader(stream);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GAFM") throw new InvalidDataException("not a Greek AI Flow model");
        int version = r.ReadInt32();
        if (version is not (1 or 2)) throw new InvalidDataException($"model format {version} not supported");
        using JsonDocument header = JsonDocument.Parse(r.ReadBytes(r.ReadInt32()));
        JsonElement config = header.RootElement.GetProperty("config").Clone();
        string[] vocab = header.RootElement.GetProperty("vocab").EnumerateArray().Select(v => v.GetString()!).ToArray();
        var tensors = new Dictionary<string, float[]>();
        int size = version == 1 ? 4 : 2;
        foreach (JsonElement t in header.RootElement.GetProperty("tensors").EnumerateArray())
        {
            int n = t.GetProperty("shape").EnumerateArray().Aggregate(1, (a, d) => a * d.GetInt32());
            byte[] bytes = r.ReadBytes(n * size);
            if (bytes.Length != n * size) throw new InvalidDataException("model file cut short");
            float[] data = new float[n];
            if (version == 1) Buffer.BlockCopy(bytes, 0, data, 0, bytes.Length);
            else
            {
                ReadOnlySpan<Half> half = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(bytes);
                for (int i = 0; i < n; i++) data[i] = (float)half[i];
            }
            tensors[t.GetProperty("name").GetString()!] = data;
        }
        return new Contents(config, vocab, tensors);
    }

    /// <summary>The config's "kind" ("spell", "cc1"), or "" for a plain keyboard model; null if not a model file.</summary>
    public static string? Kind(string path)
    {
        try
        {
            using Stream s = File.OpenRead(path);
            using BinaryReader r = new BinaryReader(s);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GAFM" || r.ReadInt32() is not (1 or 2)) return null;
            using JsonDocument header = JsonDocument.Parse(r.ReadBytes(r.ReadInt32()));
            return header.RootElement.GetProperty("config").TryGetProperty("kind", out JsonElement k) ? k.GetString() ?? "" : "";
        }
        catch (Exception) { return null; }
    }
}
