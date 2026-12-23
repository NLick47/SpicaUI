using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class Theme
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "Default";
    public ThemeAppearance Appearance { get; init; } = ThemeAppearance.Dark;
    public bool IsLight => Appearance == ThemeAppearance.Light;
    public Palette Palette { get; init; } = Palette.Dark;
    public Metrics Metrics { get; init; } = Metrics.Default;
    public Motion Motion { get; init; } = Motion.Default;

    public TypeScale TypeScale { get; init; } = TypeScale.Default;

    public Breakpoints Breakpoints { get; init; } = Breakpoints.Default;

    public Theme WithBreakpoints(Breakpoints breakpoints) => new()
    {
        Id = Id,
        Name = Name,
        Appearance = Appearance,
        Palette = Palette,
        Metrics = Metrics,
        Motion = Motion,
        Tokens = Tokens,
        Extension = Extension,
        TypeScale = TypeScale,
        Breakpoints = breakpoints,
        StyleFactory = StyleFactory,
    };

    public ThemeTokens Tokens { get; init; }

    /// <summary>应用自定义语义 Token，随主题一起切换和插值；同一目录内应保持扩展类型一致。</summary>
    public IThemeExtension? Extension { get; init; }

    private ThemeTokens? _resolvedTokens;

    public ThemeTokens ResolvedTokens => _resolvedTokens ??= SnapTokens(
        Tokens.IsDefault ? ThemeTokens.From(Palette) : Tokens);

    private ThemeTokens SnapTokens(ThemeTokens tokens) => tokens.SnapToTypeScale(TypeScale);

    public Func<Theme, ThemeStyles>? StyleFactory { get; init; }

    private ThemeStyles? _styles;

    public ThemeStyles Styles => _styles ??= (StyleFactory ?? ThemeStyles.Create)(this);

    public Color Background => Palette.Background;
    public Color Surface => Palette.Surface;
    public Color SurfaceHover => Palette.SurfaceHover;
    public Color SurfaceActive => Palette.SurfaceActive;
    public Color Border => Palette.Border;
    public Color Text => Palette.Text;
    public Color TextDim => Palette.TextDim;
    public Color Accent => Palette.Accent;
    public Color Danger => Palette.Danger;
    public Color Success => Palette.Success;
    public Color Warning => Palette.Warning;

    public float FontSize => Metrics.FontSize;
    public float Spacing => Metrics.Spacing;
    public float Radius => Metrics.Radius;
    public float Padding => Metrics.Padding;
    public float BorderWidth => Metrics.BorderWidth;

    public float SnapScale(float scale) => TypeScale.SnapScale(scale);

    public TextStyle TextStyle => new() { Color = Palette.Text, Scale = 1f, AlignX = 0f };
    public TextStyle TextDimStyle => new() { Color = Palette.TextDim, Scale = 1f, AlignX = 0f };
    public TextStyle TextDisabledStyle => new() { Color = Palette.TextDisabled, Scale = 1f, AlignX = 0f };

    public BoxStyle BoxStyle => new()
    {
        Fill = Palette.Surface,
        Border = Palette.Border,
        BorderWidth = Metrics.BorderWidth,
        Radius = Metrics.Radius,
        Padding = Metrics.Padding,
    };

    public static Theme From(Palette p, Metrics m, Motion mo, string name) => new()
    {
        Name = name,
        Appearance = ColorTone.IsLight(p.Background) ? ThemeAppearance.Light : ThemeAppearance.Dark,
        Palette = p,
        Metrics = m,
        Motion = mo,
    };

    public static Theme From(Palette p, Metrics m, Motion mo, string name, ThemeTokens tokens) => new()
    {
        Name = name,
        Appearance = ColorTone.IsLight(p.Background) ? ThemeAppearance.Light : ThemeAppearance.Dark,
        Palette = p,
        Metrics = m,
        Motion = mo,
        Tokens = tokens,
    };

    public static Theme From(Palette p, Metrics m, Motion mo, string name, ThemeTokens tokens,
        TypeScale typeScale) => new()
    {
        Name = name,
        Appearance = ColorTone.IsLight(p.Background) ? ThemeAppearance.Light : ThemeAppearance.Dark,
        Palette = p,
        Metrics = m,
        Motion = mo,
        Tokens = tokens,
        TypeScale = typeScale,
    };

    public Theme With(Palette? p = null, Metrics? m = null, Motion? mo = null, string? name = null,
        ThemeTokens? tokens = null, IThemeExtension? extension = null, TypeScale? typeScale = null,
        Breakpoints? breakpoints = null, Func<Theme, ThemeStyles>? styles = null, string? id = null,
        ThemeAppearance? appearance = null) => new()
    {
        Id = id ?? Id,
        Name = name ?? Name,
        Appearance = appearance ?? Appearance,
        Palette = p ?? Palette,
        Metrics = m ?? Metrics,
        Motion = mo ?? Motion,
        // 自定义 token 必须带过去，否则 With 后外观会退回默认
        Tokens = tokens ?? Tokens,
        Extension = extension ?? Extension,
        TypeScale = typeScale ?? TypeScale,
        Breakpoints = breakpoints ?? Breakpoints,
        StyleFactory = styles ?? StyleFactory,
    };

    public Theme WithExtension(IThemeExtension extension) => With(extension: extension);

    public Theme WithIdentity(string id, string name, ThemeAppearance appearance)
        => With(id: id, name: name, appearance: appearance);

    public Theme WithStyles(Func<Theme, ThemeStyles> factory) => With(styles: factory);

    public Theme WithScale(float scale) => new()
    {
        Id = Id,
        Name = Name,
        Appearance = Appearance,
        Palette = Palette,
        Metrics = Metrics.Scaled(scale),
        Motion = Motion,
        Tokens = Tokens,
        Extension = Extension,
        TypeScale = TypeScale.Scaled(scale),
        StyleFactory = StyleFactory,
    };

    public static readonly Theme Default = new() { Id = "default", Name = "Default", Palette = Palette.Dark };
    public static readonly Theme Dark = new() { Id = "dark", Name = "Dark", Appearance = ThemeAppearance.Dark, Palette = Palette.Dark };
    public static readonly Theme Light = new() { Id = "light", Name = "Light", Appearance = ThemeAppearance.Light, Palette = Palette.Light };
    public static readonly Theme Midnight = new() { Id = "midnight", Name = "Midnight", Appearance = ThemeAppearance.Dark, Palette = Palette.Midnight };
    public static readonly Theme Compact = new() { Id = "compact", Name = "Compact", Palette = Palette.Dark, Metrics = Metrics.Compact };
    public static readonly Theme Relaxed = new() { Id = "relaxed", Name = "Relaxed", Appearance = ThemeAppearance.Light, Palette = Palette.Light, Metrics = Metrics.Comfortable, Motion = Motion.Relaxed };
}
