using Godot;
namespace Unblessed;

/// Small deterministic generator. Host and clients must build the same warlord from the same seed,
/// so this does not rely on System.Random or Random.
public struct Rng
{
    uint state;

    public Rng(int seed)
    {
        // Scramble so neighbouring seeds do not give neighbouring warlords.
        uint x = unchecked((uint)seed + 0x9E3779B9u);
        x = unchecked((x ^ (x >> 16)) * 0x85EBCA6Bu);
        x = unchecked((x ^ (x >> 13)) * 0xC2B2AE35u);
        x ^= x >> 16;
        state = x == 0 ? 1u : x;
    }

    uint Next()
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }

    public float Value => (Next() >> 8) / 16777216f;
    public float Range(float min, float max) => min + (max - min) * Value;
    public int Range(int minInclusive, int maxExclusive) =>
        minInclusive + (int)(Next() % (uint)(maxExclusive - minInclusive));
    public bool Chance(float probability) => Value < probability;
    public T Pick<T>(T[] options) => options[Range(0, options.Length)];
}
