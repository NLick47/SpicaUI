using System;
using Spica.Abstractions;

namespace Spica.Runtime;

internal sealed class StyleSet<T> where T : struct
{
    public T Base;

    private T[] _values = [];
    private bool[] _defined = [];

    public ref readonly T BaseRef => ref Base;

    public void Set(int id, T value)
    {
        if (id <= 0)
        {
            Base = value;
            return;
        }
        if (id >= _values.Length)
        {
            int size = Math.Max(id + 1, _values.Length * 2);
            Array.Resize(ref _values, size);
            Array.Resize(ref _defined, size);
        }
        _values[id] = value;
        _defined[id] = true;
    }

    public bool TryIndex(int id, out int index)
    {
        if (id > 0 && id < _defined.Length && _defined[id])
        {
            index = id;
            return true;
        }
        index = 0;
        return false;
    }

    public ref readonly T At(int index) => ref _values[index];
}

public sealed class ThemeStyles
{
    internal ThemeStyles() { }

    internal readonly StyleSet<ButtonStyle> Buttons = new();
    internal readonly StyleSet<CheckboxStyle> Checkboxes = new();
    internal readonly StyleSet<RadioStyle> Radios = new();
    internal readonly StyleSet<SwitchStyle> Switches = new();
    internal readonly StyleSet<SliderStyle> Sliders = new();
    internal readonly StyleSet<ProgressStyle> Progresses = new();
    internal readonly StyleSet<FieldStyle> Fields = new();
    internal readonly StyleSet<TabsStyle> TabsSet = new();
    internal readonly StyleSet<SegmentedStyle> Segmenteds = new();
    internal readonly StyleSet<ListStyle> Lists = new();
    internal readonly StyleSet<TableStyle> Tables = new();
    internal readonly StyleSet<ChipStyle> Chips = new();
    internal readonly StyleSet<CardStyle> Cards = new();
    internal readonly StyleSet<RowStyle> Rows = new();
    internal readonly StyleSet<NavStyle> Navs = new();
    internal readonly StyleSet<ScrollBarStyle> ScrollBars = new();
    internal readonly StyleSet<MenuStyle> Menus = new();
    internal readonly StyleSet<TooltipStyle> Tooltips = new();
    internal readonly StyleSet<ToastStyle> Toasts = new();
    internal readonly StyleSet<ModalStyle> Modals = new();
    internal readonly StyleSet<ChromeStyle> TitleBars = new();

    public ButtonStyle Button { get => Buttons.Base; set => Buttons.Base = value; }
    public CheckboxStyle Checkbox { get => Checkboxes.Base; set => Checkboxes.Base = value; }
    public RadioStyle Radio { get => Radios.Base; set => Radios.Base = value; }
    public SwitchStyle Switch { get => Switches.Base; set => Switches.Base = value; }
    public SliderStyle Slider { get => Sliders.Base; set => Sliders.Base = value; }
    public ProgressStyle Progress { get => Progresses.Base; set => Progresses.Base = value; }
    public FieldStyle Field { get => Fields.Base; set => Fields.Base = value; }
    public TabsStyle Tabs { get => TabsSet.Base; set => TabsSet.Base = value; }
    public SegmentedStyle Segmented { get => Segmenteds.Base; set => Segmenteds.Base = value; }
    public ListStyle List { get => Lists.Base; set => Lists.Base = value; }
    public TableStyle Table { get => Tables.Base; set => Tables.Base = value; }
    public ChipStyle Chip { get => Chips.Base; set => Chips.Base = value; }
    public CardStyle Card { get => Cards.Base; set => Cards.Base = value; }
    public RowStyle Row { get => Rows.Base; set => Rows.Base = value; }
    public NavStyle Nav { get => Navs.Base; set => Navs.Base = value; }
    public ScrollBarStyle ScrollBar { get => ScrollBars.Base; set => ScrollBars.Base = value; }
    public MenuStyle Menu { get => Menus.Base; set => Menus.Base = value; }
    public TooltipStyle Tooltip { get => Tooltips.Base; set => Tooltips.Base = value; }
    public ToastStyle Toast { get => Toasts.Base; set => Toasts.Base = value; }
    public ModalStyle Modal { get => Modals.Base; set => Modals.Base = value; }
    public ChromeStyle Chrome { get => TitleBars.Base; set => TitleBars.Base = value; }

