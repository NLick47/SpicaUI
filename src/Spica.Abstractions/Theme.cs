using System;

namespace Spica.Abstractions;

// 主题扩展：框架只定义通用 token，应用通过实现此接口携带自己的语义 token 并参与主题过渡。
// 同一个主题目录里的主题应使用同一扩展类型；过渡期间缺失或异构时保留非空一侧的扩展。
public interface IThemeExtension
{
    IThemeExtension Lerp(IThemeExtension other, float t);
}

public readonly record struct Palette
{
    public Color Background { get; init; }
    public Color Surface { get; init; }
    public Color SurfaceRaised { get; init; }
    public Color SurfaceSunken { get; init; }
    public Color SurfaceHover { get; init; }
    public Color SurfaceActive { get; init; }
    public Color Border { get; init; }
    public Color BorderStrong { get; init; }
    public Color Text { get; init; }
    public Color TextDim { get; init; }
    public Color TextDisabled { get; init; }
    public Color Accent { get; init; }
    public Color AccentHover { get; init; }
    public Color AccentText { get; init; }
    public Color Danger { get; init; }
    public Color Warning { get; init; }
    public Color Success { get; init; }
    public Color Shadow { get; init; }
    public Color Overlay { get; init; }

    public static readonly Palette Dark = new()
    {
        Background = new(12, 13, 17, 255),
        Surface = new(24, 27, 34, 245),
        SurfaceRaised = new(32, 36, 45, 250),
        SurfaceSunken = new(16, 18, 23, 255),
        SurfaceHover = new(40, 46, 58, 250),
        SurfaceActive = new(56, 68, 90, 255),
        Border = new(58, 64, 78, 255),
        BorderStrong = new(86, 95, 115, 255),
        Text = new(230, 234, 242, 255),
        TextDim = new(140, 148, 162, 255),
        TextDisabled = new(92, 98, 110, 255),
        Accent = new(96, 156, 255, 255),
        AccentHover = new(126, 178, 255, 255),
        AccentText = new(10, 14, 22, 255),
        Danger = new(238, 104, 104, 255),
        Warning = new(240, 184, 92, 255),
        Success = new(104, 208, 136, 255),
        Shadow = new(0, 0, 0, 96),
        Overlay = new(0, 0, 0, 140),
    };

    public static readonly Palette Light = new()
    {
        Background = new(246, 247, 250, 255),
        Surface = new(255, 255, 255, 250),
        SurfaceRaised = new(255, 255, 255, 255),
        SurfaceSunken = new(238, 240, 245, 255),
        SurfaceHover = new(238, 242, 250, 252),
        SurfaceActive = new(218, 228, 245, 255),
        Border = new(208, 214, 226, 255),
        BorderStrong = new(170, 178, 194, 255),
        Text = new(26, 30, 40, 255),
        TextDim = new(104, 112, 128, 255),
        TextDisabled = new(160, 166, 178, 255),
        Accent = new(44, 108, 224, 255),
        AccentHover = new(28, 90, 204, 255),
        AccentText = new(255, 255, 255, 255),
        Danger = new(210, 62, 62, 255),
        Warning = new(190, 130, 20, 255),
        Success = new(30, 148, 84, 255),
        Shadow = new(20, 28, 44, 40),
        Overlay = new(18, 22, 32, 110),
    };

    public static readonly Palette Midnight = new()
    {
        Background = new(8, 10, 20, 255),
        Surface = new(17, 21, 38, 246),
        SurfaceRaised = new(24, 30, 52, 250),
        SurfaceSunken = new(11, 14, 27, 255),
        SurfaceHover = new(32, 40, 68, 250),
        SurfaceActive = new(46, 58, 96, 255),
        Border = new(46, 54, 84, 255),
        BorderStrong = new(74, 86, 128, 255),
        Text = new(226, 232, 250, 255),
        TextDim = new(132, 144, 176, 255),
        TextDisabled = new(82, 92, 118, 255),
        Accent = new(120, 140, 255, 255),
        AccentHover = new(150, 166, 255, 255),
        AccentText = new(8, 10, 22, 255),
        Danger = new(240, 110, 130, 255),
        Warning = new(240, 190, 110, 255),
        Success = new(110, 214, 170, 255),
        Shadow = new(0, 0, 0, 120),
        Overlay = new(2, 4, 12, 160),
    };
}

