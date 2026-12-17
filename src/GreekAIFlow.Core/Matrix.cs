using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace GreekAIFlow;

/// <summary>
/// A weight matrix (rows × cols, row-major) that multiplies hidden states. Kept either as 32-bit floats or as
/// 8-bit whole numbers with one scale per row: a quarter of the memory, and faster, because reading the weights
/// from memory is what limits these models on a laptop CPU. Hidden states are always between -1 and 1 (a GRU's
/// output), so they are turned into 16-bit whole numbers with one fixed scale and lose almost nothing.
/// </summary>
internal sealed class Matrix
{
    public const float ActScale = 32767f;
    public readonly int Rows, Cols;
    private readonly float[]? _f;
    private readonly sbyte[]? _q;
    private readonly float[]? _rowScale;   // per row: (max |w| / 127) / ActScale

    public bool Int8 => _q != null;

    public Matrix(float[] w, int rows, int cols, bool int8)
    {
        Rows = rows; Cols = cols;
        if (!int8) { _f = w; return; }
        _q = new sbyte[rows * cols];
        _rowScale = new float[rows];
        for (int r = 0; r < rows; r++)
        {
            ReadOnlySpan<float> row = w.AsSpan(r * cols, cols);
            float max = TensorPrimitives.MaxMagnitude(row);
            max = Math.Abs(max);
            float s = max > 0 ? max / 127f : 1f;
            for (int c = 0; c < cols; c++) _q[r * cols + c] = (sbyte)Math.Clamp(MathF.Round(row[c] / s), -127, 127);
            _rowScale[r] = s / ActScale;
        }
    }

    /// <summary>A hidden state as 16-bit whole numbers, for <see cref="Dot"/> on an 8-bit matrix.</summary>
    public static void Quantize(ReadOnlySpan<float> x, short[] q)
    {
        for (int i = 0; i < x.Length; i++) q[i] = (short)Math.Clamp(MathF.Round(x[i] * ActScale), -32767, 32767);
    }

    /// <summary>Row r times x. <paramref name="xq"/> is x from <see cref="Quantize"/> (used only when 8-bit).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Dot(int r, float[] x, short[]? xq) =>
        _q == null ? TensorPrimitives.Dot(_f.AsSpan(r * Cols, Cols), x) : DotInt8(_q, r * Cols, xq, Cols) * _rowScale![r];

    /// <summary>Row r times x, for x a piece of a longer array (<paramref name="xq"/> its quantized copy when 8-bit).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Dot(int r, ReadOnlySpan<float> x, ReadOnlySpan<short> xq) =>
        _q == null ? TensorPrimitives.Dot(_f.AsSpan(r * Cols, Cols), x) : DotInt8(_q, r * Cols, xq, Cols) * _rowScale![r];

    public bool NeedsQuantized => _q != null;

    private static int DotInt8(sbyte[] w, int offset, ReadOnlySpan<short> a, int n)
    {
        ref sbyte wr = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(w), offset);
        ref short ar = ref MemoryMarshal.GetReference(a);
        int i = 0, sum = 0;
        if (Avx2.IsSupported && n >= 32)
        {
            Vector256<int> acc0 = Vector256<int>.Zero, acc1 = Vector256<int>.Zero;
            for (; i + 32 <= n; i += 32)
            {
                Vector256<short> w0 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref wr, (nuint)i));
                Vector256<short> w1 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref wr, (nuint)(i + 16)));
                acc0 = Avx2.Add(acc0, Avx2.MultiplyAddAdjacent(w0, Vector256.LoadUnsafe(ref ar, (nuint)i)));
                acc1 = Avx2.Add(acc1, Avx2.MultiplyAddAdjacent(w1, Vector256.LoadUnsafe(ref ar, (nuint)(i + 16))));
            }
            sum = Vector256.Sum(Avx2.Add(acc0, acc1));
        }
        else if (Sse41.IsSupported && n >= 8)
        {
            Vector128<int> acc = Vector128<int>.Zero;
            for (; i + 8 <= n; i += 8)
            {
                Vector128<sbyte> b = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<long>(ref Unsafe.As<sbyte, byte>(ref Unsafe.Add(ref wr, i)))).AsSByte();
                Vector128<short> w0 = Sse41.ConvertToVector128Int16(b);   // 8 bytes only: never reads past the row
                acc = Sse2.Add(acc, Sse2.MultiplyAddAdjacent(w0, Vector128.LoadUnsafe(ref ar, (nuint)i)));
            }
            sum = Vector128.Sum(acc);
        }
        for (; i < n; i++) sum += Unsafe.Add(ref wr, i) * Unsafe.Add(ref ar, i);
        return sum;
    }
}