    public void SetButton(Variant variant, ButtonStyle style) => Buttons.Set(variant.Id, style);

    public ButtonStyle GetButton(Variant variant)
        => Buttons.TryIndex(variant.Id, out int index) ? Buttons.At(index) : Buttons.Base;
    public void SetCheckbox(Variant variant, CheckboxStyle style) => Checkboxes.Set(variant.Id, style);
    public void SetRadio(Variant variant, RadioStyle style) => Radios.Set(variant.Id, style);
    public void SetSwitch(Variant variant, SwitchStyle style) => Switches.Set(variant.Id, style);
    public void SetSlider(Variant variant, SliderStyle style) => Sliders.Set(variant.Id, style);
    public void SetProgress(Variant variant, ProgressStyle style) => Progresses.Set(variant.Id, style);
    public void SetField(Variant variant, FieldStyle style) => Fields.Set(variant.Id, style);
    public void SetTabs(Variant variant, TabsStyle style) => TabsSet.Set(variant.Id, style);
    public void SetSegmented(Variant variant, SegmentedStyle style) => Segmenteds.Set(variant.Id, style);
    public void SetList(Variant variant, ListStyle style) => Lists.Set(variant.Id, style);
    public void SetTable(Variant variant, TableStyle style) => Tables.Set(variant.Id, style);
    public void SetChip(Variant variant, ChipStyle style) => Chips.Set(variant.Id, style);
    public void SetCard(Variant variant, CardStyle style) => Cards.Set(variant.Id, style);
    public void SetRow(Variant variant, RowStyle style) => Rows.Set(variant.Id, style);
    public void SetNav(Variant variant, NavStyle style) => Navs.Set(variant.Id, style);
    public void SetScrollBar(Variant variant, ScrollBarStyle style) => ScrollBars.Set(variant.Id, style);
    public void SetMenu(Variant variant, MenuStyle style) => Menus.Set(variant.Id, style);
    public void SetTooltip(Variant variant, TooltipStyle style) => Tooltips.Set(variant.Id, style);
    public void SetToast(Variant variant, ToastStyle style) => Toasts.Set(variant.Id, style);
    public void SetModal(Variant variant, ModalStyle style) => Modals.Set(variant.Id, style);
    public void SetChrome(Variant variant, ChromeStyle style) => TitleBars.Set(variant.Id, style);

