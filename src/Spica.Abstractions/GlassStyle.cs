namespace Spica.Abstractions;

public readonly record struct GlassStyle
{
    public Color Tint { get; init; }
    public Color TintTop { get; init; }
    public Color Highlight { get; init; }
    public Color Border { get; init; }
    public Color Shadow { get; init; }
    public float Radius { get; init; }
    public float BorderWidth { get; init; }

    public static GlassStyle Dark => new()
    {
        Tint = new Color(30, 34, 44, 150),
        TintTop = new Color(255, 255, 255, 26),
        Highlight = new Color(255, 255, 255, 40),
        Border = new Color(255, 255, 255, 54),
        Shadow = new Color(0, 0, 0, 60),
        Radius = 14f,
        BorderWidth = 1f,
    };

    public static GlassStyle Light => new()
    {
        Tint = new Color(255, 255, 255, 220),
        TintTop = new Color(255, 255, 255, 120),
        Highlight = new Color(255, 255, 255, 160),
        Border = new Color(255, 255, 255, 220),
        Shadow = new Color(20, 28, 44, 26),
        Radius = 14f,
        BorderWidth = 1f,
    };
}
