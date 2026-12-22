using System;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Demo;

internal sealed partial class GalleryView
{
    private static readonly string[] PageNames = ["基础", "输入", "布局", "数据", "浮层", "自定义"];

    private static readonly IconId[] PageIcons =
        [IconId.Grid, IconId.Text, IconId.Sidebar, IconId.List, IconId.Layers, IconId.Star];

    private static readonly int[] PageIds =
    [
        WidgetId.Hash("gallery-nav-basic"),
        WidgetId.Hash("gallery-nav-input"),
        WidgetId.Hash("gallery-nav-layout"),
        WidgetId.Hash("gallery-nav-data"),
        WidgetId.Hash("gallery-nav-overlay"),
        WidgetId.Hash("gallery-nav-custom"),
    ];

    private static readonly string[] AppearanceOptions = ["自动", "深色", "浅色"];
    private static readonly string[] MotionOptions = ["快速", "标准", "舒缓"];

    private static readonly ResponsiveValue<float> ContentPads = new(16f, 24f, 32f);
    private static readonly ResponsiveValue<float> SidebarWidths = new(0f, 216f, 240f);
    private static readonly ResponsiveValue<float> TitleSizes = new(16f, 18f, 20f);

    private const float HeaderH = 60f;
    private const float CompactNavH = 52f;
    private const int PageData = 3;

    private readonly UiFrame[] _pages;
    private readonly UiFrame _tableCard, _listCard;
    private readonly CardSpec[] _basicsLeft, _basicsRight;
    private readonly CardSpec[] _inputLeft, _inputRight;
    private readonly CardSpec[] _layoutLeft, _layoutRight;
    private readonly CardSpec[] _overlayLeft, _overlayRight;
    private readonly CardSpec[] _customLeft, _customRight;

    private int _page;
    private double _pageAt;
    private ColorScheme? _schemeOverride;
    private int _accent;
    private int _motion;
    private readonly ThemeCatalog _catalog;

    private bool _modalOpen;

    public GalleryView(ColorScheme? schemeOverride)
    {
        _schemeOverride = schemeOverride;

        // 帧内不建闭包；数据页自己排版，不走滚动容器
        _pages = [DrawBasicsPage, DrawInputPage, DrawLayoutPage, DrawNothing, DrawOverlayPage, DrawCustomPage];
        _tableCard = CardTable;
        _listCard = CardList;

        _basicsLeft = [new CardSpec("按钮", CardButtons), new CardSpec("状态", CardStates), new CardSpec("标签", CardBadges)];
        _basicsRight = [new CardSpec("选择", CardChoices), new CardSpec("数值", CardValues)];
        _inputLeft = [new CardSpec("文本", CardText)];
        _inputRight = [new CardSpec("选择器", CardPickers), new CardSpec("回显", CardEcho)];
        _layoutLeft = [new CardSpec("网格", CardGrid)];
        _layoutRight = [new CardSpec("容器", CardPanel), new CardSpec("分栏", CardSplit)];
        _overlayLeft = [new CardSpec("对话框与提示", CardDialogs), new CardSpec("工具提示", CardTooltip)];
        _overlayRight = [new CardSpec("右键菜单", CardContextMenu)];
        _customLeft = [new CardSpec("星级评分", CardRating)];
        _customRight = [new CardSpec("环形仪表", CardGauge)];

        _menu =
        [
            new MenuEntry("复制", () => _lastAction = "复制"),
            new MenuEntry("粘贴", () => _lastAction = "粘贴"),
            new MenuEntry("禁用项", null, enabled: false),
            new MenuEntry("显示侧栏", () => _lastAction = "显示侧栏", checkable: true, isChecked: true),
            new MenuEntry("更多", null, submenu: new MenuEntry[]
            {
                new("子项 A", () => _lastAction = "子项 A"),
                new("子项 B", () => _lastAction = "子项 B"),
            }),
        ];

        // 截图用：SPICA_DEMO_PAGE=0..5 从某一页开始，SPICA_DEMO_MODAL=1 直接打开对话框
        if (int.TryParse(Environment.GetEnvironmentVariable("SPICA_DEMO_PAGE"), out int start)
            && start >= 0 && start < PageNames.Length)
        {
            _page = start;
        }
        _modalOpen = Environment.GetEnvironmentVariable("SPICA_DEMO_MODAL") is not null;
        _accent = ParseIndex("SPICA_DEMO_ACCENT", GalleryTheme.AccentCount);
        _motion = ParseIndex("SPICA_DEMO_MOTION", GalleryTheme.MotionCount);
        _catalog = new ThemeCatalog()
            .Add(new ThemeInfo("gallery-dark", "Gallery Dark", ThemeAppearance.Dark),
                () => GalleryTheme.Create(ColorScheme.Dark, _accent, _motion), isDefaultForAppearance: true)
            .Add(new ThemeInfo("gallery-light", "Gallery Light", ThemeAppearance.Light),
                () => GalleryTheme.Create(ColorScheme.Light, _accent, _motion), isDefaultForAppearance: true);
    }