    public static ThemeStyles Create(Theme theme)
    {
        var p = theme.Palette;
        var m = theme.Metrics;
        var tok = theme.ResolvedTokens;
        var scale = theme.TypeScale;
        float bw = m.BorderWidth;

        static BoxStyle Box(Color fill, Color border, float borderWidth, float radius, float padding = 0f) => new()
        {
            Fill = fill,
            Border = border,
            BorderWidth = borderWidth,
            Radius = radius,
            Padding = padding,
        };

        TextStyle Text(Color color, float size = 0f, bool bold = false) => new()
        {
            Color = color,
            Scale = size > 0f ? scale.SnapScale(scale.ScaleFor(size)) : 1f,
            Bold = bold,
            AlignY = 0.5f,
            AlignX = 0f,
        };

        // 实心按钮：上亮下暗的细渐变，悬停整体提亮、按下整体压暗
        static BoxStyle Solid(Color fill, float radius, float padding, float lift, float sink) => new()
        {
            Fill = fill,
            Gradient = Gradient.Vertical(Color.Lerp(fill, Color.White, lift), Color.Lerp(fill, Color.Black, sink)),
            Border = Color.Transparent,
            BorderWidth = 0f,
            Radius = radius,
            Padding = padding,
        };

        var styles = new ThemeStyles();

        styles.Button = new ButtonStyle
        {
            Body = Look.Of(
                Box(p.SurfaceRaised, p.Border, bw, m.Radius, m.PaddingX),
                hover: Box(p.SurfaceHover, p.BorderStrong, bw, m.Radius, m.PaddingX),
                pressed: Box(p.SurfaceActive, p.BorderStrong, bw, m.Radius, m.PaddingX),
                disabled: Box(p.SurfaceRaised.WithAlpha(0.5f), p.Border.WithAlpha(0.5f), bw, m.Radius, m.PaddingX)),
            Label = Look.Of(
                Text(p.Text),
                hover: Text(p.Text),
                pressed: Text(p.Text),
                focused: Text(p.Text),
                selected: Text(p.Text),
                disabled: Text(p.TextDisabled)),
        };

        styles.SetButton(Variants.Primary, new ButtonStyle
        {
            Body = Look.Of(
                Solid(p.Accent, m.Radius, m.PaddingX, 0.10f, 0.06f),
                hover: Solid(p.Accent, m.Radius, m.PaddingX, 0.20f, 0.0f),
                pressed: Solid(p.Accent, m.Radius, m.PaddingX, 0.0f, 0.16f),
                focused: Solid(p.Accent, m.Radius, m.PaddingX, 0.10f, 0.06f),
                selected: Solid(p.Accent, m.Radius, m.PaddingX, 0.10f, 0.06f),
                disabled: Box(p.Accent.WithAlpha(0.4f), Color.Transparent, 0f, m.Radius, m.PaddingX)),
            Label = Look.Of(
                Text(p.AccentText),
                disabled: Text(p.AccentText.WithAlpha(0.6f))),
        });

        styles.SetButton(Variants.Danger, new ButtonStyle
        {
            Body = Look.Of(
                Solid(p.Danger, m.Radius, m.PaddingX, 0.10f, 0.06f),
                hover: Solid(p.Danger, m.Radius, m.PaddingX, 0.20f, 0.0f),
                pressed: Solid(p.Danger, m.Radius, m.PaddingX, 0.0f, 0.18f),
                disabled: Box(p.Danger.WithAlpha(0.4f), Color.Transparent, 0f, m.Radius, m.PaddingX)),
            Label = Look.Of(
                Text(Color.White),
                disabled: Text(Color.White.WithAlpha(0.6f))),
        });

        styles.SetButton(Variants.Ghost, new ButtonStyle
        {
            Body = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(p.SurfaceHover, Color.Transparent, 0f, m.RadiusSmall),
                pressed: Box(p.SurfaceActive, Color.Transparent, 0f, m.RadiusSmall)),
            Label = Look.Of(
                Text(p.Text),
                pressed: Text(p.Text),
                disabled: Text(p.TextDisabled)),
        });

        styles.Checkbox = new CheckboxStyle
        {
            Border = Look.Of(p.Border,
                hover: p.BorderStrong,
                selected: p.Accent,
                disabled: p.Border.WithAlpha(0.5f)),
            Fill = Look.Of(p.SurfaceSunken,
                hover: Color.Lerp(p.SurfaceSunken, p.SurfaceHover, 0.55f),
                selected: p.Accent,
                disabled: p.SurfaceSunken.WithAlpha(0.5f)),
            Mark = Look.Of(Color.Transparent,
                selected: p.AccentText,
                disabled: p.TextDisabled),
            Label = Look.Of(Text(p.TextDim),
                hover: Text(p.Text),
                selected: Text(p.Text),
                disabled: Text(p.TextDisabled)),
        };

        styles.Radio = new RadioStyle
        {
            Border = Look.Of(p.Border,
                hover: p.BorderStrong,
                selected: p.Accent,
                disabled: p.Border.WithAlpha(0.5f)),
            Fill = Look.Of(p.SurfaceSunken,
                hover: Color.Lerp(p.SurfaceSunken, p.SurfaceHover, 0.55f),
                selected: Color.Lerp(p.SurfaceSunken, p.Accent, 0.16f),
                disabled: p.SurfaceSunken.WithAlpha(0.5f)),
            Dot = Look.Of(Color.Transparent,
                selected: p.Accent,
                disabled: p.TextDisabled),
            Label = Look.Of(Text(p.TextDim),
                hover: Text(p.Text),
                selected: Text(p.Text),
                disabled: Text(p.TextDisabled)),
        };

