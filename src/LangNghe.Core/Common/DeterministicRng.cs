namespace LangNghe.Core.Common;

/// <summary>
/// Deterministic xorshift128+ PRNG with explicit state snapshot and Clone support
/// for exact replay determinism and Monte Carlo simulation.
/// </summary>
public sealed class DeterministicRng : IRng
{
    private ulong _s0;
    private ulong _s1;

    public DeterministicRng(int seed)
        : this((ulong)seed)
    {
    }

    public DeterministicRng(ulong seed)
    {
        ulong z = seed == 0UL ? 0x9E3779B97F4A7C15UL : seed;
        _s0 = SplitMix64(ref z);
        _s1 = SplitMix64(ref z);
        if (_s0 == 0UL && _s1 == 0UL)
        {
            _s0 = 0x9E3779B97F4A7C15UL;
            _s1 = 0xBF58476D1CE4E5B9UL;
        }
    }

    private DeterministicRng(ulong s0, ulong s1)
    {
        _s0 = s0;
        _s1 = s1;
    }

    public ulong State0 => _s0;
    public ulong State1 => _s1;

    public static DeterministicRng FromState(ulong s0, ulong s1)
    {
        if (s0 == 0UL && s1 == 0UL)
        {
            throw new ArgumentException("PRNG state cannot be all zeros.");
        }

        return new DeterministicRng(s0, s1);
    }

    public int Next(int maxExclusive)
    {
        if (maxExclusive <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be positive.");
        }

        ulong value = NextUInt64();
        return (int)(value % (ulong)maxExclusive);
    }

    public int Next(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
        }

        int range = maxExclusive - minInclusive;
        return minInclusive + Next(range);
    }

    public IRng Clone() => new DeterministicRng(_s0, _s1);

    private ulong NextUInt64()
    {
        ulong s1 = _s0;
        ulong s0 = _s1;
        _s0 = s0;
        s1 ^= s1 << 23;
        _s1 = s1 ^ s0 ^ (s1 >> 17) ^ (s0 >> 26);
        return _s1 + s0;
    }

    private static ulong SplitMix64(ref ulong state)
    {
        ulong z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
