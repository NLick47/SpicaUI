namespace Spica.Abstractions;

public readonly record struct TextStyle
{
    public Color Color { get; init; }
    public float Scale { get; init; }
    public float AlignX { get; init; }

    public float LineSpacing { get; init; }

    // 关闭按矩形宽度自动折行（显式 \n 仍换行）；溢出交给外层 Clip，跑马灯/单行裁切不必再塞超宽矩形。
    public bool NoWrap { get; init; }

    public float LetterSpacing { get; init; }

    public float AlignY { get; init; }

    public bool Underline { get; init; }
    public bool Strike { get; init; }

    public bool Bold { get; init; }
    public bool Italic { get; init; }

    public Color ShadowColor { get; init; }
    public float ShadowOffsetX { get; init; }
    public float ShadowOffsetY { get; init; }
    public Color OutlineColor { get; init; }
    public float OutlineWidth { get; init; }

    public float Zoom { get; init; }

    public static readonly TextStyle Default = new()
    {
        Color = Color.White,
        Scale = 1f,
        AlignX = 0f,
        LineSpacing = 1f,
        LetterSpacing = 0f,
        AlignY = 0f,
        ShadowColor = default,
        ShadowOffsetX = 0f,
        ShadowOffsetY = 0f,
    };
}

public readonly record struct BoxStyle
{
    public Color Fill { get; init; }
    public Color Border { get; init; }
    public float BorderWidth { get; init; }
    public float Radius { get; init; }
    public float Padding { get; init; }

    public Gradient? Gradient { get; init; }

    public static readonly BoxStyle Default = new()
    {
        Fill = new Color(30, 34, 42, 230),
        Border = new Color(90, 100, 120, 255),
        BorderWidth = 1f,
        Radius = 4f,
        Padding = 8f,
    };
}

public readonly struct Gradient
{
    public readonly Color From;
    public readonly Color To;
    public readonly float DirX;
    public readonly float DirY;

    public Gradient(Color from, Color to, float dirX, float dirY)
    {
        From = from;
        To = to;
        DirX = dirX;
        DirY = dirY;
    }

    public static Gradient Vertical(Color top, Color bottom) => new(top, bottom, 0f, 1f);
    public static Gradient Horizontal(Color left, Color right) => new(left, right, 1f, 0f);
    public static Gradient Diagonal(Color from, Color to) => new(from, to, 1f, 1f);

    public Color At(float u, float v)
    {
        float norm = System.Math.Abs(DirX) + System.Math.Abs(DirY);
        if (norm < 1e-6f) return From;
        float t = ((u - 0.5f) * DirX + (v - 0.5f) * DirY) / norm + 0.5f;
        return Color.Lerp(From, To, t);
    }

    public void Corners(out Color tl, out Color tr, out Color br, out Color bl)
    {
        tl = At(0f, 0f);
        tr = At(1f, 0f);
        br = At(1f, 1f);
        bl = At(0f, 1f);
    }

    public static Gradient Lerp(in Gradient a, in Gradient b, float t) => new(
        Color.Lerp(a.From, b.From, t),
        Color.Lerp(a.To, b.To, t),
        a.DirX + (b.DirX - a.DirX) * t,
        a.DirY + (b.DirY - a.DirY) * t);
}

public readonly struct GradientStop
{
    public readonly float Position;
    public readonly Color Color;

    public GradientStop(float position, in Color color)
    {
        Position = position;
        Color = color;
    }
}

public static class GradientStops
{
    /// <summary>按位置升序采样多段渐变；t 超出两端取端点色</summary>
    public static Color Sample(System.ReadOnlySpan<GradientStop> stops, float t)
    {
        if (stops.IsEmpty) return Color.Transparent;
        if (stops.Length == 1) return stops[0].Color;
        if (t <= stops[0].Position) return stops[0].Color;
        int last = stops.Length - 1;
        if (t >= stops[last].Position) return stops[last].Color;
        for (int i = 1; i <= last; i++)
        {
            if (t > stops[i].Position) continue;
            float span = stops[i].Position - stops[i - 1].Position;
            float k = span > 1e-5f ? (t - stops[i - 1].Position) / span : 1f;
            return Color.Lerp(stops[i - 1].Color, stops[i].Color, k);
        }
        return stops[last].Color;
    }
}