        styles.Switch = new SwitchStyle
        {
            Track = Look.Of(
                Box(Color.Lerp(p.SurfaceSunken, p.SurfaceActive, 0.55f), p.Border, bw, 0f),
                hover: Box(Color.Lerp(p.SurfaceSunken, p.SurfaceActive, 0.78f), p.BorderStrong, bw, 0f),
                selected: Box(p.Accent, p.Accent.WithAlpha(0.55f), bw, 0f),
                disabled: Box(p.SurfaceActive.WithAlpha(0.45f), p.Border.WithAlpha(0.35f), bw, 0f)),
            Knob = Look.Of(Color.White, disabled: Color.White.WithAlpha(0.6f)),
            KnobShadow = Look.Of(p.Shadow.WithAlpha(0.45f), disabled: p.Shadow.WithAlpha(0.18f)),
        };

        styles.Slider = new SliderStyle
        {
            Track = Look.Of(Box(Color.Lerp(p.SurfaceSunken, p.SurfaceActive, 0.65f), Color.Transparent, 0f, 0f),
                disabled: Box(p.SurfaceActive.WithAlpha(0.35f), Color.Transparent, 0f, 0f)),
            Fill = Look.Of(p.Accent,
                hover: p.AccentHover,
                disabled: p.Accent.WithAlpha(0.4f)),
            Thumb = Look.Of(p.BorderStrong,
                hover: p.Accent,
                disabled: p.Border),
            ThumbInner = Look.Of(Color.White,
                disabled: Color.White.WithAlpha(0.55f)),
            Halo = Look.Of(Color.Transparent,
                hover: p.Accent.WithAlpha(0.10f),
                pressed: p.Accent.WithAlpha(0.08f)),
        };

        styles.Progress = new ProgressStyle
        {
            Track = Look.Of(Box(Color.Lerp(p.SurfaceSunken, p.SurfaceActive, 0.65f), Color.Transparent, 0f, 0f)),
            Fill = Look.Of(p.Accent),
        };

        styles.Field = new FieldStyle
        {
            Box = Look.Of(
                Box(p.SurfaceSunken, p.Border, bw, m.RadiusSmall, m.PaddingX),
                hover: Box(Color.Lerp(p.SurfaceSunken, p.SurfaceHover, 0.18f), p.BorderStrong, bw, m.RadiusSmall, m.PaddingX),
                focused: Box(p.SurfaceSunken, p.Accent, bw, m.RadiusSmall, m.PaddingX),
                disabled: Box(p.SurfaceSunken.WithAlpha(0.5f), p.Border.WithAlpha(0.35f), bw, m.RadiusSmall, m.PaddingX)),
            Text = Look.Of(Text(p.Text), disabled: Text(p.TextDisabled)),
            Placeholder = Look.Of(Color.Lerp(p.TextDisabled, p.TextDim, 0.55f),
                focused: p.TextDisabled,
                disabled: p.TextDisabled.WithAlpha(0.5f)),
            Caret = Look.Of(p.Text, disabled: p.TextDisabled),
            Selection = Look.Of(p.Accent.WithAlpha(0.28f)),
        };

        styles.Tabs = new TabsStyle
        {
            Label = Look.Of(Text(p.TextDim),
                hover: Text(p.Text),
                selected: Text(p.Text)),
            Indicator = Look.Of(Color.Transparent, selected: p.Accent),
            Divider = Look.Of(p.Border),
            HoverFill = Look.Of(Box(p.SurfaceHover.WithAlpha(0.55f), Color.Transparent, 0f, m.RadiusSmall)),
        };

        styles.Segmented = new SegmentedStyle
        {
            Track = Look.Of(Box(p.SurfaceSunken, p.Border, bw, m.Radius)),
            // 选中块是浮起来的浅色面，强调色留给主动作和选中指示
            Thumb = Look.Of(Box(Color.Lerp(p.SurfaceRaised, Color.White, 0.10f), Color.Transparent, 0f, MathF.Max(4f, m.Radius - 2f))),
            Hover = Look.Of(Box(p.SurfaceHover.WithAlpha(0.55f), Color.Transparent, 0f, MathF.Max(4f, m.Radius - 2f))),
            Label = Look.Of(Text(p.TextDim),
                hover: Text(p.Text),
                selected: Text(p.Text)),
            Shadow = p.Shadow.WithAlpha(0.5f),
        };

