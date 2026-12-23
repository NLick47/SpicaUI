using System;

namespace Spica.Abstractions;

public readonly record struct ThemeTokens
{
    public Color SidebarBackground { get; init; }
    public Color HeaderBackground { get; init; }
    public CardTokens Card { get; init; }
    public TableTokens Table { get; init; }
    public NavTokens Nav { get; init; }
    public ChipTokens Chip { get; init; }
    public AmbientTokens Ambient { get; init; }
    public SurfaceTokens Surface { get; init; }
    public LineTokens Line { get; init; }
    public AccentTokens Accent { get; init; }
    public TextTokens Text { get; init; }
    public FieldTokens Field { get; init; }
    public PopupTokens Popup { get; init; }
    public SegmentedTokens Segmented { get; init; }
    public EffectTokens Effect { get; init; }
    public Color Divider { get; init; }

    public TextStyle Caption { get; init; }
    public TextStyle Body { get; init; }
    public TextStyle BodyStrong { get; init; }
    public TextStyle Title { get; init; }
    public TextStyle Display { get; init; }

    public bool IsDefault => SidebarBackground.A == 0 && Card.Background.A == 0;

    public static ThemeTokens From(in Palette p)
    {
        bool light = ColorTone.IsLight(p.Background);
        Color whiteScrim = Color.White.WithAlpha(0.09f);
        Color whiteRim = Color.White.WithAlpha(0.17f);
        Color accent = p.Accent;
        Color track = Color.Lerp(p.Border, p.SurfaceSunken, 0.35f);
        Color hairline = Color.Lerp(p.Border, p.Background, 0.35f);
        Color glassTint = light
            ? new Color(255, 255, 255, 226)
            : new Color(p.SurfaceRaised.R, p.SurfaceRaised.G, p.SurfaceRaised.B, 158);
        Color popoverGlassTint = light
            ? new Color(255, 255, 255, 232)
            : new Color(p.SurfaceRaised.R, p.SurfaceRaised.G, p.SurfaceRaised.B, 204);
        Color glassRim = light ? p.Text.WithAlpha(0.13f) : Color.White.WithAlpha(0.13f);
        Color toastFill = light
            ? new Color(24, 28, 38, 244)
            : new Color(p.SurfaceActive.R, p.SurfaceActive.G, p.SurfaceActive.B, 246);

        return new ThemeTokens
        {
            SidebarBackground = Color.Lerp(p.Background, Color.White, 0.80f),
            HeaderBackground = Color.Lerp(p.Background, Color.White, 0.92f),
            Divider = hairline,
            Card = new CardTokens
            {
                Background = p.SurfaceRaised,
                Border = p.Border,
                SelectedBackground = Color.Lerp(p.SurfaceRaised, accent, 0.18f),
                HoverBackground = p.SurfaceHover,
                Shadow = p.Shadow,
            },
            Table = new TableTokens
            {
                HeaderText = p.TextDim,
                RowText = p.Text,
                SecondaryText = p.TextDim,
                IndexText = p.TextDisabled,
                Divider = p.Border,
                SelectedRow = Color.Lerp(p.SurfaceRaised, accent, 0.22f),
                HoverRow = p.SurfaceHover,
            },
            Nav = new NavTokens
            {
                NormalText = p.TextDim,
                SelectedText = accent,
                NormalIcon = p.TextDim,
                SelectedIcon = accent,
                HoverBackground = Color.Lerp(p.Background, accent, 0.06f),
                SelectedBackground = Color.Lerp(p.Background, accent, 0.16f),
                SectionText = p.TextDisabled,
                ItemText = p.TextDim,
                ActiveIndicator = accent,
            },
            Chip = new ChipTokens
            {
                Background = p.SurfaceSunken,
                Border = p.Border,
                Text = p.Text,
            },
            Ambient = new AmbientTokens
            {
                BackdropTop = p.Background,
                BackdropBottom = Color.Lerp(p.Background, Color.Black, 0.25f),
                GlowPrimary = accent.WithAlpha(0.18f),
                GlowSecondary = Color.Lerp(accent, p.Danger, 0.35f).WithAlpha(0.14f),
                GlowTertiary = accent.WithAlpha(0.10f),
                Scrim = whiteScrim,
                ScrimBorder = whiteRim,
                ScrimText = Color.Lerp(p.Text, Color.White, 0.5f),
                ScrimTextDim = Color.Lerp(p.TextDim, Color.White, 0.25f),
            },
            Surface = new SurfaceTokens
            {
                Canvas = p.Background,
                CanvasBottom = Color.Lerp(p.Background, Color.Black, 0.25f),
                Panel = Color.Lerp(p.Background, Color.White, 0.80f),
                Base = p.SurfaceRaised,
                Alt = p.SurfaceHover,
                Active = p.SurfaceActive,
            },
            Line = new LineTokens
            {
                Border = p.Border,
                BorderStrong = p.BorderStrong,
                Hairline = hairline,
                HairlineStrong = Color.Lerp(p.Border, p.Text, 0.30f),
                Track = track,
                Shadow = p.Shadow,
                ShadowStrong = p.Shadow,
                ShadowHover = p.Shadow.MultiplyAlpha(0.7f),
                Tick = light ? Color.Black.WithAlpha(0.38f) : Color.White.WithAlpha(0.60f),
            },
            Accent = new AccentTokens
            {
                Primary = accent,
                GradientTo = Color.Lerp(accent, Color.White, 0.35f),
                Alt = p.AccentHover,
                Cool = Color.Lerp(accent, Color.White, 0.35f),
                Gold = p.Warning,
                Warm = p.Danger,
                Soft = accent.WithAlpha(0.15f),
                SoftTo = accent.WithAlpha(0.07f),
                SoftClear = accent.WithAlpha(0f),
                SoftRim = accent.WithAlpha(0.50f),
                CoolFill = accent.WithAlpha(0.10f),
                CoolRim = accent.WithAlpha(0.36f),
                GoldFill = p.Warning.WithAlpha(0.12f),
                GoldRim = p.Warning.WithAlpha(0.42f),
                OnPrimary = p.AccentText,
            },
            Text = new TextTokens
            {
                Primary = p.Text,
                Secondary = p.TextDim,
                Muted = p.TextDisabled,
            },
            Field = new FieldTokens
            {
                Background = light ? p.SurfaceRaised : p.SurfaceHover,
                Border = p.Border,
                KeycapBackground = light ? p.SurfaceSunken : p.SurfaceActive,
                KeycapBorder = p.Border,
            },
            Popup = new PopupTokens
            {
                Background = light ? p.SurfaceRaised : p.SurfaceHover,
                Border = p.Border,
                HoverBackground = p.SurfaceHover,
            },
            Segmented = new SegmentedTokens
            {
                TrackTop = Color.Lerp(p.SurfaceSunken, p.SurfaceActive, 0.35f),
                TrackBottom = p.SurfaceSunken,
                TrackBorder = p.Border,
                ThumbTop = light ? Color.White : Color.Lerp(p.SurfaceHover, p.SurfaceRaised, 0.45f),
                ThumbBottom = light ? Color.Lerp(p.SurfaceRaised, p.Accent, 0.05f) : p.SurfaceHover,
                ThumbBorder = light ? accent.WithAlpha(0.19f) : Color.Lerp(accent, Color.White, 0.35f).WithAlpha(0.38f),
                HoverFill = light ? Color.White.WithAlpha(0.52f) : Color.White.WithAlpha(0.09f),
                SelectedText = light ? Color.Lerp(accent, p.Text, 0.22f) : Color.White,
                Shadow = light ? p.Shadow.WithAlpha(0.14f) : p.Shadow.WithAlpha(0.38f),
            },
            Effect = new EffectTokens
            {
                Scrim = Color.Lerp(p.Background, Color.Black, 0.55f),
                ScrimClear = Color.Lerp(p.Background, Color.Black, 0.55f).WithAlpha(0f),
                WhiteScrim = whiteScrim,
                WhiteRim = whiteRim,
                WhiteText = Color.White.WithAlpha(0.84f),
                GlowPrimary = accent.WithAlpha(light ? 22f / 255f : 0f),
                GlowSecondary = p.AccentHover.WithAlpha(light ? 16f / 255f : 0f),
                GlassTint = glassTint,
                GlassRim = glassRim,
                PopoverGlassTint = popoverGlassTint,
                ToastFill = toastFill,
                ToastBorder = Color.White.WithAlpha(0.157f),
                ToastText = light ? new Color(250, 250, 252) : p.Text,
                Overlay = p.Overlay,
                Like = p.Danger,
                Live = p.Success,
                ChromeIcon = p.Text.WithAlpha(light ? 0.62f : 0.68f),
                CardShadow = light ? p.Shadow.MultiplyAlpha(0.55f) : Color.Transparent,
                CardShadowHover = light ? p.Shadow.MultiplyAlpha(0.90f) : p.Shadow.MultiplyAlpha(0.45f),
            },
            Caption = new TextStyle { Color = p.TextDim, Scale = 0.72f, AlignY = 0.5f },
            Body = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f },
            BodyStrong = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f, Bold = true },
            Title = new TextStyle { Color = p.Text, Scale = 1.45f, AlignY = 0.5f, Bold = true },
            Display = new TextStyle { Color = p.Text, Scale = 2f, AlignY = 0.5f, Bold = true },
        };
    }

    public ThemeTokens SnapToTypeScale(TypeScale typeScale)
    {
        return this with
        {
            Caption = Caption with { Scale = typeScale.SnapScale(Caption.Scale) },
            Body = Body with { Scale = typeScale.SnapScale(Body.Scale) },
            BodyStrong = BodyStrong with { Scale = typeScale.SnapScale(BodyStrong.Scale) },
            Title = Title with { Scale = typeScale.SnapScale(Title.Scale) },
            Display = Display with { Scale = typeScale.SnapScale(Display.Scale) },
        };
    }
}

