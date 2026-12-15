namespace Spica.Abstractions;

public readonly record struct ButtonStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Label { get; init; }

    public static readonly ButtonStyle Default = new()
    {
        Body = Look.Of(BoxStyle.Default,
            hover: BoxStyle.Default with { Fill = new Color(46, 54, 68, 240) }),
        Label = Look.Of(TextStyle.Default),
    };
}

public readonly record struct CheckboxStyle
{
    public Look<Color> Border { get; init; }
    public Look<Color> Fill { get; init; }
    public Look<Color> Mark { get; init; }
    public Look<TextStyle> Label { get; init; }
}

public readonly record struct RadioStyle
{
    public Look<Color> Border { get; init; }
    public Look<Color> Fill { get; init; }
    public Look<Color> Dot { get; init; }
    public Look<TextStyle> Label { get; init; }
}

public readonly record struct SwitchStyle
{
    public Look<BoxStyle> Track { get; init; }
    public Look<Color> Knob { get; init; }
    public Look<Color> KnobShadow { get; init; }
}

public readonly record struct SliderStyle
{
    public Look<BoxStyle> Track { get; init; }
    public Look<Color> Fill { get; init; }
    public Look<Color> Thumb { get; init; }
    public Look<Color> ThumbInner { get; init; }
    public Look<Color> Halo { get; init; }
}

public readonly record struct ProgressStyle
{
    public Look<BoxStyle> Track { get; init; }
    public Look<Color> Fill { get; init; }
}

public readonly record struct FieldStyle
{
    public Look<BoxStyle> Box { get; init; }
    public Look<TextStyle> Text { get; init; }
    public Look<Color> Placeholder { get; init; }
    public Look<Color> Caret { get; init; }
    public Look<Color> Selection { get; init; }
}

public readonly record struct TabsStyle
{
    public Look<TextStyle> Label { get; init; }
    public Look<Color> Indicator { get; init; }
    public Look<Color> Divider { get; init; }
    public Look<BoxStyle> HoverFill { get; init; }
}

public readonly record struct SegmentedStyle
{
    public Look<BoxStyle> Track { get; init; }
    public Look<BoxStyle> Thumb { get; init; }
    public Look<BoxStyle> Hover { get; init; }
    public Look<TextStyle> Label { get; init; }
    public Color Shadow { get; init; }
}

public readonly record struct ListStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<BoxStyle> Row { get; init; }
    public Look<Color> Marker { get; init; }
    public Look<TextStyle> Label { get; init; }
}

public readonly record struct TableStyle
{
    public Look<BoxStyle> Row { get; init; }
    public Look<TextStyle> Header { get; init; }
    public Look<Color> Divider { get; init; }
}

public readonly record struct ChipStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Label { get; init; }
}

public readonly record struct CardStyle
{
    public Look<BoxStyle> Body { get; init; }
}

public readonly record struct RowStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Title { get; init; }
    public Look<TextStyle> Secondary { get; init; }
    public Look<Color> Marker { get; init; }
}

public readonly record struct NavStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<Color> Icon { get; init; }
    public Look<TextStyle> Label { get; init; }
    public Look<Color> Marker { get; init; }
}

public readonly record struct ScrollBarStyle
{
    public Look<Color> Thumb { get; init; }
}

public readonly record struct MenuStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<BoxStyle> Item { get; init; }
    public Look<TextStyle> Label { get; init; }
    public Look<TextStyle> Shortcut { get; init; }
    public Look<Color> Divider { get; init; }
    public Look<Color> Check { get; init; }
    public Look<Color> Icon { get; init; }
}

public readonly record struct TooltipStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Label { get; init; }
}

public readonly record struct ToastStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Label { get; init; }
    public Look<Color> Accent { get; init; }
}

public readonly record struct ModalStyle
{
    public Look<BoxStyle> Body { get; init; }
    public Look<TextStyle> Title { get; init; }
    public Look<TextStyle> Text { get; init; }
}

public readonly record struct ChromeStyle
{
    public Look<Color> Background { get; init; }
    public Look<BoxStyle> Button { get; init; }
    public Look<Color> Icon { get; init; }
    public Look<Color> Divider { get; init; }
}
