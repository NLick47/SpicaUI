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
    public SurfaceTokens Surface { get; init; }
    public LineTokens Line { get; init; }
    public AccentTokens Accent { get; init; }
    public TextTokens Text { get; init; }
    public FieldTokens Field { get; init; }
    public PopupTokens Popup { get; init; }
    public SegmentedTokens Segmented { get; init; }
    public EffectTokens Effect { get; init; }
    public MediaTokens Media { get; init; }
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
        Color actionBackground = light ? p.Text : Color.White;
        Color actionText = light ? Color.White : p.AccentText;
        Color actionHover = light
            ? Color.Lerp(p.Text, Color.White, 0.12f)
            : Color.Lerp(Color.White, p.Text, 0.08f);
        Color controlFill = light ? Color.White.WithAlpha(0.58f) : Color.White.WithAlpha(0.11f);
        Color controlFillHover = light ? Color.White.WithAlpha(0.85f) : Color.White.WithAlpha(0.19f);
        Color controlBorder = light ? p.Text.WithAlpha(0.10f) : Color.White.WithAlpha(0.16f);
        Color rowActive = light ? Color.White.WithAlpha(0.72f) : Color.White.WithAlpha(0.17f);
        Color rowHover = light ? Color.White.WithAlpha(0.48f) : Color.White.WithAlpha(0.10f);
        Color rowActionBorder = light ? p.Text.WithAlpha(0.11f) : Color.White.WithAlpha(0.14f);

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
            Player = new PlayerTokens
            {
                Background = p.SurfaceRaised,
                Border = p.Border,
                PrimaryText = p.Text,
                SecondaryText = p.TextDim,
                Accent = accent,
                Track = track,
                TrackFill = accent,
                PrimaryButtonBackground = new Color(34, 38, 48, 255),
                OnPrimaryButton = Color.White,
                GlassTop = new Color(255, 255, 255, 230),
                GlassBottom = new Color(248, 250, 254, 215),
                GlassRim = new Color(255, 255, 255, 235),
                ProgressTrack = Color.Lerp(p.Border, p.SurfaceSunken, 0.55f),
                ProgressFill = accent,
                Thumb = Color.White,
                QualityBackground = Color.Lerp(p.SurfaceRaised, accent, 0.12f),
                QualityText = accent,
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
            SongRow = new SongRowTokens
            {
                Background = p.SurfaceRaised,
                SelectedBackground = Color.Lerp(p.SurfaceRaised, accent, 0.18f),
                HoverBackground = p.SurfaceHover,
                PrimaryText = p.Text,
                SecondaryText = p.TextDim,
                Divider = p.Border,
            },
            Hero = new HeroTokens
            {
                Background = p.SurfaceRaised,
                GradientFrom = accent,
                GradientTo = Color.Lerp(accent, Color.White, 0.35f),
                TitleText = p.Text,
                SubtitleText = p.TextDim,
                Scrim = Color.Lerp(p.Background, Color.Black, 0.55f),
                Shadow = p.Shadow,
                ActionBackground = actionBackground,
                ActionHoverBackground = actionHover,
                ActionText = actionText,
                ControlFill = controlFill,
                ControlFillHover = controlFillHover,
                ControlBorder = controlBorder,
                RowActive = rowActive,
                RowHover = rowHover,
                RowActionBorder = rowActionBorder,
                PillHoverAlpha = light ? 0.07f : 0.14f,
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
            Media = DefaultMedia(light, p),
            Caption = new TextStyle { Color = p.TextDim, Scale = 0.72f, AlignY = 0.5f },
            Body = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f },
            BodyStrong = new TextStyle { Color = p.Text, Scale = 1f, AlignY = 0.5f, Bold = true },
            Title = new TextStyle { Color = p.Text, Scale = 1.45f, AlignY = 0.5f, Bold = true },
            Display = new TextStyle { Color = p.Text, Scale = 2f, AlignY = 0.5f, Bold = true },
        };
    }

    private static MediaTokens DefaultMedia(bool light, in Palette p)
    {
        if (light)
        {
            Color ink = new(21, 24, 33);
            return new MediaTokens
            {
                WashPrimaryTarget = Color.White,
                WashSecondaryTarget = Color.White,
                WashGlowTarget = Color.White,
                WashGlowSideTarget = Color.White,
                WashPrimarySourceMix = 0f,
                WashPrimaryTargetMix = 0.80f,
                WashSecondarySourceMix = 0f,
                WashSecondaryTargetMix = 0.62f,
                WashGlowMix = 0.18f,
                WashGlowAlpha = 0.52f,
                WashGlowSideMix = 0.45f,
                WashGlowSideAlpha = 0.38f,
                SurfaceShadow = new Color(23, 35, 66, 34),
                SurfaceBorder = new Color(20, 28, 47, 22),
                CoverShadow = new Color(20, 31, 60, 52),
                CoverShadowHover = new Color(20, 31, 60, 46),
                CoverBorder = new Color(21, 24, 33, 22),
                HaloCoverBorder = Color.White.WithAlpha(0.35f),
                CoverHoverBorder = new Color(21, 24, 33, 54),
                PlaceholderTarget = ink,
                PlaceholderHighlightMix = 0.14f,
                PlaceholderShadeMix = 0.06f,
                DetailPrimaryTarget = Color.White,
                DetailSecondaryTarget = Color.White,
                DetailPrimaryMix = 0.84f,
                DetailSecondaryMix = 0.25f,
                DetailSecondaryTargetMix = 0.70f,
                DetailGlowPrimaryTarget = Color.White,
                DetailGlowSecondaryTarget = Color.White,
                DetailGlowPrimaryMix = 0.55f,
                DetailGlowPrimaryAlpha = 0.32f,
                DetailGlowSecondaryMix = 0.35f,
                DetailGlowSecondaryAlpha = 0.28f,
                DetailInk = ink,
                DetailInkDim = ink.WithAlpha(0.66f),
                DetailInkFaint = ink.WithAlpha(0.39f),
                DetailHalo = Color.Black.WithAlpha(0.90f),
                VinylHaloRadiusFactor = 1.8f,
                VinylBaseTarget = Color.White,
                VinylBaseMix = 0.10f,
                VinylBaseAlpha = 0.88f,
                VinylEdgeBlend = 0.88f,
                VinylGroove = Color.Black,
                VinylSheenPrimary = 0.55f,
                VinylSheenSecondary = 0.40f,
                VinylControlMin = 128f,
                VinylControlMax = 180f,
                ControlInkDark = new Color(28, 28, 32),
                ControlInkLight = Color.White,
            };
        }
        return new MediaTokens
        {
            WashPrimaryTarget = new Color(40, 40, 46),
            WashSecondaryTarget = new Color(22, 22, 28),
            WashGlowTarget = Color.Black,
            WashGlowSideTarget = Color.Black,
            WashPrimarySourceMix = 1f,
            WashPrimaryTargetMix = 0.30f,
            WashSecondarySourceMix = 1f,
            WashSecondaryTargetMix = 0.66f,
            WashGlowMix = 0.25f,
            WashGlowAlpha = 0.36f,
            WashGlowSideMix = 0.50f,
            WashGlowSideAlpha = 0.30f,
            SurfaceShadow = Color.Black.WithAlpha(0.31f),
            SurfaceBorder = Color.White.WithAlpha(0.11f),
            CoverShadow = Color.Black.WithAlpha(0.43f),
            CoverShadowHover = Color.Black.WithAlpha(0.34f),
            CoverBorder = Color.White.WithAlpha(0.16f),
            HaloCoverBorder = Color.White.WithAlpha(0.10f),
            CoverHoverBorder = Color.White.WithAlpha(0.45f),
            PlaceholderTarget = Color.Black,
            PlaceholderHighlightMix = 0.14f,
            PlaceholderShadeMix = 0.12f,
            DetailPrimaryTarget = Color.Black,
            DetailSecondaryTarget = Color.Black,
            DetailPrimaryMix = 0.56f,
            DetailSecondaryMix = 0.65f,
            DetailSecondaryTargetMix = 0.82f,
            DetailGlowPrimaryTarget = Color.Black,
            DetailGlowSecondaryTarget = Color.Black,
            DetailGlowPrimaryMix = 0.40f,
            DetailGlowPrimaryAlpha = 0.28f,
            DetailGlowSecondaryMix = 0.20f,
            DetailGlowSecondaryAlpha = 0.24f,
            DetailInk = Color.White,
            DetailInkDim = Color.White.WithAlpha(0.66f),
            DetailInkFaint = Color.White.WithAlpha(0.36f),
            DetailHalo = Color.Black,
            VinylHaloRadiusFactor = 1.5f,
            VinylBaseTarget = Color.Black,
            VinylBaseMix = 0.30f,
            VinylBaseAlpha = 0.82f,
            VinylEdgeBlend = 0.82f,
            VinylGroove = Color.White,
            VinylSheenPrimary = 0.30f,
            VinylSheenSecondary = 0.20f,
            VinylControlMin = 190f,
            VinylControlMax = 235f,
            ControlInkDark = new Color(28, 28, 32),
            ControlInkLight = Color.White,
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
    public Color ActionBackground { get; init; }
    public Color ActionHoverBackground { get; init; }
    public Color ActionText { get; init; }
    public Color ControlFill { get; init; }
    public Color ControlFillHover { get; init; }
    public Color ControlBorder { get; init; }
    public Color RowActive { get; init; }
    public Color RowHover { get; init; }
    public Color RowActionBorder { get; init; }
    public float PillHoverAlpha { get; init; }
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

public readonly record struct MediaTokens
{
    public Color WashPrimaryTarget { get; init; }
    public Color WashSecondaryTarget { get; init; }
    public Color WashGlowTarget { get; init; }
    public Color WashGlowSideTarget { get; init; }
    public float WashPrimarySourceMix { get; init; }
    public float WashPrimaryTargetMix { get; init; }
    public float WashSecondarySourceMix { get; init; }
    public float WashSecondaryTargetMix { get; init; }
    public float WashGlowMix { get; init; }
    public float WashGlowAlpha { get; init; }
    public float WashGlowSideMix { get; init; }
    public float WashGlowSideAlpha { get; init; }

    public Color SurfaceShadow { get; init; }
    public Color SurfaceBorder { get; init; }
    public Color CoverShadow { get; init; }
    public Color CoverShadowHover { get; init; }
    public Color CoverBorder { get; init; }
    public Color HaloCoverBorder { get; init; }
    public Color CoverHoverBorder { get; init; }
    public Color PlaceholderTarget { get; init; }
    public float PlaceholderHighlightMix { get; init; }
    public float PlaceholderShadeMix { get; init; }

    public Color DetailPrimaryTarget { get; init; }
    public Color DetailSecondaryTarget { get; init; }
    public float DetailPrimaryMix { get; init; }
    public float DetailSecondaryMix { get; init; }
    public float DetailSecondaryTargetMix { get; init; }
    public Color DetailGlowPrimaryTarget { get; init; }
    public Color DetailGlowSecondaryTarget { get; init; }
    public float DetailGlowPrimaryMix { get; init; }
    public float DetailGlowPrimaryAlpha { get; init; }
    public float DetailGlowSecondaryMix { get; init; }
    public float DetailGlowSecondaryAlpha { get; init; }
    public Color DetailInk { get; init; }
    public Color DetailInkDim { get; init; }
    public Color DetailInkFaint { get; init; }
    public Color DetailHalo { get; init; }
    public float VinylHaloRadiusFactor { get; init; }

    public Color VinylBaseTarget { get; init; }
    public float VinylBaseMix { get; init; }
    public float VinylBaseAlpha { get; init; }
    public float VinylEdgeBlend { get; init; }
    public Color VinylGroove { get; init; }
    public float VinylSheenPrimary { get; init; }
    public float VinylSheenSecondary { get; init; }
    public float VinylControlMin { get; init; }
    public float VinylControlMax { get; init; }
    public Color ControlInkDark { get; init; }
    public Color ControlInkLight { get; init; }
}
