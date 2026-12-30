using System;

namespace Unblessed;

/// What a player has made of his hero: for every slot the part. All zero is the hero as he was made.
/// Small enough to send as it is. What the numbers mean, Wardrobe knows.
public struct Look : IEquatable<Look>
{
    public const int Places = 24;

    ulong a, b, c; // eight places each

    public int this[Slot slot]
    {
        readonly get => (int)(((int)slot < 8 ? a : (int)slot < 16 ? b : c) >> ((int)slot % 8 * 8) & 0xFF);
        set
        {
            int place = (int)slot, shift = place % 8 * 8;
            if (place >= Places) throw new ArgumentOutOfRangeException(nameof(slot));
            ulong mask = 0xFFUL << shift, bits = (ulong)(byte)value << shift;
            if (place < 8) a = a & ~mask | bits;
            else if (place < 16) b = b & ~mask | bits;
            else c = c & ~mask | bits;
        }
    }

    /// For the way over the network.
    public readonly long[] Told => new[] { (long)a, (long)b, (long)c };
    public static Look From(long[] told) => told.Length < 3 ? default : new Look { a = (ulong)told[0], b = (ulong)told[1], c = (ulong)told[2] };

    public readonly bool Equals(Look other) => a == other.a && b == other.b && c == other.c;
    public override readonly bool Equals(object other) => other is Look look && Equals(look);
    public override readonly int GetHashCode() => HashCode.Combine(a, b, c);
}
