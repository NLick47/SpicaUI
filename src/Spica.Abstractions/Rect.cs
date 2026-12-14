using System;

namespace Spica.Abstractions;

public struct Rect : System.IEquatable<Rect>
{
    public float X;
    public float Y;
    public float W;
    public float H;

    public Rect(float x, float y, float w, float h)
    {
        X = x;
        Y = y;
        W = w;
        H = h;
    }

    public static Rect FromLtrb(float left, float top, float right, float bottom)
        => new(left, top, right - left, bottom - top);

    public readonly float Left => X;
    public readonly float Top => Y;
    public readonly float Right => X + W;
    public readonly float Bottom => Y + H;
    public readonly float CenterX => X + W * 0.5f;
    public readonly float CenterY => Y + H * 0.5f;

    public readonly bool IsEmpty => W <= 0f || H <= 0f;

    public readonly bool Contains(float px, float py)
        => px >= X && px < X + W && py >= Y && py < Y + H;

    public readonly Rect Deflate(float dx, float dy)
        => new(X + dx, Y + dy, W - dx * 2, H - dy * 2);

    public readonly Rect Inset(float left, float top, float right, float bottom)
        => new(X + left, Y + top, W - left - right, H - top - bottom);

    public readonly Rect Center(float w, float h)
        => new(CenterX - w * 0.5f, CenterY - h * 0.5f, w, h);

    public readonly Rect Take(float w, float h) => new(X, Y, w, h);

    public readonly Rect Slice(float dy, float h) => new(X, Y + dy, W, h);

    public readonly Rect LeftOf(float w, float gap = 0f) => new(X - gap - w, Y, w, H);
    public readonly Rect RightOf(float w, float gap = 0f) => new(Right + gap, Y, w, H);
    public readonly Rect Above(float h, float gap = 0f) => new(X, Y - gap - h, W, h);
    public readonly Rect Below(float h, float gap = 0f) => new(X, Bottom + gap, W, h);

    public readonly Rect Offset(float dx, float dy) => new(X + dx, Y + dy, W, H);

    public readonly Rect Scaled(float s)
    {
        float l = MathF.Floor(X * s + 0.5f);
        float t = MathF.Floor(Y * s + 0.5f);
        float r = MathF.Floor(Right * s + 0.5f);
        float b = MathF.Floor(Bottom * s + 0.5f);
        return FromLtrb(l, t, r, b);
    }

    public readonly Rect ScaledOut(float s)
        => FromLtrb(MathF.Floor(X * s), MathF.Floor(Y * s),
                    MathF.Ceiling(Right * s), MathF.Ceiling(Bottom * s));

    public static Rect Intersect(in Rect a, in Rect b)
    {
        float l = a.X > b.X ? a.X : b.X;
        float t = a.Y > b.Y ? a.Y : b.Y;
        float r = a.Right < b.Right ? a.Right : b.Right;
        float bo = a.Bottom < b.Bottom ? a.Bottom : b.Bottom;
        if (r <= l || bo <= t) return new Rect(l, t, 0, 0);
        return FromLtrb(l, t, r, bo);
    }

    public readonly bool Equals(Rect other) => X == other.X && Y == other.Y && W == other.W && H == other.H;
    public override readonly bool Equals(object? obj) => obj is Rect r && Equals(r);
    public override readonly int GetHashCode() => System.HashCode.Combine(X, Y, W, H);
    public static bool operator ==(Rect a, Rect b) => a.Equals(b);
    public static bool operator !=(Rect a, Rect b) => !a.Equals(b);

    public override readonly string ToString() => $"[{X},{Y} {W}x{H}]";
}
