namespace Spica.Abstractions;

public readonly struct Color : System.IEquatable<Color>
{
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
    public readonly byte A;

    public Color(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public static Color Rgb(byte r, byte g, byte b) => new(r, g, b);

    public static readonly Color White = new(255, 255, 255);
    public static readonly Color Black = new(0, 0, 0);
    public static readonly Color Transparent = new(0, 0, 0, 0);

    public Color WithAlpha(float alpha)
    {
        int a = (int)(alpha * 255f + 0.5f);
        if (a < 0) a = 0;
        else if (a > 255) a = 255;
        return new Color(R, G, B, (byte)a);
    }

    public Color MultiplyAlpha(float factor)
    {
        if (factor < 0f) factor = 0f;
        return WithAlpha(A / 255f * factor);
    }

    public static Color Lerp(in Color a, in Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        if (a.A == b.A)
        {
            return new Color(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t),
                a.A);
        }
        // 透明度不同时按预乘 alpha 插值，否则透明淡入的中间帧会把 RGB 拉向黑色
        float aA = a.A * (1f - t);
        float bA = b.A * t;
        float outA = aA + bA;
        if (outA <= 0.0001f) return Transparent;
        float inv = 1f / outA;
        return new Color(
            (byte)((a.R * aA + b.R * bA) * inv + 0.5f),
            (byte)((a.G * aA + b.G * bA) * inv + 0.5f),
            (byte)((a.B * aA + b.B * bA) * inv + 0.5f),
            (byte)(outA + 0.5f));
    }

    public Color Multiply(in Color other) => new(
        (byte)(R * other.R / 255),
        (byte)(G * other.G / 255),
        (byte)(B * other.B / 255),
        (byte)(A * other.A / 255));

    public void ToFloats(out float r, out float g, out float b, out float a)
    {
        r = R * (1f / 255f);
        g = G * (1f / 255f);
        b = B * (1f / 255f);
        a = A * (1f / 255f);
    }

    public bool Equals(Color other) => R == other.R && G == other.G && B == other.B && A == other.A;
    public override bool Equals(object? obj) => obj is Color c && Equals(c);
    public override int GetHashCode() => System.HashCode.Combine(R, G, B, A);
    public static bool operator ==(Color a, Color b) => a.Equals(b);
    public static bool operator !=(Color a, Color b) => !a.Equals(b);

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}
