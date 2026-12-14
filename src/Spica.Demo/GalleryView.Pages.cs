using System;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Demo;

internal sealed partial class GalleryView
{
    private const int RowCount = 24;

    private static readonly TableColumn[] TableColumns =
    [
        TableColumn.Fixed("#", 44f, TableAlign.Right),
        TableColumn.Flexible("名称", 1.3f),
        TableColumn.Fixed("分类", 80f) with { MinTableWidth = 640f },
        TableColumn.Flexible("进度", 1.5f) with { MinTableWidth = 760f },
        TableColumn.Fixed("状态", 92f),
    ];

    private static readonly string[] RowNames =
    [
        "首页改版", "登录流程", "支付模块", "搜索优化", "消息中心", "数据看板",
        "权限管理", "导出报表", "移动端适配", "性能优化", "推送服务", "个人中心",
    ];
    private static readonly string[] RowKinds = ["设计", "开发", "测试", "文档"];
    private static readonly string[] RowStates = ["进行中", "已完成", "待开始"];

    private static readonly string[] QualityOptions = ["标准", "较高", "无损", "Hi-Res"];
    private static readonly string[] SegmentOptions = ["紧凑", "标准", "宽松"];
    private static readonly string[] TabOptions = ["总览", "属性", "历史"];
    private static readonly string[] ListItems = ["每日推荐", "我的收藏", "播放历史", "稍后播放", "本地音乐"];
    private static readonly string[] CardTitles = ["卡片 1", "卡片 2", "卡片 3", "卡片 4"];
    private static readonly string[] StateNames = ["常态", "悬停", "按下", "禁用"];

    private bool _favorite = true;
    private bool _notify;
    private bool _checkDisabled = true;
    private int _density = 1;
    private bool _sound = true;
    private bool _switchOff;
    private float _volume = 0.62f;

    private string _name = "示例";
    private string _password = string.Empty;
    private string _note = "多行文本支持换行、选中与复制粘贴。";
    private int _quality;
    private bool _dropdownOpen;
    private int _segment = 1;
    private int _tab;

    private readonly TableView _table = new()
    {
        Columns = TableColumns,
        RowHeight = 44f,
        HeaderHeight = 32f,
        RowCount = RowCount,
        RowRenderer = DrawTableRow,
    };
    private int _listIndex;

    private readonly MenuEntry[] _menu;
    private string _lastAction = string.Empty;

    private int _rating = 3;

    private static void DrawNothing(ref Ui ui) { }

    private void DrawBasicsPage(ref Ui ui) => DrawCardColumns(ref ui, _basicsLeft, _basicsRight);

    private void DrawInputPage(ref Ui ui) => DrawCardColumns(ref ui, _inputLeft, _inputRight);

    private void DrawLayoutPage(ref Ui ui) => DrawCardColumns(ref ui, _layoutLeft, _layoutRight);

    private void DrawOverlayPage(ref Ui ui) => DrawCardColumns(ref ui, _overlayLeft, _overlayRight);

    private void DrawCustomPage(ref Ui ui) => DrawCardColumns(ref ui, _customLeft, _customRight);

    private void CardButtons(ref Ui ui)
    {
        using (ui.RowLine(34f, 10f))
        {
            using (ui.Variant(Variants.Primary))
                if (ui.Button("basic-primary", "主操作").Clicked) ui.Notice("主操作");
            if (ui.Button("basic-secondary", "次要").Clicked) ui.Notice("次要");
            using (ui.Variant(Variants.Danger))
                if (ui.Button("basic-danger", "删除").Clicked) ui.Notice("删除");
        }
        ui.Line(10f);
        using (ui.RowLine(34f, 10f))
        {
            using (ui.Variant(Variants.Ghost))
                if (ui.Button("basic-ghost", "文字按钮").Clicked) ui.Notice("文字按钮");
            if (ui.IconButton(WidgetId.Hash("basic-star"), IconId.Star, ui.LayoutBox(34f, 34f), iconSize: 18f).Clicked)
                ui.Notice("收藏");
            if (ui.IconButton(WidgetId.Hash("basic-heart"), IconId.Heart, ui.LayoutBox(34f, 34f), iconSize: 18f).Clicked)
                ui.Notice("喜欢");
            if (ui.IconButton(WidgetId.Hash("basic-settings"), IconId.Settings, ui.LayoutBox(34f, 34f), iconSize: 18f).Clicked)
                ui.Notice("设置");
        }
    }

