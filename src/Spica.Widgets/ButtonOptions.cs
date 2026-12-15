using Spica.Abstractions;

namespace Spica.Widgets;

public readonly record struct ButtonOptions
{
    public IconId? Icon { get; init; }
    public float IconSize { get; init; }
    public float IconGap { get; init; }
    public float PadX { get; init; }
    public float Radius { get; init; }
    public float HoverScale { get; init; }
    public float PressScale { get; init; }
    public bool Elevated { get; init; }
    public bool CenterLabel { get; init; }

    public static ButtonOptions Default => new() { IconSize = 16f, IconGap = 6f };
}
