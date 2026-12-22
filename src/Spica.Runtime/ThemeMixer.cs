using System;
using Spica.Abstractions;

namespace Spica.Runtime;

/// <summary>
/// 两个任意主题之间的颜色级混合：只插值颜色与主题效果参数，不插值字号/度量/动效，
/// 混合结果重新走目标主题的 StyleFactory，因此自定义 ThemeStyles 也会随之平滑过渡。
/// 仅在主题过渡的十几帧内调用，普通帧直接使用缓存好的不可变 Theme。
/// </summary>
public static class ThemeMixer
{
    public static Theme Lerp(Theme from, Theme to, float t)
    {
        if (ReferenceEquals(from, to) || t >= 1f) return to;
        if (t <= 0f) return from;

        ThemeTokens a = from.ResolvedTokens;
        ThemeTokens b = to.ResolvedTokens;
        return new Theme
        {
            Id = to.Id,
            Name = to.Name,
            Appearance = to.Appearance,
            Palette = MixPalette(from.Palette, to.Palette, t),
            Metrics = to.Metrics,
            Motion = to.Motion,
            Tokens = MixTokens(a, b, t),
            TypeScale = to.TypeScale,
            Breakpoints = to.Breakpoints,
            StyleFactory = to.StyleFactory,
        };
    }

    private static Color C(in Color a, in Color b, float t) => Color.Lerp(a, b, t);
    private static float F(float a, float b, float t) => a + (b - a) * t;

    private static TextStyle MixText(in TextStyle a, in TextStyle b, float t) => b with
    {
        Color = C(a.Color, b.Color, t),
        ShadowColor = C(a.ShadowColor, b.ShadowColor, t),
        OutlineColor = C(a.OutlineColor, b.OutlineColor, t),
    };

    private static Palette MixPalette(in Palette a, in Palette b, float t) => b with
    {
        Background = C(a.Background, b.Background, t),
        Surface = C(a.Surface, b.Surface, t),
        SurfaceRaised = C(a.SurfaceRaised, b.SurfaceRaised, t),
        SurfaceSunken = C(a.SurfaceSunken, b.SurfaceSunken, t),
        SurfaceHover = C(a.SurfaceHover, b.SurfaceHover, t),
        SurfaceActive = C(a.SurfaceActive, b.SurfaceActive, t),
        Border = C(a.Border, b.Border, t),
        BorderStrong = C(a.BorderStrong, b.BorderStrong, t),
        Text = C(a.Text, b.Text, t),
        TextDim = C(a.TextDim, b.TextDim, t),
        TextDisabled = C(a.TextDisabled, b.TextDisabled, t),
        Accent = C(a.Accent, b.Accent, t),
        AccentHover = C(a.AccentHover, b.AccentHover, t),
        AccentText = C(a.AccentText, b.AccentText, t),
        Danger = C(a.Danger, b.Danger, t),
        Warning = C(a.Warning, b.Warning, t),
        Success = C(a.Success, b.Success, t),
        Shadow = C(a.Shadow, b.Shadow, t),
        Overlay = C(a.Overlay, b.Overlay, t),
    };

    private static ThemeTokens MixTokens(in ThemeTokens a, in ThemeTokens b, float t) => new()
    {
        SidebarBackground = C(a.SidebarBackground, b.SidebarBackground, t),
        HeaderBackground = C(a.HeaderBackground, b.HeaderBackground, t),
        Divider = C(a.Divider, b.Divider, t),
        Card = MixCard(a.Card, b.Card, t),
        Table = MixTable(a.Table, b.Table, t),
        Player = MixPlayer(a.Player, b.Player, t),
        Nav = MixNav(a.Nav, b.Nav, t),
        SongRow = MixSongRow(a.SongRow, b.SongRow, t),
        Hero = MixHero(a.Hero, b.Hero, t),
        Chip = MixChip(a.Chip, b.Chip, t),
        Ambient = MixAmbient(a.Ambient, b.Ambient, t),
        Surface = MixSurface(a.Surface, b.Surface, t),
        Line = MixLine(a.Line, b.Line, t),
        Accent = MixAccent(a.Accent, b.Accent, t),
        Text = MixTextTokens(a.Text, b.Text, t),
        Field = MixField(a.Field, b.Field, t),
        Popup = MixPopup(a.Popup, b.Popup, t),
        Segmented = MixSegmented(a.Segmented, b.Segmented, t),
        Effect = MixEffect(a.Effect, b.Effect, t),
        Media = MixMedia(a.Media, b.Media, t),
        Caption = MixText(a.Caption, b.Caption, t),
        Body = MixText(a.Body, b.Body, t),
        BodyStrong = MixText(a.BodyStrong, b.BodyStrong, t),
        Title = MixText(a.Title, b.Title, t),
        Display = MixText(a.Display, b.Display, t),
    };

