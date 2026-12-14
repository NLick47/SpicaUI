using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Demo;

internal static class GalleryTheme
{
    public static readonly TypeScale Type = TypeScale.Default;

    public static float ScaleFor(float size) => Type.ScaleFor(size);

    public const int AccentCount = 5;
    public const int MotionCount = 3;

    // 强调色深浅各一档；够亮的（绿、橙）用深色字，其余用白字
    private static readonly Color[] DarkAccents =
        [new(10, 132, 255), new(48, 209, 88), new(255, 159, 10), new(255, 55, 95), new(191, 90, 242)];
    private static readonly Color[] LightAccents =
        [new(0, 122, 255), new(52, 199, 89), new(255, 149, 0), new(255, 45, 85), new(175, 82, 222)];

    public static Color Accent(ColorScheme scheme, int index)
        => (scheme == ColorScheme.Light ? LightAccents : DarkAccents)[Math.Clamp(index, 0, AccentCount - 1)];

    public static Color Sidebar(ColorScheme scheme)
        => scheme == ColorScheme.Light ? new Color(229, 229, 235) : new Color(17, 17, 19);

    private static Palette DarkPalette(in Color accent) => Palette.Dark with
    {
        Background = new Color(21, 21, 23),
        Surface = new Color(30, 30, 33),
        SurfaceRaised = new Color(43, 43, 47),
        SurfaceHover = new Color(54, 54, 58),
        SurfaceActive = new Color(66, 66, 71),
        SurfaceSunken = new Color(16, 16, 18),
        Border = new Color(48, 48, 53),
        BorderStrong = new Color(74, 74, 80),
        Text = new Color(245, 245, 247),
        TextDim = new Color(152, 152, 160),
        TextDisabled = new Color(99, 99, 105),
        Accent = accent,
        AccentHover = Color.Lerp(accent, Color.White, 0.18f),
        AccentText = InkOn(accent),
        Danger = new Color(255, 69, 58),
        Warning = new Color(255, 214, 10),
        Success = new Color(48, 209, 88),
        Shadow = new Color(0, 0, 0, 110),
        Overlay = new Color(0, 0, 0, 140),
    };

    private static Palette LightPalette(in Color accent) => Palette.Light with
    {
        Background = new Color(240, 240, 245),
        Surface = new Color(255, 255, 255),
        SurfaceRaised = new Color(255, 255, 255),
        SurfaceHover = new Color(240, 240, 245),
        SurfaceActive = new Color(228, 228, 234),
        SurfaceSunken = new Color(236, 236, 241),
        Border = new Color(214, 214, 220),
        BorderStrong = new Color(176, 176, 184),
        Text = new Color(28, 28, 30),
        TextDim = new Color(110, 110, 116),
        TextDisabled = new Color(164, 164, 170),
        Accent = accent,
        AccentHover = Color.Lerp(accent, Color.White, 0.18f),
        AccentText = InkOn(accent),
        Danger = new Color(255, 59, 48),
        Warning = new Color(255, 149, 0),
        Success = new Color(52, 199, 89),
        Shadow = new Color(0, 0, 0, 36),
        Overlay = new Color(0, 0, 0, 90),
    };

    private static Color InkOn(in Color c)
    {
        float luma = (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;
        return luma > 0.6f ? new Color(18, 20, 22) : Color.White;
    }

    public static Theme Create(ColorScheme scheme, int accent, int motion)
    {
        bool light = scheme == ColorScheme.Light;

        // 没列出来的度量沿用框架默认值，留 0 会让滚轮不动、输入框没有光标
        var metrics = Metrics.Default with
        {
            FontSize = 14f,
            Spacing = 10f,
            Padding = 14f,
            PaddingX = 14f,
            PaddingY = 8f,
            Radius = 10f,
            RadiusSmall = 7f,
            BorderWidth = 1f,
            FocusRingWidth = 2f,
            ControlHeight = 34f,
            RowGap = 8f,
            ScrollBarWidth = 6f,
            ShadowSize = 16f,
            ShadowOffsetY = 4f,
        };

        var timing = motion switch
        {
            0 => Motion.Snappy,
            2 => Motion.Relaxed,
            _ => Motion.Default,
        };

        return Theme.From(light ? LightPalette(Accent(scheme, accent)) : DarkPalette(Accent(scheme, accent)),
            metrics, timing, light ? "Gallery Light" : "Gallery Dark", default, Type);
    }
}
