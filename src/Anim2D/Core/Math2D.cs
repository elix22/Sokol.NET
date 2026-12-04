using System;
using System.Runtime.CompilerServices;

namespace Anim2D
{
    /// <summary>A colour with straight (not premultiplied) components in 0..1.</summary>
    public struct Rgba : IEquatable<Rgba>
    {
        public float R, G, B, A;

        public Rgba(float r, float g, float b, float a = 1f) { R = r; G = g; B = b; A = a; }

        public static readonly Rgba White = new(1, 1, 1, 1);
        public static readonly Rgba Black = new(0, 0, 0, 1);
        public static readonly Rgba Clear = new(0, 0, 0, 0);

        public static Rgba operator *(Rgba x, Rgba y) => new(x.R * y.R, x.G * y.G, x.B * y.B, x.A * y.A);

        public static Rgba Lerp(Rgba a, Rgba b, float t) =>
            new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

        /// <summary>Packs to 0xAABBGGRR (byte order R, G, B, A in memory on little-endian).</summary>
        public readonly uint Pack()
        {
            uint r = (uint)(Math.Clamp(R, 0f, 1f) * 255f + 0.5f);
            uint g = (uint)(Math.Clamp(G, 0f, 1f) * 255f + 0.5f);
            uint b = (uint)(Math.Clamp(B, 0f, 1f) * 255f + 0.5f);
            uint a = (uint)(Math.Clamp(A, 0f, 1f) * 255f + 0.5f);
            return r | (g << 8) | (b << 16) | (a << 24);
        }

        /// <summary>Parses RRGGBB or RRGGBBAA (no leading #).</summary>
        public static Rgba FromHex(string hex)
        {
            if (hex.StartsWith('#')) hex = hex[1..];
            if (hex.Length != 6 && hex.Length != 8) throw new FormatException("colour must be RRGGBB or RRGGBBAA: " + hex);
            float P(int i) => Convert.ToInt32(hex.Substring(i, 2), 16) / 255f;
            return new Rgba(P(0), P(2), P(4), hex.Length == 8 ? P(6) : 1f);
        }

        public readonly string ToHex()
        {
            int C(float v) => (int)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
            return A >= 1f ? $"{C(R):x2}{C(G):x2}{C(B):x2}" : $"{C(R):x2}{C(G):x2}{C(B):x2}{C(A):x2}";
        }

        public readonly bool Equals(Rgba o) => R == o.R && G == o.G && B == o.B && A == o.A;
        public override readonly bool Equals(object? obj) => obj is Rgba o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(R, G, B, A);
        public override readonly string ToString() => ToHex();
    }

    internal static class M
    {
        public const float DegRad = MathF.PI / 180f;
        public const float RadDeg = 180f / MathF.PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Wraps an angle in degrees to (-180, 180].</summary>
        public static float WrapDeg(float d)
        {
            d %= 360f;
            if (d > 180f) d -= 360f;
            else if (d <= -180f) d += 360f;
            return d;
        }
    }
}