    private static CardTokens MixCard(in CardTokens a, in CardTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        Border = C(a.Border, b.Border, t),
        SelectedBackground = C(a.SelectedBackground, b.SelectedBackground, t),
        HoverBackground = C(a.HoverBackground, b.HoverBackground, t),
        Shadow = C(a.Shadow, b.Shadow, t),
    };

    private static TableTokens MixTable(in TableTokens a, in TableTokens b, float t) => new()
    {
        HeaderText = C(a.HeaderText, b.HeaderText, t),
        RowText = C(a.RowText, b.RowText, t),
        SecondaryText = C(a.SecondaryText, b.SecondaryText, t),
        IndexText = C(a.IndexText, b.IndexText, t),
        Divider = C(a.Divider, b.Divider, t),
        SelectedRow = C(a.SelectedRow, b.SelectedRow, t),
        HoverRow = C(a.HoverRow, b.HoverRow, t),
    };

    private static PlayerTokens MixPlayer(in PlayerTokens a, in PlayerTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        Border = C(a.Border, b.Border, t),
        PrimaryText = C(a.PrimaryText, b.PrimaryText, t),
        SecondaryText = C(a.SecondaryText, b.SecondaryText, t),
        Accent = C(a.Accent, b.Accent, t),
        Track = C(a.Track, b.Track, t),
        TrackFill = C(a.TrackFill, b.TrackFill, t),
        PrimaryButtonBackground = C(a.PrimaryButtonBackground, b.PrimaryButtonBackground, t),
        OnPrimaryButton = C(a.OnPrimaryButton, b.OnPrimaryButton, t),
        GlassTop = C(a.GlassTop, b.GlassTop, t),
        GlassBottom = C(a.GlassBottom, b.GlassBottom, t),
        GlassRim = C(a.GlassRim, b.GlassRim, t),
        ProgressTrack = C(a.ProgressTrack, b.ProgressTrack, t),
        ProgressFill = C(a.ProgressFill, b.ProgressFill, t),
        Thumb = C(a.Thumb, b.Thumb, t),
        QualityBackground = C(a.QualityBackground, b.QualityBackground, t),
        QualityText = C(a.QualityText, b.QualityText, t),
    };

    private static NavTokens MixNav(in NavTokens a, in NavTokens b, float t) => new()
    {
        NormalText = C(a.NormalText, b.NormalText, t),
        SelectedText = C(a.SelectedText, b.SelectedText, t),
        NormalIcon = C(a.NormalIcon, b.NormalIcon, t),
        SelectedIcon = C(a.SelectedIcon, b.SelectedIcon, t),
        HoverBackground = C(a.HoverBackground, b.HoverBackground, t),
        SelectedBackground = C(a.SelectedBackground, b.SelectedBackground, t),
        SectionText = C(a.SectionText, b.SectionText, t),
        ItemText = C(a.ItemText, b.ItemText, t),
        ActiveIndicator = C(a.ActiveIndicator, b.ActiveIndicator, t),
    };

    private static SongRowTokens MixSongRow(in SongRowTokens a, in SongRowTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        SelectedBackground = C(a.SelectedBackground, b.SelectedBackground, t),
        HoverBackground = C(a.HoverBackground, b.HoverBackground, t),
        PrimaryText = C(a.PrimaryText, b.PrimaryText, t),
        SecondaryText = C(a.SecondaryText, b.SecondaryText, t),
        Divider = C(a.Divider, b.Divider, t),
    };