    public ColorScheme? SchemeOverride => _schemeOverride;

    public IThemeCatalog Catalog => _catalog;

    public ThemeSelection Selection => _schemeOverride switch
    {
        ColorScheme.Dark => ThemeSelection.Of("gallery-dark"),
        ColorScheme.Light => ThemeSelection.Of("gallery-light"),
        _ => ThemeSelection.System,
    };

    public void Update(in HostFrame frame)
    {
    }

    public void Draw(ref Ui ui)
    {
        ui.HandleFocusNavigation();

        var ctx = ui.Context;
        var p = ui.Theme.Palette;
        float w = ctx.ViewportW, h = ctx.ViewportH;
        bool compact = ctx.SizeClass == SizeClass.Compact;
        float pad = ContentPads.For(ctx.SizeClass);
        float sideW = compact ? 0f : SidebarWidths.For(ctx.SizeClass);
        float navH = compact ? CompactNavH : 0f;

        ui.Fill(new Rect(0f, 0f, w, h), p.Background);

        if (!compact) DrawSidebar(ref ui, new Rect(0f, 0f, sideW, h));
        DrawHeader(ref ui, new Rect(sideW, 0f, w - sideW, HeaderH), compact);
        if (compact) DrawCompactNav(ref ui, new Rect(0f, HeaderH, w, navH));

        float top = HeaderH + navH + 20f;
        var content = new Rect(sideW + pad, top,
            MathF.Max(0f, w - sideW - pad * 2f),
            MathF.Max(0f, h - top - pad));

        // 遮罩在帧末才画，对话框开着时内容区不能再接收输入
        ctx.HitClip = _modalOpen ? new Rect(0f, 0f, 0f, 0f) : content;

        if (content.W > 120f && content.H > 80f)
        {
            if (_page == PageData) DrawDataPage(ref ui, content);
            else using (ui.Column(content, 0f))
                using (ui.ScrollView("gallery-page", content.H, _pages[_page])) { }

            // 换页时内容从底色里淡入
            float fade = ui.Anim(_pageAt, 0.2f);
            if (fade < 1f) ui.Fill(content, p.Background.WithAlpha(1f - fade));
        }

        ctx.HitClip = null;

        if (_modalOpen && ui.Modal("gallery-modal", "删除项目",
                "删除后无法恢复，确认继续？", "删除", "取消", ref _modalOpen))
        {
            ui.Notice("已删除");
        }

        ui.EndFrame();
    }

    private void ApplyTheme() => _catalog.Invalidate();

    private void SetPage(int index, double now)
    {
        if (index == _page) return;
        _page = index;
        _pageAt = now;
    }

    private static ColorScheme CurrentScheme(UiContext ctx)
        => ctx.SystemColorScheme == ColorScheme.Light ? ColorScheme.Light : ColorScheme.Dark;

