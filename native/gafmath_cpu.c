// Whether this processor, and Windows on it, can run the AVX2 code in gafmath_avx2.c.
// Compiled without /arch:AVX2, so this file itself runs on any 64-bit PC.
#ifdef _MSC_VER
#include <intrin.h>
static void cpuid(int leaf, int r[4]) { __cpuidex(r, leaf, 0); }
static unsigned long long xcr0(void) { return _xgetbv(0); }
#else
#include <cpuid.h>
static void cpuid(int leaf, int r[4]) { __cpuid_count(leaf, 0, r[0], r[1], r[2], r[3]); }
static unsigned long long xcr0(void)
{
    unsigned lo, hi;
    __asm__ volatile("xgetbv" : "=a"(lo), "=d"(hi) : "c"(0));
    return ((unsigned long long)hi << 32) | lo;
}
#endif

int gaf_has_avx2(void)
{
    int r[4];
    cpuid(0, r);
    if (r[0] < 7) return 0;
    cpuid(1, r);
    if (!(r[2] & (1 << 27)) || !(r[2] & (1 << 28))) return 0;   // OSXSAVE, AVX
    if ((xcr0() & 6) != 6) return 0;                            // the system saves the 256-bit registers
    cpuid(7, r);
    return (r[1] >> 5) & 1;                                     // AVX2
}