    private static HeroTokens MixHero(in HeroTokens a, in HeroTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        GradientFrom = C(a.GradientFrom, b.GradientFrom, t),
        GradientTo = C(a.GradientTo, b.GradientTo, t),
        TitleText = C(a.TitleText, b.TitleText, t),
        SubtitleText = C(a.SubtitleText, b.SubtitleText, t),
        Scrim = C(a.Scrim, b.Scrim, t),
        Shadow = C(a.Shadow, b.Shadow, t),
        ActionBackground = C(a.ActionBackground, b.ActionBackground, t),
        ActionHoverBackground = C(a.ActionHoverBackground, b.ActionHoverBackground, t),
        ActionText = C(a.ActionText, b.ActionText, t),
        ControlFill = C(a.ControlFill, b.ControlFill, t),
        ControlFillHover = C(a.ControlFillHover, b.ControlFillHover, t),
        ControlBorder = C(a.ControlBorder, b.ControlBorder, t),
        RowActive = C(a.RowActive, b.RowActive, t),
        RowHover = C(a.RowHover, b.RowHover, t),
        RowActionBorder = C(a.RowActionBorder, b.RowActionBorder, t),
        PillHoverAlpha = F(a.PillHoverAlpha, b.PillHoverAlpha, t),
    };

    private static ChipTokens MixChip(in ChipTokens a, in ChipTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        Border = C(a.Border, b.Border, t),
        Text = C(a.Text, b.Text, t),
    };

    private static AmbientTokens MixAmbient(in AmbientTokens a, in AmbientTokens b, float t) => new()
    {
        BackdropTop = C(a.BackdropTop, b.BackdropTop, t),
        BackdropBottom = C(a.BackdropBottom, b.BackdropBottom, t),
        GlowPrimary = C(a.GlowPrimary, b.GlowPrimary, t),
        GlowSecondary = C(a.GlowSecondary, b.GlowSecondary, t),
        GlowTertiary = C(a.GlowTertiary, b.GlowTertiary, t),
        Scrim = C(a.Scrim, b.Scrim, t),
        ScrimBorder = C(a.ScrimBorder, b.ScrimBorder, t),
        ScrimText = C(a.ScrimText, b.ScrimText, t),
        ScrimTextDim = C(a.ScrimTextDim, b.ScrimTextDim, t),
    };

    private static SurfaceTokens MixSurface(in SurfaceTokens a, in SurfaceTokens b, float t) => new()
    {
        Canvas = C(a.Canvas, b.Canvas, t),
        CanvasBottom = C(a.CanvasBottom, b.CanvasBottom, t),
        Panel = C(a.Panel, b.Panel, t),
        Base = C(a.Base, b.Base, t),
        Alt = C(a.Alt, b.Alt, t),
        Active = C(a.Active, b.Active, t),
    };

    private static LineTokens MixLine(in LineTokens a, in LineTokens b, float t) => new()
    {
        Border = C(a.Border, b.Border, t),
        BorderStrong = C(a.BorderStrong, b.BorderStrong, t),
        Hairline = C(a.Hairline, b.Hairline, t),
        HairlineStrong = C(a.HairlineStrong, b.HairlineStrong, t),
        Track = C(a.Track, b.Track, t),
        Shadow = C(a.Shadow, b.Shadow, t),
        ShadowStrong = C(a.ShadowStrong, b.ShadowStrong, t),
        ShadowHover = C(a.ShadowHover, b.ShadowHover, t),
        Tick = C(a.Tick, b.Tick, t),
    };

    private static AccentTokens MixAccent(in AccentTokens a, in AccentTokens b, float t) => new()
    {
        Primary = C(a.Primary, b.Primary, t),
        GradientTo = C(a.GradientTo, b.GradientTo, t),
        Alt = C(a.Alt, b.Alt, t),
        Cool = C(a.Cool, b.Cool, t),
        Gold = C(a.Gold, b.Gold, t),
        Warm = C(a.Warm, b.Warm, t),
        Soft = C(a.Soft, b.Soft, t),
        SoftTo = C(a.SoftTo, b.SoftTo, t),
        SoftClear = C(a.SoftClear, b.SoftClear, t),
        SoftRim = C(a.SoftRim, b.SoftRim, t),
        CoolFill = C(a.CoolFill, b.CoolFill, t),
        CoolRim = C(a.CoolRim, b.CoolRim, t),
        GoldFill = C(a.GoldFill, b.GoldFill, t),
        GoldRim = C(a.GoldRim, b.GoldRim, t),
        OnPrimary = C(a.OnPrimary, b.OnPrimary, t),
    };