    private void DrawHeader(ref Ui ui, in Rect area, bool compact)
    {
        var ctx = ui.Context;
        var p = ui.Theme.Palette;
        ui.Hairline(area.X, area.Bottom - 1f, area.W, false, p.Border);

        float pad = compact ? 16f : 28f;
        float titleSize = TitleSizes.For(ctx.SizeClass);
        ui.Text(PageNames[_page], new Rect(area.X + pad, area.Y, 160f, area.H),
            GalleryKit.Txt(p.Text, titleSize, bold: true));

        // 外观、强调色、动效从右往左排
        float segW = compact ? 150f : 168f;
        float y = area.CenterY - 17f;
        float x = area.Right - pad;

        var motionRect = new Rect(x - segW, y, segW, 34f);
        x = motionRect.X - 8f - HeaderLabel(ref ui, area, "动效", motionRect.X - 8f, compact);
        x -= 18f;

        float swatchW = GalleryTheme.AccentCount * 20f + (GalleryTheme.AccentCount - 1) * 12f;
        var swatchRect = new Rect(x - swatchW, y, swatchW, 34f);
        x = swatchRect.X - 8f - HeaderLabel(ref ui, area, "强调色", swatchRect.X - 8f, compact);
        x -= 18f;

        var appearanceRect = new Rect(x - segW, y, segW, 34f);
        HeaderLabel(ref ui, area, "外观", appearanceRect.X - 8f, compact);

        using (ui.Column(motionRect, 0f))
        {
            int next = ui.Segmented("gallery-motion", MotionOptions, _motion, segW);
            if (next != _motion)
            {
                _motion = next;
                ApplyTheme();
            }
        }

        using (ui.Column(swatchRect, 0f))
        {
            int next = ui.AccentSwatches("gallery-accent",
                _schemeOverride ?? CurrentScheme(ctx), _accent);
            if (next != _accent)
            {
                _accent = next;
                ApplyTheme();
            }
        }

        using (ui.Column(appearanceRect, 0f))
        {
            int appearance = _schemeOverride is null ? 0 : _schemeOverride == ColorScheme.Dark ? 1 : 2;
            int next = ui.Segmented("gallery-appearance", AppearanceOptions, appearance, segW);
            if (next != appearance)
            {
                _schemeOverride = next switch
                {
                    1 => ColorScheme.Dark,
                    2 => ColorScheme.Light,
                    _ => null,
                };
            }
        }
    }

    // 控件左边的小标签，窄窗口下不画；返回占用的宽度
    private static float HeaderLabel(ref Ui ui, in Rect area, string text, float right, bool compact)
    {
        if (compact) return 0f;
        var p = ui.Theme.Palette;
        float w = ui.MeasureText(text, GalleryTheme.ScaleFor(12f));
        ui.Text(text, new Rect(right - w, area.Y, w + 1f, area.H), GalleryKit.Txt(p.TextDim, 12f, alignX: 1f));
        return w;
    }

    private void DrawCompactNav(ref Ui ui, in Rect area)
    {
        ui.Hairline(area.X, area.Bottom - 1f, area.W, false, ui.Theme.Palette.Border);

        float pad = 16f;
        var rect = new Rect(area.X + pad, area.Y + 9f, MathF.Max(0f, area.W - pad * 2f), 34f);
        using (ui.Column(rect, 0f))
        {
            int next = ui.Segmented("gallery-nav-compact", PageNames, _page, rect.W);
            if (next != _page) SetPage(next, ui.Now);
        }
    }

