namespace Spica.Abstractions;

public readonly struct MediaTone
{
    public readonly bool Light;
    public readonly Color Ink;
    public readonly Color InkDim;
    public readonly Color InkFaint;
    public readonly Color ChipFill;
    public readonly Color ChipBorder;
    public readonly Color Scrim;

    internal MediaTone(bool light, Color ink, Color inkDim, Color inkFaint,
        Color chipFill, Color chipBorder, Color scrim)
    {
        Light = light;
        Ink = ink;
        InkDim = inkDim;
        InkFaint = inkFaint;
        ChipFill = chipFill;
        ChipBorder = chipBorder;
        Scrim = scrim;
    }
}

// 任意底色上的文字/标签/遮罩配色：按亮度在浅底深字与深底白字之间切换
public static class ColorTone
{
    public static float Luminance(in Color color)
        => (color.R * 0.299f + color.G * 0.587f + color.B * 0.114f) / 255f;

    public static bool IsLight(in Color color) => Luminance(color) > 0.55f;

    public static MediaTone OnMedia(in Color background)
        => IsLight(background) ? Light : Dark;

    public static MediaTone Light { get; } = new(true,
        new Color(30, 30, 34),
        new Color(30, 30, 34, 178),
        new Color(30, 30, 34, 143),
        Color.White.WithAlpha(0.52f),
        new Color(30, 30, 34, 20),
        Color.Black.WithAlpha(0.44f));

    public static MediaTone Dark { get; } = new(false,
        Color.White,
        Color.White.WithAlpha(0.74f),
        Color.White.WithAlpha(0.58f),
        Color.White.WithAlpha(0.13f),
        Color.White.WithAlpha(0.16f),
        Color.Black.WithAlpha(0.44f));
}
