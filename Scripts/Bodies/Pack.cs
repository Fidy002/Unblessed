using System;
using System.Buffers.Binary;
using Godot;

namespace Unblessed;

/// Ways as the engine keeps them inside its meshes: four bytes each.
public static class Pack
{
    static Vector2 Fold(Vector3 n)
    {
        n /= Mathf.Max(Mathf.Abs(n.X) + Mathf.Abs(n.Y) + Mathf.Abs(n.Z), 1e-9f);
        Vector2 o = n.Z >= 0f ? new Vector2(n.X, n.Y) : new Vector2((1f - Mathf.Abs(n.Y)) * (n.X >= 0f ? 1f : -1f), (1f - Mathf.Abs(n.X)) * (n.Y >= 0f ? 1f : -1f));
        return o * 0.5f + Vector2.One * 0.5f;
    }

    static void Write(byte[] into, int at, Vector2 v)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(into.AsSpan(at), (ushort)Mathf.Clamp(v.X * 65535f, 0f, 65535f));
        BinaryPrimitives.WriteUInt16LittleEndian(into.AsSpan(at + 2), (ushort)Mathf.Clamp(v.Y * 65535f, 0f, 65535f));
    }

    public static void Normal(byte[] into, int at, Vector3 n) => Write(into, at, Fold(n));

    public static void Tangent(byte[] into, int at, Vector3 t, float side)
    {
        Vector2 v = Fold(t);
        v.Y = Mathf.Max(v.Y, 1f / 32767f) * 0.5f + 0.5f;
        if (side < 0f) v.Y = 1f - v.Y;
        Write(into, at, v);
    }
}