    // 控件的四个状态并排摆出来，样式全部取自主题
    private static void CardStates(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        const float gap = 8f;
        float tileW = MathF.Max(0f, (ui.Remaining() - gap * 3f) / 4f);

        using (ui.RowLine(16f, gap))
        {
            for (int i = 0; i < StateNames.Length; i++)
                ui.Text(StateNames[i], ui.LayoutBox(tileW, 16f), GalleryKit.Txt(p.TextDim, 11f, alignX: 0.5f));
        }
        ui.Line(6f);

        for (int row = 0; row < 2; row++)
        {
            using (ui.RowLine(34f, gap))
            {
                for (int i = 0; i < StateNames.Length; i++)
                    StateTile(ref ui, ui.LayoutBox(tileW, 34f), row == 0 ? "次要" : "主操作",
                        row == 0 ? Variant.None : Variants.Primary, i);
            }
            if (row == 0) ui.Line(8f);
        }
    }

    private static void StateTile(ref Ui ui, in Rect r, string label, Variant variant, int state)
    {
        using (ui.Variant(variant))
        {
            var skin = ui.Context.Styles.Button();
            bool disabled = state == 3;
            float hoverT = state == 1 ? 1f : 0f;
            float pressT = state == 2 ? 1f : 0f;
            var visual = new VisualState { Hovered = state == 1, Pressed = state == 2, Disabled = disabled };

            var box = disabled ? skin.Body.Disabled : Interaction.ResolveAnimated(skin.Body, visual, hoverT, pressT);
            ui.Surface(r, box, SurfaceLevel.Raised, hoverT, pressT);

            var text = disabled ? skin.Label.Disabled : Interaction.ResolveAnimated(skin.Label, visual, hoverT, pressT);
            ui.Text(label, r, text with { AlignX = 0.5f, AlignY = 0.5f });
        }
    }

    private void CardChoices(ref Ui ui)
    {
        using (ui.RowLine(34f, 18f))
        {
            ui.Checkbox("basic-check", "收藏", ref _favorite);
            ui.Checkbox("basic-notify", "提醒", ref _notify);
            ui.Checkbox("basic-check-off", "禁用", ref _checkDisabled, enabled: false);
        }
        ui.Line(10f);
        using (ui.RowLine(34f, 18f))
        {
            ui.Radio("basic-radio-0", "紧凑", ref _density, 0);
            ui.Radio("basic-radio-1", "标准", ref _density, 1);
            ui.Radio("basic-radio-2", "宽松", ref _density, 2);
        }
        ui.Line(10f);
        using (ui.RowLine(34f, 10f))
        {
            ui.Switch("basic-switch", ref _sound);
            ui.Label("声音", dim: true);
            ui.Switch("basic-switch-off", ref _switchOff, enabled: false);
            ui.Label("禁用", dim: true);
        }
    }

    private void CardValues(ref Ui ui)
    {
        using (ui.RowLine(34f, 12f))
        {
            ui.Slider("basic-volume", ref _volume, 0f, 1f, MathF.Max(80f, ui.Remaining() - 44f));
            ui.Label($"{_volume * 100f:F0}%", dim: true);
        }
        ui.Line(16f);
        ui.ProgressBar(_volume, 8f);
    }

    private static void CardBadges(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        using (ui.RowLine(24f, 8f))
        {
            ui.Badge("新增", p.Accent);
            ui.Badge("Beta", p.Warning);
            ui.Badge("稳定", p.Success);
            ui.Badge("危险", p.Danger);
        }
    }

    private void CardText(ref Ui ui)
    {
        using (ui.RowLine(34f, 12f))
        {
            float w = MathF.Max(60f, (ui.Remaining() - 12f) * 0.5f);
            ui.Input("input-name", ref _name, w, "名称");
            ui.Input("input-password", ref _password, ui.LayoutBox(w, 34f), "密码", password: true);
        }
        ui.Line(10f);
        ui.TextArea("input-note", ref _note, 88f, "备注");
    }