public readonly record struct CardTokens
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color SelectedBackground { get; init; }
    public Color HoverBackground { get; init; }
    public Color Shadow { get; init; }
}

public readonly record struct TableTokens
{
    public Color HeaderText { get; init; }
    public Color RowText { get; init; }
    public Color SecondaryText { get; init; }
    public Color IndexText { get; init; }
    public Color Divider { get; init; }
    public Color SelectedRow { get; init; }
    public Color HoverRow { get; init; }
}

public readonly record struct NavTokens
{
    public Color NormalText { get; init; }
    public Color SelectedText { get; init; }
    public Color NormalIcon { get; init; }
    public Color SelectedIcon { get; init; }
    public Color HoverBackground { get; init; }
    public Color SelectedBackground { get; init; }
    public Color SectionText { get; init; }
    public Color ItemText { get; init; }
    public Color ActiveIndicator { get; init; }
}


public readonly record struct ChipTokens
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color Text { get; init; }
}

public readonly record struct AmbientTokens
{
    public Color BackdropTop { get; init; }
    public Color BackdropBottom { get; init; }
    public Color GlowPrimary { get; init; }
    public Color GlowSecondary { get; init; }
    public Color GlowTertiary { get; init; }
    public Color Scrim { get; init; }
    public Color ScrimBorder { get; init; }
    public Color ScrimText { get; init; }
    public Color ScrimTextDim { get; init; }
}