        styles.List = new ListStyle
        {
            Body = Look.Of(
                Box(p.SurfaceSunken, p.Border, bw, m.Radius),
                focused: Box(p.SurfaceSunken, p.Accent, bw, m.Radius)),
            Row = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(p.SurfaceHover, Color.Transparent, 0f, m.RadiusSmall),
                selected: Box(p.Accent.WithAlpha(0.22f), Color.Transparent, 0f, m.RadiusSmall)),
            Marker = Look.Of(Color.Transparent, selected: p.Accent),
            Label = Look.Of(Text(p.Text)),
        };

        styles.Table = new TableStyle
        {
            Row = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, 0f),
                hover: Box(tok.Table.HoverRow, Color.Transparent, 0f, 0f),
                selected: Box(tok.Table.SelectedRow, Color.Transparent, 0f, 0f)),
            Header = Look.Of(new TextStyle
            {
                Color = tok.Table.HeaderText,
                Scale = scale.SnapScale(scale.ScaleFor(scale.Smallest)),
                AlignY = 0.5f,
            }),
            Divider = Look.Of(tok.Table.Divider),
        };

        styles.Chip = new ChipStyle
        {
            Body = Look.Of(Box(tok.Chip.Background, tok.Chip.Border, bw, 999f)),
            Label = Look.Of(Text(tok.Chip.Text, scale.Smallest)),
        };

        styles.Card = new CardStyle
        {
            Body = Look.Of(Box(tok.Card.Background, tok.Card.Border, bw, 12f)),
        };

        styles.Row = new RowStyle
        {
            Body = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(tok.SongRow.HoverBackground, Color.Transparent, 0f, m.RadiusSmall),
                selected: Box(tok.SongRow.SelectedBackground, Color.Transparent, 0f, m.RadiusSmall)),
            Title = Look.Of(Text(tok.SongRow.PrimaryText), selected: Text(tok.SongRow.PrimaryText, bold: true)),
            Secondary = Look.Of(Text(tok.SongRow.SecondaryText)),
            Marker = Look.Of(Color.Transparent, selected: p.Accent),
        };

        styles.Nav = new NavStyle
        {
            Body = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(tok.Nav.HoverBackground, Color.Transparent, 0f, m.RadiusSmall),
                selected: Box(tok.Nav.SelectedBackground, Color.Transparent, 0f, m.RadiusSmall)),
            Icon = Look.Of(tok.Nav.NormalIcon, selected: tok.Nav.SelectedIcon),
            Label = Look.Of(Text(tok.Nav.NormalText), selected: Text(tok.Nav.SelectedText, bold: true)),
            Marker = Look.Of(Color.Transparent, selected: tok.Nav.ActiveIndicator),
        };

        styles.ScrollBar = new ScrollBarStyle
        {
            Thumb = Look.Of(tok.Table.IndexText.WithAlpha(0.42f),
                hover: tok.Table.SecondaryText.WithAlpha(0.62f),
                pressed: tok.Table.SecondaryText.WithAlpha(0.8f)),
        };

        styles.Menu = new MenuStyle
        {
            Body = Look.Of(Box(p.SurfaceRaised, p.BorderStrong, bw, m.RadiusSmall, m.Padding)),
            Item = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(p.Accent, Color.Transparent, 0f, m.RadiusSmall),
                pressed: Box(p.Accent, Color.Transparent, 0f, m.RadiusSmall),
                selected: Box(p.Accent, Color.Transparent, 0f, m.RadiusSmall)),
            Label = Look.Of(Text(p.Text),
                hover: Text(p.AccentText),
                pressed: Text(p.AccentText),
                selected: Text(p.AccentText),
                disabled: Text(p.TextDisabled)),
            Shortcut = Look.Of(Text(p.TextDim),
                hover: Text(p.AccentText),
                selected: Text(p.AccentText)),
            Divider = Look.Of(p.Border),
            Check = Look.Of(p.Accent, selected: p.AccentText),
            Icon = Look.Of(p.TextDim,
                hover: p.AccentText,
                pressed: p.AccentText,
                selected: p.AccentText,
                disabled: p.TextDisabled),
        };

        styles.Tooltip = new TooltipStyle
        {
            Body = Look.Of(Box(p.SurfaceRaised, p.BorderStrong, bw, m.RadiusSmall, m.Padding)),
            Label = Look.Of(Text(p.Text)),
        };

        styles.Toast = new ToastStyle
        {
            Body = Look.Of(Box(p.SurfaceRaised, p.BorderStrong, bw, m.RadiusSmall, m.Padding)),
            Label = Look.Of(Text(p.Text)),
            Accent = Look.Of(p.Success),
        };

        styles.Modal = new ModalStyle
        {
            Body = Look.Of(Box(p.SurfaceRaised, p.BorderStrong, bw, m.Radius, m.Padding)),
            Title = Look.Of(Text(p.Text, scale.SnapLogical(1.15f * scale.BaseSize))),
            Text = Look.Of(Text(p.TextDim)),
        };

        styles.Chrome = new ChromeStyle
        {
            Background = Look.Of(p.Surface),
            Button = Look.Of(
                Box(Color.Transparent, Color.Transparent, 0f, m.RadiusSmall),
                hover: Box(p.SurfaceHover, Color.Transparent, 0f, m.RadiusSmall)),
            Icon = Look.Of(p.TextDim, hover: p.Text),
            Divider = Look.Of(p.Border),
        };

        return styles;
    }
}