public readonly record struct Metrics
{
    public float FontSize { get; init; }
    public float Spacing { get; init; }
    public float Padding { get; init; }
    public float PaddingX { get; init; }
    public float PaddingY { get; init; }
    public float Radius { get; init; }
    public float RadiusSmall { get; init; }
    public float BorderWidth { get; init; }
    public float FocusRingWidth { get; init; }
    public float ControlHeight { get; init; }
    public float RowGap { get; init; }
    public float ScrollBarWidth { get; init; }
    public float ShadowSize { get; init; }
    public float ShadowOffsetY { get; init; }
    public float DragThreshold { get; init; }

    public float CheckboxSize { get; init; }

    public float SwitchHeightRatio { get; init; }

    public float SwitchWidthRatio { get; init; }

    public float SliderTrackHeight { get; init; }

    public float SliderKnobRadius { get; init; }

    public float CaretWidth { get; init; }

    public float ScrollWheelPixels { get; init; }

    public float ScrollNotchPixels { get; init; }

    // 触摸板点数到内容位移的倍率：轻轻一划也要走得够远
    public float ScrollPixelGain { get; init; }

    public Metrics Scaled(float scale)
    {
        if (scale <= 0f || MathF.Abs(scale - 1f) < 0.0001f) return this;
        return this with
        {
            FontSize = FontSize * scale,
            Spacing = Spacing * scale,
            Padding = Padding * scale,
            PaddingX = PaddingX * scale,
            PaddingY = PaddingY * scale,
            Radius = Radius * scale,
            RadiusSmall = RadiusSmall * scale,
            ControlHeight = ControlHeight * scale,
            RowGap = RowGap * scale,
            ScrollBarWidth = ScrollBarWidth * scale,
            ShadowSize = ShadowSize * scale,
            ShadowOffsetY = ShadowOffsetY * scale,
            CheckboxSize = CheckboxSize * scale,
            SliderTrackHeight = SliderTrackHeight * scale,
            SliderKnobRadius = SliderKnobRadius * scale,
            ScrollWheelPixels = ScrollWheelPixels * scale,
            ScrollNotchPixels = ScrollNotchPixels * scale,
        };
    }

    public static readonly Metrics Compact = new()
    {
        FontSize = 14f,
        Spacing = 6f,
        Padding = 6f,
        PaddingX = 8f,
        PaddingY = 5f,
        Radius = 5f,
        RadiusSmall = 3f,
        BorderWidth = 1f,
        FocusRingWidth = 1.5f,
        ControlHeight = 26f,
        RowGap = 6f,
        ScrollBarWidth = 8f,
        ShadowSize = 8f,
        ShadowOffsetY = 3f,
        DragThreshold = 3f,
        CheckboxSize = 16f,
        SwitchHeightRatio = 0.72f,
        SwitchWidthRatio = 1.85f,
        SliderTrackHeight = 4f,
        SliderKnobRadius = 5.5f,
        CaretWidth = 1.25f,
        ScrollWheelPixels = 52f,
        ScrollNotchPixels = 88f,
        ScrollPixelGain = 2f,
    };

    public static readonly Metrics Default = new()
    {
        FontSize = 21f,
        Spacing = 8f,
        Padding = 10f,
        PaddingX = 12f,
        PaddingY = 7f,
        Radius = 6f,
        RadiusSmall = 4f,
        BorderWidth = 1f,
        FocusRingWidth = 2f,
        ControlHeight = 32f,
        RowGap = 8f,
        ScrollBarWidth = 10f,
        ShadowSize = 14f,
        ShadowOffsetY = 4f,
        DragThreshold = 4f,
        CheckboxSize = 18f,
        SwitchHeightRatio = 0.72f,
        SwitchWidthRatio = 1.85f,
        SliderTrackHeight = 4f,
        SliderKnobRadius = 5.5f,
        CaretWidth = 1.25f,
        ScrollWheelPixels = 52f,
        ScrollNotchPixels = 88f,
        ScrollPixelGain = 2f,
    };

    public static readonly Metrics Comfortable = new()
    {
        FontSize = 22f,
        Spacing = 10f,
        Padding = 14f,
        PaddingX = 16f,
        PaddingY = 9f,
        Radius = 8f,
        RadiusSmall = 5f,
        BorderWidth = 1f,
        FocusRingWidth = 2f,
        ControlHeight = 38f,
        RowGap = 10f,
        ScrollBarWidth = 12f,
        ShadowSize = 18f,
        ShadowOffsetY = 5f,
        DragThreshold = 4f,
        CheckboxSize = 20f,
        SwitchHeightRatio = 0.72f,
        SwitchWidthRatio = 1.85f,
        SliderTrackHeight = 4f,
        SliderKnobRadius = 5.5f,
        CaretWidth = 1.25f,
        ScrollWheelPixels = 52f,
        ScrollNotchPixels = 88f,
        ScrollPixelGain = 2f,
    };
}

public readonly record struct Motion
{
    public double HoverSeconds { get; init; }
    public double PressSeconds { get; init; }
    public double ToggleSeconds { get; init; }
    public double PopupSeconds { get; init; }
    public double TooltipDelaySeconds { get; init; }
    public double ToastSeconds { get; init; }

    public double ScrollHalfLife { get; init; }

    public double ScrollTailSpeed { get; init; }

    public double ScrollFlingHalfLife { get; init; }

    public static readonly Motion Snappy = new()
    {
        HoverSeconds = 0.06,
        PressSeconds = 0.05,
        ToggleSeconds = 0.10,
        PopupSeconds = 0.10,
        TooltipDelaySeconds = 0.35,
        ToastSeconds = 2.0,
        ScrollHalfLife = 0.035,
        ScrollTailSpeed = 300.0,
        ScrollFlingHalfLife = 0.18,
    };

    public static readonly Motion Default = new()
    {
        HoverSeconds = 0.10,
        PressSeconds = 0.07,
        ToggleSeconds = 0.16,
        PopupSeconds = 0.16,
        TooltipDelaySeconds = 0.50,
        ToastSeconds = 2.6,
        ScrollHalfLife = 0.040,
        ScrollTailSpeed = 260.0,
        ScrollFlingHalfLife = 0.20,
    };

    public static readonly Motion Relaxed = new()
    {
        HoverSeconds = 0.18,
        PressSeconds = 0.12,
        ToggleSeconds = 0.28,
        PopupSeconds = 0.26,
        TooltipDelaySeconds = 0.75,
        ToastSeconds = 3.4,
        ScrollHalfLife = 0.050,
        ScrollTailSpeed = 220.0,
        ScrollFlingHalfLife = 0.26,
    };
}