public readonly record struct SurfaceTokens
{
    public Color Canvas { get; init; }
    public Color CanvasBottom { get; init; }
    public Color Panel { get; init; }
    public Color Base { get; init; }
    public Color Alt { get; init; }
    public Color Active { get; init; }
}

public readonly record struct LineTokens
{
    public Color Border { get; init; }
    public Color BorderStrong { get; init; }
    public Color Hairline { get; init; }
    public Color HairlineStrong { get; init; }
    public Color Track { get; init; }
    public Color Shadow { get; init; }
    public Color ShadowStrong { get; init; }
    public Color ShadowHover { get; init; }
    public Color Tick { get; init; }
}

public readonly record struct AccentTokens
{
    public Color Primary { get; init; }
    public Color GradientTo { get; init; }
    public Color Alt { get; init; }
    public Color Cool { get; init; }
    public Color Gold { get; init; }
    public Color Warm { get; init; }
    public Color Soft { get; init; }
    public Color SoftTo { get; init; }
    public Color SoftClear { get; init; }
    public Color SoftRim { get; init; }
    public Color CoolFill { get; init; }
    public Color CoolRim { get; init; }
    public Color GoldFill { get; init; }
    public Color GoldRim { get; init; }
    public Color OnPrimary { get; init; }
}

public readonly record struct TextTokens
{
    public Color Primary { get; init; }
    public Color Secondary { get; init; }
    public Color Muted { get; init; }
}

public readonly record struct FieldTokens
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color KeycapBackground { get; init; }
    public Color KeycapBorder { get; init; }
}

public readonly record struct PopupTokens
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color HoverBackground { get; init; }
}

public readonly record struct SegmentedTokens
{
    public Color TrackTop { get; init; }
    public Color TrackBottom { get; init; }
    public Color TrackBorder { get; init; }
    public Color ThumbTop { get; init; }
    public Color ThumbBottom { get; init; }
    public Color ThumbBorder { get; init; }
    public Color HoverFill { get; init; }
    public Color SelectedText { get; init; }
    public Color Shadow { get; init; }
}

public readonly record struct EffectTokens
{
    public Color Scrim { get; init; }
    public Color ScrimClear { get; init; }
    public Color WhiteScrim { get; init; }
    public Color WhiteRim { get; init; }
    public Color WhiteText { get; init; }
    public Color GlowPrimary { get; init; }
    public Color GlowSecondary { get; init; }
    public Color GlassTint { get; init; }
    public Color GlassRim { get; init; }
    public Color PopoverGlassTint { get; init; }
    public Color ToastFill { get; init; }
    public Color ToastBorder { get; init; }
    public Color ToastText { get; init; }
    public Color Overlay { get; init; }
    public Color Like { get; init; }
    public Color Live { get; init; }
    public Color ChromeIcon { get; init; }
    public Color CardShadow { get; init; }
    public Color CardShadowHover { get; init; }
}