public readonly ref struct StyleResolver
{
    private readonly UiContext _ctx;

    internal StyleResolver(UiContext ctx) => _ctx = ctx;

    private ref readonly T Get<T>(StyleSet<T> set) where T : struct
    {
        for (int i = _ctx.VariantDepth - 1; i >= 0; i--)
        {
            if (set.TryIndex(_ctx.VariantStack[i], out int index)) return ref set.At(index);
        }
        return ref set.BaseRef;
    }

    public ref readonly ButtonStyle Button() => ref Get(_ctx.Theme.Styles.Buttons);
    public ref readonly CheckboxStyle Checkbox() => ref Get(_ctx.Theme.Styles.Checkboxes);
    public ref readonly RadioStyle Radio() => ref Get(_ctx.Theme.Styles.Radios);
    public ref readonly SwitchStyle Switch() => ref Get(_ctx.Theme.Styles.Switches);
    public ref readonly SliderStyle Slider() => ref Get(_ctx.Theme.Styles.Sliders);
    public ref readonly ProgressStyle Progress() => ref Get(_ctx.Theme.Styles.Progresses);
    public ref readonly FieldStyle Field() => ref Get(_ctx.Theme.Styles.Fields);
    public ref readonly TabsStyle Tabs() => ref Get(_ctx.Theme.Styles.TabsSet);
    public ref readonly SegmentedStyle Segmented() => ref Get(_ctx.Theme.Styles.Segmenteds);
    public ref readonly ListStyle List() => ref Get(_ctx.Theme.Styles.Lists);
    public ref readonly TableStyle Table() => ref Get(_ctx.Theme.Styles.Tables);
    public ref readonly ChipStyle Chip() => ref Get(_ctx.Theme.Styles.Chips);
    public ref readonly CardStyle Card() => ref Get(_ctx.Theme.Styles.Cards);
    public ref readonly RowStyle Row() => ref Get(_ctx.Theme.Styles.Rows);
    public ref readonly NavStyle Nav() => ref Get(_ctx.Theme.Styles.Navs);
    public ref readonly ScrollBarStyle ScrollBar() => ref Get(_ctx.Theme.Styles.ScrollBars);
    public ref readonly MenuStyle Menu() => ref Get(_ctx.Theme.Styles.Menus);
    public ref readonly TooltipStyle Tooltip() => ref Get(_ctx.Theme.Styles.Tooltips);
    public ref readonly ToastStyle Toast() => ref Get(_ctx.Theme.Styles.Toasts);
    public ref readonly ModalStyle Modal() => ref Get(_ctx.Theme.Styles.Modals);
    public ref readonly ChromeStyle Chrome() => ref Get(_ctx.Theme.Styles.TitleBars);
}