    private void DrawSidebar(ref Ui ui, in Rect area)
    {
        var t = ui.Theme;
        var p = t.Palette;
        ui.Fill(area, GalleryTheme.Sidebar(_schemeOverride ?? CurrentScheme(ui.Context)));
        ui.Hairline(area.Right - 1f, 0f, area.H, true, p.Border);

        float x = area.X + 12f;
        float y = area.Y + 14f;
        float rowW = MathF.Max(0f, area.W - 24f);
        float toggle = (float)t.Motion.ToggleSeconds * 0.5f;

        for (int i = 0; i < PageNames.Length; i++)
        {
            var row = new Rect(x, y, rowW, 40f);
            var st = ui.Action(PageIds[i], row, focusRadius: 10f);
            float on = ui.AnimValue(PageIds[i] ^ 0x4E4156, i == _page ? 1f : 0f, toggle);

            if (on > 0.01f || st.HoverT > 0.01f)
            {
                var hover = Color.Lerp(Color.Transparent, p.SurfaceHover, st.HoverT * (1f - on));
                ui.Box(row, GalleryKit.FillStyle(Color.Lerp(hover, p.Accent.WithAlpha(0.16f), on), 10f));
            }

            var icon = new Rect(row.X + 12f, row.CenterY - 9f, 18f, 18f);
            var ink = Color.Lerp(Color.Lerp(p.TextDim, p.Text, st.HoverT), p.Accent, on);
            ui.Icon(PageIcons[i], icon, ink);
            ui.Text(PageNames[i], new Rect(icon.Right + 10f, row.Y, MathF.Max(0f, row.W - 54f), row.H),
                GalleryKit.Txt(Color.Lerp(p.TextDim, p.Text, MathF.Max(st.HoverT, on)), 13f, bold: i == _page));

            if (st.Clicked || st.Activated) SetPage(i, ui.Now);
            y += 44f;
        }
    }

    // 两列卡片，窄窗口合成一列；卡片高度各自量出来，不拉伸
    private void DrawCardColumns(ref Ui ui, scoped ReadOnlySpan<CardSpec> left, scoped ReadOnlySpan<CardSpec> right)
    {
        var ctx = ui.Context;
        const float gap = 14f;
        ref var frame = ref ctx.LayoutStack[ctx.LayoutDepth - 1];
        float x = frame.Content.X, y = frame.Content.Y, w = frame.Content.W;

        if (ctx.SizeClass == SizeClass.Compact)
        {
            int count = left.Length + right.Length;
            Span<float> heights = stackalloc float[count];
            float total = 0f;
            for (int i = 0; i < count; i++)
            {
                var spec = i < left.Length ? left[i] : right[i - left.Length];
                heights[i] = GalleryKit.MeasureCard(ref ui, x, y, w, spec.Build);
                total += heights[i] + gap;
            }

            ui.Line(MathF.Max(0f, total - gap));
            float cy = y;
            for (int i = 0; i < count; i++)
            {
                var spec = i < left.Length ? left[i] : right[i - left.Length];
                ui.Card(new Rect(x, cy, w, heights[i]), spec.Title, spec.Build);
                cy += heights[i] + gap;
            }
            return;
        }

        float colW = (w - gap) * 0.5f;
        float rightX = x + colW + gap;
        Span<float> leftH = stackalloc float[left.Length];
        Span<float> rightH = stackalloc float[right.Length];
        float leftTotal = 0f, rightTotal = 0f;
        for (int i = 0; i < left.Length; i++)
        {
            leftH[i] = GalleryKit.MeasureCard(ref ui, x, y, colW, left[i].Build);
            leftTotal += leftH[i] + gap;
        }
        for (int i = 0; i < right.Length; i++)
        {
            rightH[i] = GalleryKit.MeasureCard(ref ui, rightX, y, colW, right[i].Build);
            rightTotal += rightH[i] + gap;
        }

        ui.Line(MathF.Max(0f, MathF.Max(leftTotal, rightTotal) - gap));
        float ly = y, ry = y;
        for (int i = 0; i < left.Length; i++)
        {
            ui.Card(new Rect(x, ly, colW, leftH[i]), left[i].Title, left[i].Build);
            ly += leftH[i] + gap;
        }
        for (int i = 0; i < right.Length; i++)
        {
            ui.Card(new Rect(rightX, ry, colW, rightH[i]), right[i].Title, right[i].Build);
            ry += rightH[i] + gap;
        }
    }

    private static int ParseIndex(string variable, int count)
    {
        return int.TryParse(Environment.GetEnvironmentVariable(variable), out int value)
            ? Math.Clamp(value, 0, count - 1)
            : 0;
    }

    private readonly struct CardSpec(string title, UiFrame build)
    {
        public readonly string Title = title;
        public readonly UiFrame Build = build;
    }
}