    private static TextTokens MixTextTokens(in TextTokens a, in TextTokens b, float t) => new()
    {
        Primary = C(a.Primary, b.Primary, t),
        Secondary = C(a.Secondary, b.Secondary, t),
        Muted = C(a.Muted, b.Muted, t),
    };

    private static FieldTokens MixField(in FieldTokens a, in FieldTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        Border = C(a.Border, b.Border, t),
        KeycapBackground = C(a.KeycapBackground, b.KeycapBackground, t),
        KeycapBorder = C(a.KeycapBorder, b.KeycapBorder, t),
    };

    private static PopupTokens MixPopup(in PopupTokens a, in PopupTokens b, float t) => new()
    {
        Background = C(a.Background, b.Background, t),
        Border = C(a.Border, b.Border, t),
        HoverBackground = C(a.HoverBackground, b.HoverBackground, t),
    };

    private static SegmentedTokens MixSegmented(in SegmentedTokens a, in SegmentedTokens b, float t) => new()
    {
        TrackTop = C(a.TrackTop, b.TrackTop, t),
        TrackBottom = C(a.TrackBottom, b.TrackBottom, t),
        TrackBorder = C(a.TrackBorder, b.TrackBorder, t),
        ThumbTop = C(a.ThumbTop, b.ThumbTop, t),
        ThumbBottom = C(a.ThumbBottom, b.ThumbBottom, t),
        ThumbBorder = C(a.ThumbBorder, b.ThumbBorder, t),
        HoverFill = C(a.HoverFill, b.HoverFill, t),
        SelectedText = C(a.SelectedText, b.SelectedText, t),
        Shadow = C(a.Shadow, b.Shadow, t),
    };

    private static EffectTokens MixEffect(in EffectTokens a, in EffectTokens b, float t) => new()
    {
        Scrim = C(a.Scrim, b.Scrim, t),
        ScrimClear = C(a.ScrimClear, b.ScrimClear, t),
        WhiteScrim = C(a.WhiteScrim, b.WhiteScrim, t),
        WhiteRim = C(a.WhiteRim, b.WhiteRim, t),
        WhiteText = C(a.WhiteText, b.WhiteText, t),
        GlowPrimary = C(a.GlowPrimary, b.GlowPrimary, t),
        GlowSecondary = C(a.GlowSecondary, b.GlowSecondary, t),
        GlassTint = C(a.GlassTint, b.GlassTint, t),
        GlassRim = C(a.GlassRim, b.GlassRim, t),
        PopoverGlassTint = C(a.PopoverGlassTint, b.PopoverGlassTint, t),
        ToastFill = C(a.ToastFill, b.ToastFill, t),
        ToastBorder = C(a.ToastBorder, b.ToastBorder, t),
        ToastText = C(a.ToastText, b.ToastText, t),
        Overlay = C(a.Overlay, b.Overlay, t),
        Like = C(a.Like, b.Like, t),
        Live = C(a.Live, b.Live, t),
        ChromeIcon = C(a.ChromeIcon, b.ChromeIcon, t),
        CardShadow = C(a.CardShadow, b.CardShadow, t),
        CardShadowHover = C(a.CardShadowHover, b.CardShadowHover, t),
    };