    private void CardPickers(ref Ui ui)
    {
        using (ui.RowLine(34f, 12f))
        {
            float w = MathF.Max(60f, (ui.Remaining() - 12f) * 0.5f);
            _quality = ui.Dropdown("input-quality", QualityOptions, _quality, ref _dropdownOpen, w);
            _segment = ui.Segmented("input-segment", SegmentOptions, _segment, w);
        }
        ui.Line(12f);
        _tab = ui.Tabs("input-tabs", TabOptions, _tab);
    }

    private void CardEcho(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        var echo = ui.Line(44f);
        ui.Surface(echo, GalleryKit.Outline(p.SurfaceSunken, p.Border, 10f), SurfaceLevel.Sunken);
        ui.TextFit($"名称 {_name} · 画质 {QualityOptions[_quality]} · 密度 {SegmentOptions[_segment]} · 页签 {TabOptions[_tab]}",
            echo.Deflate(14f, 0f), GalleryKit.Txt(p.TextDim, 13f));
    }

    private static void CardGrid(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        int columns = ui.Remaining() >= 520f ? 4 : 2;
        int rows = CardTitles.Length / columns;
        const float cardH = 76f, gap = 10f;

        var grid = ui.Line(cardH * rows + gap * (rows - 1));
        for (int i = 0; i < CardTitles.Length; i++)
        {
            var cell = ui.GridCell(grid, columns, rows, i % columns, i / columns, gap);
            ui.Surface(cell, GalleryKit.Outline(p.SurfaceRaised, p.Border, 10f), SurfaceLevel.Base);
            ui.Text(CardTitles[i], new Rect(cell.X + 12f, cell.Y + 12f, MathF.Max(0f, cell.W - 24f), 20f),
                GalleryKit.Txt(p.Text, 13f, bold: true));
            ui.Box(new Rect(cell.X + 12f, cell.Bottom - 18f, MathF.Max(0f, cell.W - 24f) * 0.6f, 4f),
                GalleryKit.FillStyle(p.Accent.WithAlpha(0.55f), 2f));
        }
    }

    private static void CardPanel(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        var panel = ui.Line(104f);
        using (ui.Panel(panel, GalleryKit.Outline(p.SurfaceSunken, p.Border, 12f) with { Padding = 14f }))
        {
            var title = ui.Line(20f);
            ui.Text("标题", title, GalleryKit.Txt(p.Text, 14f, bold: true));
            var body = ui.Line(18f);
            ui.Text("内容按顺序向下排列，间距统一。", body, GalleryKit.Txt(p.TextDim, 12f));
            using (ui.RowLine(24f, 8f))
            {
                ui.Badge("面板", p.Accent);
                ui.Badge("列", p.Accent);
            }
        }
    }

    private static void CardSplit(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        var split = ui.Line(104f);
        ui.SplitHorizontal(split, 0.34f, out Rect left, out Rect right, 10f);
        Pane(ref ui, left, "侧栏");
        Pane(ref ui, right, "内容");
    }

    private static void Pane(ref Ui ui, in Rect pane, string label)
    {
        var p = ui.Theme.Palette;
        ui.Surface(pane, GalleryKit.Outline(p.SurfaceSunken, p.Border, 12f), SurfaceLevel.Sunken);
        ui.Text(label, pane, GalleryKit.Txt(p.TextDim, 13f, alignX: 0.5f));
    }

    // 表格自己处理滚轮，不放进滚动容器
    private void DrawDataPage(ref Ui ui, in Rect content)
    {
        const float gap = 14f;
        const float listCardH = 210f;
        float tableCardH = MathF.Max(180f, content.H - gap - listCardH);

        ui.Card(new Rect(content.X, content.Y, content.W, tableCardH), "表格", _tableCard);
        ui.Card(new Rect(content.X, content.Y + tableCardH + gap, content.W, listCardH), "列表", _listCard);
    }

