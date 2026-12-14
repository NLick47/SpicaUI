using System;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Demo;

internal static class GalleryKit
{
    private const float CardPad = 16f;
    private const float CardTop = 44f;
    private const float CardRadius = 14f;

    internal static TextStyle Txt(Color color, float size, bool bold = false,
        float alignX = 0f, float alignY = 0.5f) => new()
    {
        Color = color,
        Scale = GalleryTheme.ScaleFor(size),
        AlignX = alignX,
        AlignY = alignY,
        Bold = bold,
    };

    internal static BoxStyle FillStyle(Color color, float radius) => new()
    {
        Fill = color,
        Border = Color.Transparent,
        BorderWidth = 0f,
        Radius = radius,
        Padding = 0f,
    };

    internal static BoxStyle Outline(Color fill, Color border, float radius) => new()
    {
        Fill = fill,
        Border = border,
        BorderWidth = 1f,
        Radius = radius,
        Padding = 0f,
    };

    // 和 Card 用同一套内边距，只量高度
    internal static float MeasureCard(ref Ui ui, float x, float y, float width, UiFrame build)
    {
        var ctx = ui.Context;
        var inner = new Rect(x + CardPad, y + CardTop, MathF.Max(0f, width - CardPad * 2f), 1e7f);
        int idx = ctx.PushLayout(inner, 0f, isRow: false);
        using (ui.Measure()) build(ref ui);
        float extent = ctx.LayoutStack[idx].CursorY - inner.Y;
        ctx.LayoutDepth = idx;
        return CardTop + extent + CardPad;
    }

    extension(ref Ui ui)
    {
        internal Rect LayoutBox(float width, float height)
        {
            var ctx = ui.Context;
            if (ctx.LayoutDepth == 0) return new Rect(0f, 0f, MathF.Max(0f, width), height);
            ref var frame = ref ctx.LayoutStack[ctx.LayoutDepth - 1];
            return frame.IsRow
                ? ctx.Allocate(MathF.Max(0f, width), height)
                : ctx.Allocate(MathF.Max(0f, width), height, stretchWidth: width < 0f);
        }

        internal Rect Line(float height) => ui.LayoutBox(-1f, height);

        internal LayoutScope RowLine(float height, float gap = -1f)
        {
            Rect line = ui.Line(height);
            return ui.Row(line, gap, advanceParent: false);
        }

        // 当前这一行里还剩多少宽度
        internal float Remaining()
        {
            ref var frame = ref ui.Context.LayoutStack[ui.Context.LayoutDepth - 1];
            return MathF.Max(0f, frame.Content.Right - frame.CursorX);
        }

        internal void Card(in Rect r, string title, UiFrame build)
        {
            var p = ui.Theme.Palette;
            ui.Surface(r, new BoxStyle
            {
                Fill = p.Surface,
                Border = p.Border,
                BorderWidth = 1f,
                Radius = CardRadius,
                Padding = 0f,
            }, SurfaceLevel.Base);
            ui.Text(title, new Rect(r.X + CardPad, r.Y + 14f, MathF.Max(0f, r.W - CardPad * 2f), 20f),
                Txt(p.Text, 14f, bold: true));

            var content = new Rect(r.X + CardPad, r.Y + CardTop,
                MathF.Max(0f, r.W - CardPad * 2f), MathF.Max(0f, r.H - CardTop - CardPad));
            using (ui.Column(content, 0f)) build(ref ui);
        }

        // 一排强调色圆点：选中的外面套一圈同色环
        internal int AccentSwatches(string id, ColorScheme scheme, int selected)
        {
            const float size = 20f, gap = 12f;
            var ctx = ui.Context;
            var t = ui.Theme;
            Rect row = ctx.Allocate(GalleryTheme.AccentCount * size + (GalleryTheme.AccentCount - 1) * gap, 34f);
            int group = WidgetId.Hash(id);
            int result = selected;

            for (int i = 0; i < GalleryTheme.AccentCount; i++)
            {
                var dot = new Rect(row.X + i * (size + gap), row.CenterY - size * 0.5f, size, size);
                int wid = group ^ (i * 7919);
                var st = ui.Action(wid, dot.Deflate(-5f, -5f), focusable: false, drawFocusRing: false);
                if (st.Clicked) result = i;

                var color = GalleryTheme.Accent(scheme, i);
                float on = ui.AnimValue(wid ^ 0x4143, i == selected ? 1f : 0f, (float)t.Motion.ToggleSeconds * 0.5f);
                if (on > 0.01f)
                    ui.StrokeCircle(dot.CenterX, dot.CenterY, size * 0.5f + 2.5f + (1f - on) * 3f, 2f, color.WithAlpha(on));
                ui.FillCircle(dot.CenterX, dot.CenterY, size * 0.5f + st.HoverT * 1f, color);
            }

            return result;
        }

        internal void Notice(string message) => ui.Toast(message, ui.Theme.Palette.BorderStrong);
    }
}