    private static MediaTokens MixMedia(in MediaTokens a, in MediaTokens b, float t) => new()
    {
        WashPrimaryTarget = C(a.WashPrimaryTarget, b.WashPrimaryTarget, t),
        WashSecondaryTarget = C(a.WashSecondaryTarget, b.WashSecondaryTarget, t),
        WashGlowTarget = C(a.WashGlowTarget, b.WashGlowTarget, t),
        WashGlowSideTarget = C(a.WashGlowSideTarget, b.WashGlowSideTarget, t),
        WashPrimarySourceMix = F(a.WashPrimarySourceMix, b.WashPrimarySourceMix, t),
        WashPrimaryTargetMix = F(a.WashPrimaryTargetMix, b.WashPrimaryTargetMix, t),
        WashSecondarySourceMix = F(a.WashSecondarySourceMix, b.WashSecondarySourceMix, t),
        WashSecondaryTargetMix = F(a.WashSecondaryTargetMix, b.WashSecondaryTargetMix, t),
        WashGlowMix = F(a.WashGlowMix, b.WashGlowMix, t),
        WashGlowAlpha = F(a.WashGlowAlpha, b.WashGlowAlpha, t),
        WashGlowSideMix = F(a.WashGlowSideMix, b.WashGlowSideMix, t),
        WashGlowSideAlpha = F(a.WashGlowSideAlpha, b.WashGlowSideAlpha, t),
        SurfaceShadow = C(a.SurfaceShadow, b.SurfaceShadow, t),
        SurfaceBorder = C(a.SurfaceBorder, b.SurfaceBorder, t),
        CoverShadow = C(a.CoverShadow, b.CoverShadow, t),
        CoverShadowHover = C(a.CoverShadowHover, b.CoverShadowHover, t),
        CoverBorder = C(a.CoverBorder, b.CoverBorder, t),
        HaloCoverBorder = C(a.HaloCoverBorder, b.HaloCoverBorder, t),
        CoverHoverBorder = C(a.CoverHoverBorder, b.CoverHoverBorder, t),
        PlaceholderTarget = C(a.PlaceholderTarget, b.PlaceholderTarget, t),
        PlaceholderHighlightMix = F(a.PlaceholderHighlightMix, b.PlaceholderHighlightMix, t),
        PlaceholderShadeMix = F(a.PlaceholderShadeMix, b.PlaceholderShadeMix, t),
        DetailPrimaryTarget = C(a.DetailPrimaryTarget, b.DetailPrimaryTarget, t),
        DetailSecondaryTarget = C(a.DetailSecondaryTarget, b.DetailSecondaryTarget, t),
        DetailPrimaryMix = F(a.DetailPrimaryMix, b.DetailPrimaryMix, t),
        DetailSecondaryMix = F(a.DetailSecondaryMix, b.DetailSecondaryMix, t),
        DetailSecondaryTargetMix = F(a.DetailSecondaryTargetMix, b.DetailSecondaryTargetMix, t),
        DetailGlowPrimaryTarget = C(a.DetailGlowPrimaryTarget, b.DetailGlowPrimaryTarget, t),
        DetailGlowSecondaryTarget = C(a.DetailGlowSecondaryTarget, b.DetailGlowSecondaryTarget, t),
        DetailGlowPrimaryMix = F(a.DetailGlowPrimaryMix, b.DetailGlowPrimaryMix, t),
        DetailGlowPrimaryAlpha = F(a.DetailGlowPrimaryAlpha, b.DetailGlowPrimaryAlpha, t),
        DetailGlowSecondaryMix = F(a.DetailGlowSecondaryMix, b.DetailGlowSecondaryMix, t),
        DetailGlowSecondaryAlpha = F(a.DetailGlowSecondaryAlpha, b.DetailGlowSecondaryAlpha, t),
        DetailInk = C(a.DetailInk, b.DetailInk, t),
        DetailInkDim = C(a.DetailInkDim, b.DetailInkDim, t),
        DetailInkFaint = C(a.DetailInkFaint, b.DetailInkFaint, t),
        DetailHalo = C(a.DetailHalo, b.DetailHalo, t),
        VinylHaloRadiusFactor = F(a.VinylHaloRadiusFactor, b.VinylHaloRadiusFactor, t),
        VinylBaseTarget = C(a.VinylBaseTarget, b.VinylBaseTarget, t),
        VinylBaseMix = F(a.VinylBaseMix, b.VinylBaseMix, t),
        VinylBaseAlpha = F(a.VinylBaseAlpha, b.VinylBaseAlpha, t),
        VinylEdgeBlend = F(a.VinylEdgeBlend, b.VinylEdgeBlend, t),
        VinylGroove = C(a.VinylGroove, b.VinylGroove, t),
        VinylSheenPrimary = F(a.VinylSheenPrimary, b.VinylSheenPrimary, t),
        VinylSheenSecondary = F(a.VinylSheenSecondary, b.VinylSheenSecondary, t),
        VinylControlMin = F(a.VinylControlMin, b.VinylControlMin, t),
        VinylControlMax = F(a.VinylControlMax, b.VinylControlMax, t),
        ControlInkDark = C(a.ControlInkDark, b.ControlInkDark, t),
        ControlInkLight = C(a.ControlInkLight, b.ControlInkLight, t),
    };
}
