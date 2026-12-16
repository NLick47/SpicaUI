using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class AdvancedWidgets
{
    extension(ref Ui ui)
    {
        public float SegmentedWidth(ReadOnlySpan<string> options, float inset = 2f)
        {
            ref readonly var skin = ref ui.Context.Styles.Segmented();
            float pad = ui.Theme.Metrics.PaddingX * 2f;
            float total = MathF.Max(0f, inset) * 2f;
            for (int i = 0; i < options.Length; i++)
                total += SegmentedLabelWidth(ref ui, options[i], skin.Label) + pad;
            return total;
        }

        public int Segmented(string id, ReadOnlySpan<string> options, int selected,
            float width = 0f, float height = 0f, float inset = 2f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            int n = options.Length;
            if (n == 0) return selected;

            ref readonly var skin = ref ctx.Styles.Segmented();
            if (inset < 0f) inset = 0f;
            float pad = m.PaddingX * 2f;
            float h = height > 0f ? height : m.ControlHeight;
            float innerH = MathF.Max(0f, h - inset * 2f);

            Span<float> widths = stackalloc float[Math.Min(n, 32)];
            bool cached = n <= widths.Length;
            float totalW = width > 0f ? width : inset * 2f;
            if (width <= 0f)
            {
                for (int i = 0; i < n; i++)
                {
                    float w = SegmentedLabelWidth(ref ui, options[i], skin.Label) + pad;
                    if (cached) widths[i] = w;
                    totalW += w;
                }
            }
            Rect total = ctx.Allocate(totalW, h);
            ui.Box(total, skin.Track.Normal);

            int groupId = WidgetId.Hash(id);
            float toggle = (float)t.Motion.ToggleSeconds * 0.5f;
            float selectedPos = ui.AnimValue(groupId ^ 0x534547, Math.Clamp(selected, 0, n - 1), toggle);

            float innerW = MathF.Max(0f, total.W - inset * 2f);
            float uniformW = width > 0f ? innerW / n : 0f;
            float startX = total.X + inset;
            int i0 = Math.Clamp((int)MathF.Floor(selectedPos), 0, n - 1);
            int i1 = Math.Min(n - 1, i0 + 1);
            float frac = selectedPos - i0;
            float x = startX;
            float x0 = startX, w0 = 0f, x1 = startX, w1 = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = width > 0f ? uniformW : cached ? widths[i]
                    : SegmentedLabelWidth(ref ui, options[i], skin.Label) + pad;
                if (i == i0) { x0 = x; w0 = w; }
                if (i == i1) { x1 = x; w1 = w; }
                x += w;
            }

            float thumbRadius = skin.Thumb.Normal.Radius > 0f ? skin.Thumb.Normal.Radius : innerH * 0.5f;
            var thumb = new Rect(x0 + (x1 - x0) * frac, total.Y + inset,
                w0 + (w1 - w0) * frac, innerH);
            if (thumb.W > 0f && innerH > 0f)
            {
                if (skin.Shadow.A > 0) ui.Shadow(thumb, thumbRadius, skin.Shadow, 2f, 1f);
                ui.Box(thumb, skin.Thumb.Normal with { Radius = thumbRadius });
            }

            int result = selected;
            x = startX;
            for (int i = 0; i < n; i++)
            {
                float w = width > 0f ? uniformW : cached ? widths[i]
                    : SegmentedLabelWidth(ref ui, options[i], skin.Label) + pad;
                var seg = new Rect(x, total.Y + inset, w, innerH);
                int sid = groupId ^ (i * 397);
                var st = Interaction.Update(ctx, sid, seg, focusable: true);

                if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
                if (st.Clicked || st.Activated) result = i;

                float distance = MathF.Abs(selectedPos - i);
                float highlight = Math.Clamp(1f - distance, 0f, 1f);
                if (highlight < 0.999f && st.HoverT > 0f)
                {
                    ui.Box(seg, skin.Hover.Normal with
                    {
                        Fill = skin.Hover.Normal.Fill.WithAlpha(st.HoverT * 0.55f * (1f - highlight)),
                    });
                }

                var label = Interaction.ResolveAnimated(skin.Label,
                    new VisualState { Hovered = st.Hovered, Focused = st.Focused },
                    st.HoverT * (1f - highlight), 0f, highlight);
                ui.Text(options[i], seg, label with { AlignX = 0.5f, AlignY = 0.5f });

                if (st.Focused)
                    Interaction.DrawFocusRing(ctx, ref ui, seg.Deflate(inset, inset),
                        thumbRadius > 0f ? thumbRadius : m.RadiusSmall);
                x += w;
            }

            return result;
        }

        private static float SegmentedLabelWidth(ref Ui view, string label, Look<TextStyle> look)
        {
            float w = view.MeasureText(label, look.Normal.Scale, look.Normal.LetterSpacing, look.Normal.Bold);
            float width = view.MeasureText(label, look.Selected.Scale, look.Selected.LetterSpacing, look.Selected.Bold);
            if (width > w) w = width;
            width = view.MeasureText(label, look.Hover.Scale, look.Hover.LetterSpacing, look.Hover.Bold);
            if (width > w) w = width;
            return w;
        }

        private static float MeasureTabWidth(ref Ui view, string label, Look<TextStyle> look, float pad)
        {
            var normal = look.Normal;
            var sel = look.Selected;
            return MathF.Max(
                view.MeasureText(label, normal.Scale, normal.LetterSpacing, normal.Bold),
                view.MeasureText(label, sel.Scale, sel.LetterSpacing, sel.Bold)) + pad;
        }

        public int Tabs(string id, ReadOnlySpan<string> labels, int selected)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;

            int n = labels.Length;
            if (n == 0) return selected;

            ref readonly var skin = ref ctx.Styles.Tabs();
            float h = m.ControlHeight;
            Span<float> widths = stackalloc float[32];
            bool cachedWidths = n <= widths.Length;
            float totalW = 0f;
            for (int i = 0; i < n; i++)
            {
                float lw = MeasureTabWidth(ref ui, labels[i], skin.Label, m.PaddingX * 2f);
                if (cachedWidths) widths[i] = lw;
                totalW += lw;
            }

            Rect bar = ctx.Allocate(totalW, h + 2f);
            ui.Hairline(bar.X, bar.Bottom, bar.W, false, skin.Divider.Normal);

            int groupId = WidgetId.Hash(id);

            float pos = ui.AnimValue(groupId ^ 0x54414253, Math.Clamp(selected, 0, n - 1), (float)t.Motion.ToggleSeconds * 0.5f);
            int i0 = Math.Clamp((int)MathF.Floor(pos), 0, n - 1);
            int i1 = Math.Min(n - 1, i0 + 1);
            float frac = pos - i0;
            float x0 = 0f, w0 = 0f, x1 = 0f, w1 = 0f;
            {
                float cx = bar.X;
                for (int i = 0; i < n; i++)
                {
                    float w = cachedWidths ? widths[i] : MeasureTabWidth(ref ui, labels[i], skin.Label, m.PaddingX * 2f);
                    if (i == i0) { x0 = cx; w0 = w; }
                    if (i == i1) { x1 = cx; w1 = w; }
                    cx += w;
                }
            }
            float indicatorX = x0 + (x1 - x0) * frac + m.PaddingX * 0.5f;
            float indicatorW = w0 + (w1 - w0) * frac - m.PaddingX;
            ui.Box(new Rect(indicatorX, bar.Bottom - 2f, indicatorW, 2f), new BoxStyle
            {
                Fill = skin.Indicator.Selected,
                Border = Color.Transparent,
                BorderWidth = 0f,
                Radius = 1f,
                Padding = 0f,
            });

            int result = selected;
            float x = bar.X;
            for (int i = 0; i < n; i++)
            {
                float w = cachedWidths ? widths[i] : MeasureTabWidth(ref ui, labels[i], skin.Label, m.PaddingX * 2f);
                var tab = new Rect(x, bar.Y, w, h);
                int tid = groupId ^ (i * 7919);
                var st = Interaction.Update(ctx, tid, tab, focusable: true);

                if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
                if (st.Clicked || st.Activated) result = i;

                float active = Math.Clamp(1f - MathF.Abs(pos - i), 0f, 1f);
                float hoverFill = st.HoverT * (1f - active);
                if (hoverFill > 0.01f)
                {
                    ui.Box(tab.Deflate(3f, 4f), skin.HoverFill.Normal with
                    {
                        Fill = skin.HoverFill.Normal.Fill.WithAlpha(hoverFill * 0.55f),
                    });
                }

                var label = Interaction.ResolveAnimated(skin.Label,
                    new VisualState { Hovered = st.Hovered, Focused = st.Focused },
                    st.HoverT, 0f, active);
                ui.Text(labels[i], tab, label with { AlignX = 0.5f, AlignY = 0.5f });

                if (st.Focused)
                    Interaction.DrawFocusRing(ctx, ref ui, tab.Deflate(3f, 4f), m.RadiusSmall);

                x += w;
            }

            return result;
        }

        public int Dropdown(string id, ReadOnlyMemory<string> options, int selected, ref bool open, float width = 200f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;

            Rect r = ctx.Allocate(width, m.ControlHeight);
            int wid = WidgetId.Hash(id);
            var st = Interaction.Update(ctx, wid, r, focusable: true);

            if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            if (st.Clicked || st.Activated) open = !open;

            ref readonly var skin = ref ctx.Styles.Button();
            var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
            var box = Interaction.ResolveAnimated(skin.Body, state, st.HoverT, st.PressT);
            BasicWidgets.DrawButtonBody(ref ui, r, box, st.HoverT, st.PressT);

            var label = selected >= 0 && selected < options.Length ? options.Span[selected] : "";
            ui.Text(label, new Rect(r.X + m.PaddingX, r.Y, r.W - m.PaddingX * 3, r.H),
                Interaction.ResolveAnimated(skin.Label, state, st.HoverT, st.PressT) with { AlignY = 0.5f });

            // ▼ 字形不在梯度里，用矢量线段避免重烘
            ui.CaretDown(r.Right - m.PaddingX - 3f, r.CenterY, 8f, 1.5f,
                open ? ctx.Theme.Palette.Accent
                     : Interaction.ResolveAnimated(skin.Label, state, st.HoverT, st.PressT).Color);

            if (st.Focused) Interaction.DrawFocusRing(ctx, ref ui, r, m.Radius);

            if (!open)
            {
                // 关闭时把出现进度归零，下次展开才有过渡
                ctx.Values.Set(wid, 0f);
                return selected;
            }

            // 选项只在帧末画：弹层底板要先于选项，否则会把它们盖住
            float itemH = m.ControlHeight * 0.9f;
            var popup = new Rect(r.X, r.Bottom + 4f, r.W, itemH * options.Length + m.Padding * 0.5f * 2);
            ref var item = ref ctx.Overlays.Push();
            item.Kind = OverlayKind.Popup;
            item.Variant = ctx.CurrentVariant;
            item.Anchor = r;
            item.Bounds = popup;
            item.Key = wid;
            item.Options = options;
            item.Int0 = selected;
            item.Int1 = -1;

            for (int i = 0; i < options.Length; i++)
            {
                var optRect = new Rect(popup.X + m.Padding * 0.5f, popup.Y + m.Padding * 0.5f + itemH * i,
                    popup.W - m.Padding, itemH);
                int oid = wid ^ (i * 104729);
                var ost = Interaction.Update(ctx, oid, optRect, focusable: false);

                if (ost.Hovered)
                {
                    Interaction.SetCursor(ctx, CursorShape.Hand);
                    item.Int1 = i;
                }
                if (ost.Clicked || ost.Activated)
                {
                    selected = i;
                    open = false;
                }
            }

            return selected;
        }

        public int ListBox(string id, ReadOnlySpan<string> items, int selected, Rect rect)
        {
            var ctx = ui.Context;
            int idx = ctx.PushLayout(rect, ctx.Theme.Spacing, isRow: false);
            int result = ui.ListBox(id, items, selected, rect.H);
            ctx.LayoutDepth = idx;
            return result;
        }

        public int ListBox(string id, ReadOnlySpan<string> items, int selected, float height = 160f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;

            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : 200f;
            Rect outer = ctx.Allocate(w, height);

            int listId = WidgetId.Hash(id);
            var outerSt = Interaction.Update(ctx, listId, outer, focusable: true);
            if (outerSt.Focused) Interaction.DrawFocusRing(ctx, ref ui, outer, m.Radius);

            ref readonly var listSkin = ref ctx.Styles.List();
            ui.Surface(outer, listSkin.Body.Resolve(new VisualState { Focused = outerSt.Focused }),
                SurfaceLevel.Sunken);

            int result = selected;
            float itemH = m.ControlHeight * 0.85f;

            if (ctx.FocusedId == WidgetId.Hash(id))
            {
                int delta = (ctx.Input.DownPressedKey) ? 1 : (ctx.Input.UpPressedKey) ? -1 : 0;
                if (delta != 0) result = Math.Clamp(result + delta, 0, Math.Max(0, items.Length - 1));
            }

            using (ui.Clip(outer.Deflate(1f, 1f)))
            using (ui.Column(new Rect(outer.X + 2f, outer.Y + 2f, outer.W - 4f, height - 2f), gap: 0f))
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var row = new Rect(outer.X + 2f, outer.Y + 2f + itemH * i, outer.W - 4f, itemH);
                    int rid = WidgetId.Hash(id) ^ (i * 15485863);
                    var st = Interaction.Update(ctx, rid, row, focusable: false);

                    if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
                    if (st.Clicked || st.Activated) result = i;

                    float selectT = ui.AnimValue(rid ^ 0x4C5354, i == result ? 1f : 0f, (float)t.Motion.ToggleSeconds * 0.5f);
                    var rowState = new VisualState { Hovered = st.Hovered, Selected = i == result };
                    var rowBox = Interaction.ResolveAnimated(listSkin.Row, rowState, st.HoverT, st.PressT, selectT);
                    if (rowBox.Fill.A > 0) ui.Box(row, rowBox);
                    if (selectT > 0.01f)
                    {
                        var marker = Interaction.ResolveAnimated(listSkin.Marker, rowState, 0f, 0f, selectT);
                        if (marker.A > 2)
                        {
                            ui.Box(new Rect(row.X + 1f, row.Y + itemH * 0.22f, 2.5f, itemH * 0.56f),
                                new BoxStyle
                                {
                                    Fill = marker,
                                    Border = Color.Transparent, BorderWidth = 0,
                                    Radius = 1.25f, Padding = 0,
                                });
                        }
                    }

                    ui.Text(items[i], new Rect(row.X + m.Padding, row.Y, row.W, row.H),
                        Interaction.ResolveAnimated(listSkin.Label, rowState, st.HoverT, st.PressT)
                            with { AlignX = 0f, AlignY = 0.5f });
                }
            }

            return result;
        }

        public LayoutScope Group(string title, float height = -1f) => ui.Group(title.AsSpan(), height);

        public LayoutScope Group([InterpolatedStringHandlerArgument("ui")] TextHandler h, float height = -1f)
            => ui.Group(h.Text, height);

        public LayoutScope Group(ReadOnlySpan<char> title, float height = -1f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;

            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            float h = height > 0f ? height : m.ControlHeight * 4;

            Rect outer = ctx.Allocate(w, h);

            ui.Surface(outer, ctx.Styles.Card().Body.Normal, SurfaceLevel.Base);

            float titleH = lineH + m.Padding * 0.6f;
            ui.Text(title, new Rect(outer.X + m.Padding, outer.Y + m.Padding * 0.5f, outer.W - m.Padding * 2, lineH),
                t.TextDimStyle with { Scale = t.SnapScale(0.95f) });

            var content = new Rect(outer.X + m.Padding, outer.Y + titleH + m.Padding * 0.4f,
                outer.W - m.Padding * 2, outer.H - titleH - m.Padding * 1.4f);

            return ui.Column(content, m.RowGap);
        }

        public LayoutScope Collapsible(string id, string title, ref bool expanded,
            float collapsedHeight = -1f, float height = -1f)
            => ui.Collapsible(id, title.AsSpan(), ref expanded, collapsedHeight, height);

        public LayoutScope Collapsible(string id,
            [InterpolatedStringHandlerArgument("ui")] TextHandler h, ref bool expanded,
            float collapsedHeight = -1f, float height = -1f)
            => ui.Collapsible(id, h.Text, ref expanded, collapsedHeight, height);

        public LayoutScope Collapsible(string id, ReadOnlySpan<char> title, ref bool expanded,
            float collapsedHeight = -1f, float height = -1f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : 300f;
            float headerH = m.ControlHeight;
            float h = height > 0f ? height : headerH + m.ControlHeight * 4f;
            Rect outer = ctx.Allocate(w, expanded ? h : headerH);

            int wid = WidgetId.Hash(id);
            var header = new Rect(outer.X, outer.Y, w, headerH);
            var st = Interaction.Update(ctx, wid, header, focusable: false);
            if (st.Clicked) expanded = !expanded;

            ref readonly var buttonSkin = ref ctx.Styles.Button();
            var headerState = new VisualState { Hovered = st.Hovered, Pressed = st.Held };
            ui.Surface(header, Interaction.ResolveAnimated(buttonSkin.Body, headerState, st.HoverT, st.PressT)
                with { Radius = m.RadiusSmall }, SurfaceLevel.Base);

            float caretX = outer.X + m.Padding + 4f;
            var caretColor = Interaction.ResolveAnimated(buttonSkin.Label, headerState, st.HoverT, st.PressT).Color;
            if (expanded) ui.CaretDown(caretX, header.CenterY, 8f, 1.5f, caretColor);
            else ui.Chevron(caretX - 4f, header.CenterY - 4f, 8f, 1, 1.5f, caretColor);

            ui.Text(title, new Rect(outer.X + m.Padding + 14f, outer.Y, w - m.Padding * 2 - 14f, headerH),
                Interaction.ResolveAnimated(buttonSkin.Label, headerState, st.HoverT, st.PressT));

            if (!expanded)
                return ui.Column(new Rect(outer.X, outer.Bottom, w, 0f), 0f);

            var content = new Rect(outer.X + m.Padding, outer.Y + headerH + m.Padding * 0.5f,
                w - m.Padding * 2, h - headerH - m.Padding);
            return ui.Column(content, m.RowGap);
        }

        public void Tooltip(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h, in Rect anchor)
            => ui.TooltipFor(id, h.Text, anchor, ui.Context.HotId == WidgetId.Hash(id));

        public void Tooltip(string id, ReadOnlySpan<char> text, in Rect anchor)
            => ui.TooltipFor(id, text, anchor, ui.Context.HotId == WidgetId.Hash(id));
    }
}