    private void CardTable(ref Ui ui)
    {
        float h = ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].Content.H;
        ui.Table(_table, ui.Line(MathF.Max(0f, h)));
    }

    private void CardList(ref Ui ui)
    {
        int next = ui.ListBox("data-list", ListItems, _listIndex, 150f);
        if (next != _listIndex)
        {
            _listIndex = next;
            ui.Notice(ListItems[next]);
        }
    }

    private void CardDialogs(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        using (ui.RowLine(34f, 10f))
        {
            using (ui.Variant(Variants.Primary))
                if (ui.Button("overlay-modal", "打开对话框").Clicked) _modalOpen = true;
            if (ui.Button("overlay-toast", "成功提示").Clicked) ui.Toast("操作已完成", p.Success);
            if (ui.Button("overlay-toast-error", "错误提示").Clicked) ui.Toast("操作失败", p.Danger);
        }
    }

    private static void CardTooltip(ref Ui ui)
    {
        Rect tip = ui.LayoutBox(168f, 34f);
        var st = ui.Button("overlay-tip", "悬停查看提示", tip);
        ui.TooltipFor("overlay-tip", "这是一条工具提示", tip, st.Hovered);
    }

    private void CardContextMenu(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        var zone = ui.Line(92f);
        ui.Surface(zone, GalleryKit.Outline(p.SurfaceSunken, p.Border, 12f), SurfaceLevel.Sunken);
        ui.Text("在这个区域右键", zone, GalleryKit.Txt(p.TextDim, 13f, alignX: 0.5f));
        if (ui.ContextMenu("overlay-menu", _menu) && _lastAction.Length > 0)
        {
            ui.Notice(_lastAction);
            _lastAction = string.Empty;
        }
    }

    private void CardRating(ref Ui ui)
    {
        using (ui.RowLine(34f, 12f))
        {
            _rating = ui.Rating("custom-rating", ref _rating, 170f);
            ui.Label($"{_rating} / 5", dim: true);
        }
    }

    private void CardGauge(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        var row = ui.Line(124f);
        var gauge = new Rect(row.X, row.Y, 124f, 124f);
        CustomWidgets.RingGauge(ref ui, gauge, _rating / 5f);
        ui.Text("仪表读的是上面的评分。", new Rect(gauge.Right + 16f, row.Y, MathF.Max(0f, row.W - 140f), 124f),
            GalleryKit.Txt(p.TextDim, 13f));
    }

    private static void DrawTableRow(ref Ui ui, TableView view, in TableRowInfo row)
    {
        var p = ui.Theme.Palette;
        var cols = view.Columns;
        float progress = RowProgress(row.Index);
        int state = progress >= 1f ? 1 : progress <= 0f ? 2 : 0;

        for (int i = 0; i < cols.Length; i++)
        {
            var cell = view.Layout.CellRect(row.Index, i);
            if (cell.W <= 0f) continue;
            var inner = cell.Deflate(8f, 0f);

            switch (i)
            {
                case 0:
                    ui.TextIndex(row.Index, cell, GalleryKit.Txt(p.TextDisabled, 13f, alignX: 1f));
                    break;
                case 1:
                    ui.TextFit(RowNames[row.Index % RowNames.Length], inner, GalleryKit.Txt(p.Text, 13f));
                    break;
                case 2:
                    ui.Text(RowKinds[row.Index % RowKinds.Length], inner, GalleryKit.Txt(p.TextDim, 13f));
                    break;
                case 3:
                {
                    float barW = MathF.Min(120f, MathF.Max(40f, inner.W - 52f));
                    var bar = new Rect(inner.X, inner.CenterY - 3f, barW, 6f);
                    ui.ProgressBar(progress, 6f, bar, null, row.Index + 1);
                    ui.TextPercent(progress, new Rect(bar.Right + 10f, inner.Y, 44f, inner.H),
                        GalleryKit.Txt(p.TextDim, 12f));
                    break;
                }
                default:
                {
                    var dotColor = state switch
                    {
                        1 => p.Success,
                        2 => p.TextDisabled,
                        _ => p.Accent,
                    };
                    ui.FillCircle(inner.X + 4f, inner.CenterY, 3.5f, dotColor);
                    ui.Text(RowStates[state], new Rect(inner.X + 16f, inner.Y, MathF.Max(0f, inner.W - 16f), inner.H),
                        GalleryKit.Txt(p.TextDim, 13f));
                    break;
                }
            }
        }
    }

    private static float RowProgress(int row) => row % 5 switch
    {
        0 => 1f,
        1 => 0f,
        _ => ((row * 37) % 70 + 20) / 100f,
    };
}
