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

    /// <summary>
    /// Row r times each of many vectors: dst[b * stride + r] = row · x[b] + bias. With 8-bit weights and AVX2, four
    /// vectors share each load of the weights, which makes a batch several times cheaper than one <see cref="Dot(int, float[], short[])"/> each.
    /// </summary>
    public void RowTimes(int r, IReadOnlyList<float[]> x, short[]?[] xq, float[] dst, int stride, float bias)
    {
        int n = x.Count, b = 0;
        if (_q != null && Avx2.IsSupported && Cols >= 16)
        {
            ref sbyte w = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_q), r * Cols);
            float scale = _rowScale![r];
            for (; b + 4 <= n; b += 4)
            {
                ref short a0 = ref MemoryMarshal.GetArrayDataReference(xq[b]!);
                ref short a1 = ref MemoryMarshal.GetArrayDataReference(xq[b + 1]!);
                ref short a2 = ref MemoryMarshal.GetArrayDataReference(xq[b + 2]!);
                ref short a3 = ref MemoryMarshal.GetArrayDataReference(xq[b + 3]!);
                Vector256<int> s0 = Vector256<int>.Zero, s1 = Vector256<int>.Zero, s2 = Vector256<int>.Zero, s3 = Vector256<int>.Zero;
                int i = 0;
                for (; i + 16 <= Cols; i += 16)
                {
                    Vector256<short> v = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref w, (nuint)i));
                    s0 = Avx2.Add(s0, Avx2.MultiplyAddAdjacent(v, Vector256.LoadUnsafe(ref a0, (nuint)i)));
                    s1 = Avx2.Add(s1, Avx2.MultiplyAddAdjacent(v, Vector256.LoadUnsafe(ref a1, (nuint)i)));
                    s2 = Avx2.Add(s2, Avx2.MultiplyAddAdjacent(v, Vector256.LoadUnsafe(ref a2, (nuint)i)));
                    s3 = Avx2.Add(s3, Avx2.MultiplyAddAdjacent(v, Vector256.LoadUnsafe(ref a3, (nuint)i)));
                }
                int t0 = Vector256.Sum(s0), t1 = Vector256.Sum(s1), t2 = Vector256.Sum(s2), t3 = Vector256.Sum(s3);
                for (; i < Cols; i++)
                {
                    int v = Unsafe.Add(ref w, i);
                    t0 += v * Unsafe.Add(ref a0, i); t1 += v * Unsafe.Add(ref a1, i);
                    t2 += v * Unsafe.Add(ref a2, i); t3 += v * Unsafe.Add(ref a3, i);
                }
                dst[b * stride + r] = t0 * scale + bias;
                dst[(b + 1) * stride + r] = t1 * scale + bias;
                dst[(b + 2) * stride + r] = t2 * scale + bias;
                dst[(b + 3) * stride + r] = t3 * scale + bias;
            }
        }
        else if (_q != null && Native.Avx2 && Cols >= 16)
        {
            ref sbyte w = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_q), r * Cols);
            float scale = _rowScale![r];
            Span<int> t = stackalloc int[4];
            for (; b + 4 <= n; b += 4)
            {
                Native.gaf_dot4(ref w, ref MemoryMarshal.GetArrayDataReference(xq[b]!), ref MemoryMarshal.GetArrayDataReference(xq[b + 1]!),
                    ref MemoryMarshal.GetArrayDataReference(xq[b + 2]!), ref MemoryMarshal.GetArrayDataReference(xq[b + 3]!),
                    Cols, ref MemoryMarshal.GetReference(t));
                for (int k = 0; k < 4; k++) dst[(b + k) * stride + r] = t[k] * scale + bias;
            }
        }
        for (; b < n; b++) dst[b * stride + r] = Dot(r, x[b], xq[b]) + bias;
    }

    private static int DotInt8(sbyte[] w, int offset, ReadOnlySpan<short> a, int n)
    {
        ref sbyte wr = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(w), offset);
        ref short ar = ref MemoryMarshal.GetReference(a);
        if (!Avx2.IsSupported && n >= 32 && Native.Avx2) return Native.gaf_dot(ref wr, ref ar, n);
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

    /// <summary>Row r times x the plain way, to check the fast ways against (<see cref="FastMath.Mismatches"/>).</summary>
    internal float Plain(int r, short[] xq)
    {
        int sum = 0;
        for (int c = 0; c < Cols; c++) sum += _q![r * Cols + c] * xq[c];
        return sum * _rowScale![r];
    }

    // The released app is built for any 64-bit PC, and in such a build .NET cannot use AVX2 (Avx2.IsSupported is
    // false there, whatever the processor). So the two loops above also exist in C (native/gafmath_avx2.c), linked
    // into the exe, which asks the processor once. Without that code (another build of this library) it stays false.
    internal static class Native
    {
        public static readonly bool Avx2 = Ask();

        private static bool Ask()
        {
            try { return gaf_has_avx2() != 0; }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }

        [DllImport("gafmath")] private static extern int gaf_has_avx2();
        [DllImport("gafmath"), SuppressGCTransition] public static extern int gaf_dot(ref sbyte w, ref short a, int n);
        [DllImport("gafmath"), SuppressGCTransition]
        public static extern void gaf_dot4(ref sbyte w, ref short a0, ref short a1, ref short a2, ref short a3, int n, ref int sums);
    }
}

/// <summary>Which fast math this build and processor use, and a check of it, for the app's self-test.</summary>
public static class FastMath
{
    /// <summary>True when the model's math runs on AVX2, through .NET or through the linked C code.</summary>
    public static bool UsesAvx2 => Avx2.IsSupported || Matrix.Native.Avx2;

    /// <summary>The fast math against a plain loop, on random numbers of many lengths. The number of answers that differ.</summary>
    public static int Mismatches()
    {
        var random = new Random(1);
        float Next() => (float)(random.NextDouble() * 2 - 1);
        int wrong = 0;
        foreach (int cols in new[] { 1, 7, 8, 9, 15, 16, 17, 31, 32, 33, 47, 48, 63, 64, 65, 100, 512, 1024, 1055 })
            for (int round = 0; round < 3; round++)
            {
                const int rows = 3, many = 9;
                var w = new float[rows * cols];
                for (int i = 0; i < w.Length; i++) w[i] = Next();
                var matrix = new Matrix(w, rows, cols, int8: true);
                var x = new float[many][];
                var xq = new short[]?[many];
                for (int b = 0; b < many; b++)
                {
                    x[b] = new float[cols];
                    // The last round at the ends of the range, where the whole-number sums are largest.
                    for (int i = 0; i < cols; i++) x[b][i] = round == 2 ? (random.Next(2) == 0 ? -1f : 1f) : Next();
                    xq[b] = new short[cols];
                    Matrix.Quantize(x[b], xq[b]!);
                }
                foreach (int n in new[] { 1, 3, 4, 5, 8, many })
                {
                    var got = new float[many * rows];
                    for (int r = 0; r < rows; r++) matrix.RowTimes(r, x[..n], xq, got, rows, 0f);
                    for (int b = 0; b < n; b++)
                        for (int r = 0; r < rows; r++)
                            if (got[b * rows + r] != matrix.Plain(r, xq[b]!)) wrong++;
                }
                for (int b = 0; b < many; b++)
                    for (int r = 0; r < rows; r++)
                        if (matrix.Dot(r, x[b], xq[b]) != matrix.Plain(r, xq[b]!)) wrong++;
            }
        return wrong;
    }
}
