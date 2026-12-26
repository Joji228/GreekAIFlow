// The model's two hottest loops with AVX2, linked into the app (src/GreekAIFlow.Core/Matrix.cs calls them only
// after gaf_has_avx2). They give exactly the same whole-number sums as the C# loops they stand in for.
#include <immintrin.h>

static int sum8(__m256i v)
{
    __m128i s = _mm_add_epi32(_mm256_castsi256_si128(v), _mm256_extracti128_si256(v, 1));
    s = _mm_add_epi32(s, _mm_shuffle_epi32(s, 0x4E));
    return _mm_cvtsi128_si32(_mm_add_epi32(s, _mm_shuffle_epi32(s, 0xB1)));
}

#define LOAD16(p) _mm256_loadu_si256((const __m256i *)(p))
#define WIDEN(p)  _mm256_cvtepi8_epi16(_mm_loadu_si128((const __m128i *)(p)))

// Sum of w[i] * a[i] for i < n: 8-bit weights times 16-bit values.
int gaf_dot(const signed char *w, const short *a, int n)
{
    __m256i s0 = _mm256_setzero_si256(), s1 = _mm256_setzero_si256();
    int i = 0;
    for (; i + 32 <= n; i += 32)
    {
        s0 = _mm256_add_epi32(s0, _mm256_madd_epi16(WIDEN(w + i), LOAD16(a + i)));
        s1 = _mm256_add_epi32(s1, _mm256_madd_epi16(WIDEN(w + i + 16), LOAD16(a + i + 16)));
    }
    unsigned sum = (unsigned)sum8(_mm256_add_epi32(s0, s1));
    for (; i < n; i++) sum += (unsigned)(w[i] * a[i]);
    _mm256_zeroupper();
    return (int)sum;
}

// The same row of weights times four vectors at once: the weights are read from memory once for all four.
void gaf_dot4(const signed char *w, const short *a0, const short *a1, const short *a2, const short *a3, int n, int *out)
{
    __m256i s0 = _mm256_setzero_si256(), s1 = _mm256_setzero_si256(), s2 = _mm256_setzero_si256(), s3 = _mm256_setzero_si256();
    int i = 0;
    for (; i + 16 <= n; i += 16)
    {
        __m256i v = WIDEN(w + i);
        s0 = _mm256_add_epi32(s0, _mm256_madd_epi16(v, LOAD16(a0 + i)));
        s1 = _mm256_add_epi32(s1, _mm256_madd_epi16(v, LOAD16(a1 + i)));
        s2 = _mm256_add_epi32(s2, _mm256_madd_epi16(v, LOAD16(a2 + i)));
        s3 = _mm256_add_epi32(s3, _mm256_madd_epi16(v, LOAD16(a3 + i)));
    }
    unsigned t0 = (unsigned)sum8(s0), t1 = (unsigned)sum8(s1), t2 = (unsigned)sum8(s2), t3 = (unsigned)sum8(s3);
    for (; i < n; i++)
    {
        int v = w[i];
        t0 += (unsigned)(v * a0[i]); t1 += (unsigned)(v * a1[i]);
        t2 += (unsigned)(v * a2[i]); t3 += (unsigned)(v * a3[i]);
    }
    out[0] = (int)t0; out[1] = (int)t1; out[2] = (int)t2; out[3] = (int)t3;
    _mm256_zeroupper();
}
