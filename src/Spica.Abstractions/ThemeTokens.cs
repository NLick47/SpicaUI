using System;

namespace Spica.Abstractions;

public readonly record struct ThemeTokens
{
    public Color SidebarBackground { get; init; }
    public Color HeaderBackground { get; init; }
    public CardTokens Card { get; init; }
    public TableTokens Table { get; init; }
    public PlayerTokens Player { get; init; }
    public NavTokens Nav { get; init; }
    public SongRowTokens SongRow { get; init; }
    public HeroTokens Hero { get; init; }
    public ChipTokens Chip { get; init; }
    public AmbientTokens Ambient { get; init; }
    public Color Divider { get; init; }

    public TextStyle Caption { get; init; }
    public TextStyle Body { get; init; }
    public TextStyle BodyStrong { get; init; }
    public TextStyle Title { get; init; }
    public TextStyle Display { get; init; }

    public bool IsDefault => SidebarBackground.A == 0 && Card.Background.A == 0;

    public static ThemeTokens From(in Palette p) => new()
    {
        SidebarBackground = Color.Lerp(p.Background, Color.White, 0.80f),
        HeaderBackground = Color.Lerp(p.Background, Color.White, 0.92f),
        Divider = Color.Lerp(p.Border, p.Background, 0.35f),
        Card = new CardTokens
        {
            Background = p.SurfaceRaised,
            Border = p.Border,
            SelectedBackground = Color.Lerp(p.SurfaceRaised, p.Accent, 0.18f),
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
            SelectedRow = Color.Lerp(p.SurfaceRaised, p.Accent, 0.22f),
            HoverRow = p.SurfaceHover,
        },
        Player = new PlayerTokens
        {
            Background = p.SurfaceRaised,
            Border = p.Border,
            PrimaryText = p.Text,
            SecondaryText = p.TextDim,
            Accent = p.Accent,
            Track = Color.Lerp(p.Border, p.SurfaceSunken, 0.35f),
            TrackFill = p.Accent,
            PrimaryButtonBackground = new Color(34, 38, 48, 255),
            OnPrimaryButton = Color.White,
            GlassTop = new Color(255, 255, 255, 230),
            GlassBottom = new Color(248, 250, 254, 215),
            GlassRim = new Color(255, 255, 255, 235),
            ProgressTrack = Color.Lerp(p.Border, p.SurfaceSunken, 0.55f),
            ProgressFill = p.Accent,
            Thumb = Color.White,
            QualityBackground = Color.Lerp(p.SurfaceRaised, p.Accent, 0.12f),
            QualityText = p.Accent,
        },
        Nav = new NavTokens
        {
            NormalText = p.TextDim,
            SelectedText = p.Accent,
            NormalIcon = p.TextDim,
            SelectedIcon = p.Accent,
            HoverBackground = Color.Lerp(p.Background, p.Accent, 0.06f),
            SelectedBackground = Color.Lerp(p.Background, p.Accent, 0.16f),
            SectionText = p.TextDisabled,
            ItemText = p.TextDim,
            ActiveIndicator = p.Accent,
        },
        SongRow = new SongRowTokens
        {
            Background = p.SurfaceRaised,
            SelectedBackground = Color.Lerp(p.SurfaceRaised, p.Accent, 0.18f),
            HoverBackground = p.SurfaceHover,
            PrimaryText = p.Text,
            SecondaryText = p.TextDim,
            Divider = p.Border,
        },
        Hero = new HeroTokens
        {
            Background = p.SurfaceRaised,
            GradientFrom = p.Accent,
            GradientTo = Color.Lerp(p.Accent, Color.White, 0.35f),
            TitleText = p.Text,
            SubtitleText = p.TextDim,
            Scrim = Color.Lerp(p.Background, Color.Black, 0.55f),
            Shadow = p.Shadow,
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
            GlowPrimary = p.Accent.WithAlpha(0.18f),
            GlowSecondary = Color.Lerp(p.Accent, p.Danger, 0.35f).WithAlpha(0.14f),
            GlowTertiary = p.Accent.WithAlpha(0.10f),
            Scrim = Color.White.WithAlpha(0.09f),
            ScrimBorder = Color.White.WithAlpha(0.17f),
            ScrimText = Color.Lerp(p.Text, Color.White, 0.5f),
            ScrimTextDim = Color.Lerp(p.TextDim, Color.White, 0.25f),
        },
        Caption = new TextStyle { Color = p.TextDim, Scale = 0.72f, AlignY = 0.5f },
        Body = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f },
        BodyStrong = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f, Bold = true },
        Title = new TextStyle { Color = p.Text, Scale = 1.45f, AlignY = 0.5f, Bold = true },
        Display = new TextStyle { Color = p.Text, Scale = 2f, AlignY = 0.5f, Bold = true },
    };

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

public readonly record struct PlayerTokens
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color PrimaryText { get; init; }
    public Color SecondaryText { get; init; }
    public Color Accent { get; init; }
    public Color Track { get; init; }
    public Color TrackFill { get; init; }
    public Color PrimaryButtonBackground { get; init; }
    public Color OnPrimaryButton { get; init; }
    public Color GlassTop { get; init; }
    public Color GlassBottom { get; init; }
    public Color GlassRim { get; init; }
    public Color ProgressTrack { get; init; }
    public Color ProgressFill { get; init; }
    public Color Thumb { get; init; }
    public Color QualityBackground { get; init; }
    public Color QualityText { get; init; }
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

public readonly record struct SongRowTokens
{
    public Color Background { get; init; }
    public Color SelectedBackground { get; init; }
    public Color HoverBackground { get; init; }
    public Color PrimaryText { get; init; }
    public Color SecondaryText { get; init; }
    public Color Divider { get; init; }
}

public readonly record struct HeroTokens
{
    public Color Background { get; init; }
    public Color GradientFrom { get; init; }
    public Color GradientTo { get; init; }
    public Color TitleText { get; init; }
    public Color SubtitleText { get; init; }
    public Color Scrim { get; init; }
    public Color Shadow { get; init; }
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
