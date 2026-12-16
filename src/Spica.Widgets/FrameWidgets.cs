using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class FrameWidgets
{
    extension(ref Ui ui)
    {
        public ThemeScope UseTheme(Theme theme) => new(ui.Context, theme);

        public void EndFrame()
        {
            var ctx = ui.Context;

            ui.HandleTextSelection();
            var t = ctx.Theme;
            var p = t.Palette;
            var m = t.Metrics;
            var g = ctx.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;

            var host = ctx.OverlayHost;
            var overlays = host.Queue.Items;

            Rect modal = default;
            bool hasModal = false;
            float modalAppear = 1f;
            for (int i = 0; i < overlays.Length; i++)
            {
                if (overlays[i].Kind != OverlayKind.Modal) continue;
                if (!hasModal)
                {
                    modal = overlays[i].Bounds;
                    hasModal = true;
                    modalAppear = Appear(ctx, overlays[i].Key, t.Motion);
                }
                else modal = Rect.FromLtrb(MathF.Min(modal.X, overlays[i].Bounds.X),
                    MathF.Min(modal.Y, overlays[i].Bounds.Y),
                    MathF.Max(modal.Right, overlays[i].Bounds.Right),
                    MathF.Max(modal.Bottom, overlays[i].Bounds.Bottom));
            }

            // 面板是应用在 EndFrame 之前画的，整屏填充会把面板一起压暗，只补它四周
            if (hasModal) FillAroundModal(ref ui, modal, Fade(p.Overlay, modalAppear));

            for (int pass = 0; pass < 3; pass++)
            {
                var kind = pass == 0 ? OverlayKind.Tooltip : pass == 1 ? OverlayKind.Popup : OverlayKind.Menu;
                for (int i = 0; i < overlays.Length; i++)
                {
                    ref readonly var item = ref overlays[i];
                    if (item.Kind != kind) continue;
                    using (ctx.EnterVariant(item.Variant))
                        DrawOverlayItemStatic(ref ui, ctx, t, in item);
                }
            }

            DrawToastsStatic(ref ui, ctx, t, lineH);

            ctx.Diagnostics.LayoutHits = ctx.Layout.Hits;
            ctx.Diagnostics.LayoutMisses = ctx.Layout.Misses;
            ctx.Diagnostics.MeasureNodes = ctx.Layout.MeasureNodes;
            ctx.Diagnostics.LayoutTicks = ctx.Layout.Ticks;
            ctx.Layout.EndFrame();

            FrameAllocWatch.Sample();
            ctx.FlushDeferred();
        }

        private static void FillAroundModal(ref Ui view, in Rect panel, in Color color)
        {
            float w = view.Context.ViewportW;
            float h = view.Context.ViewportH;
            Rect p = Rect.Intersect(panel, new Rect(0f, 0f, w, h));

            if (p.Y > 0f) view.Fill(new Rect(0f, 0f, w, p.Y), color);
            if (p.Bottom < h) view.Fill(new Rect(0f, p.Bottom, w, h - p.Bottom), color);
            if (p.X > 0f) view.Fill(new Rect(0f, p.Y, p.X, p.H), color);
            if (p.Right < w) view.Fill(new Rect(p.Right, p.Y, w - p.Right, p.H), color);
        }

        private static void DrawOverlayItemStatic(ref Ui view, UiContext ctx, Theme t, in OverlayItem item)
        {
            switch (item.Kind)
            {
                case OverlayKind.Tooltip:
                    DrawTooltipStatic(ref view, ctx, t, in item);
                    break;
                case OverlayKind.Popup:
                    DrawPopupStatic(ref view, ctx, t, in item);
                    break;
                case OverlayKind.Menu:
                    DrawMenuStatic(ref view, ctx, t, in item);
                    break;
            }
        }

        private static void DrawTooltipStatic(ref Ui view, UiContext ctx, Theme t, in OverlayItem item)
        {
            float appear = Appear(ctx, item.Key, t.Motion);
            var bounds = item.Bounds.Offset(0f, (1f - appear) * 4f);
            ref readonly var tip = ref ctx.Styles.Tooltip();
            var body = tip.Body.Normal;
            view.Surface(bounds, body with
            {
                Fill = Fade(body.Fill, appear),
                Border = Fade(body.Border, appear),
            }, SurfaceLevel.Overlay, 0f, 1f - appear);
            view.Text(item.Text.Span, bounds,
                tip.Label.Normal with { AlignX = 0.5f, Color = Fade(tip.Label.Normal.Color, appear) });
        }

        // 弹层：底板先画，选项后画；悬停只做高亮，当前项用对勾标出
        private static void DrawPopupStatic(ref Ui view, UiContext ctx, Theme t, in OverlayItem item)
        {
            var m = t.Metrics;
            ref readonly var menu = ref ctx.Styles.Menu();
            float appear = Appear(ctx, item.Key, t.Motion);
            var bounds = item.Bounds.Offset(0f, -(1f - appear) * 6f);
            var body = menu.Body.Normal;
            view.Surface(bounds, body with
            {
                Fill = Fade(body.Fill, appear),
                Border = Fade(body.Border, appear),
            }, SurfaceLevel.Overlay, 0f, 1f - appear);

            var options = item.Options.Span;
            if (options.IsEmpty) return;

            float itemH = m.ControlHeight * 0.9f;
            float hoverHalf = (float)t.Motion.HoverSeconds * 0.5f;
            for (int i = 0; i < options.Length; i++)
            {
                var r = new Rect(bounds.X + m.Padding * 0.5f, bounds.Y + m.Padding * 0.5f + itemH * i,
                    bounds.W - m.Padding, itemH);

                float hoverT = ctx.Values.Advance(ctx, Interaction.Mix(item.Key, i),
                    i == item.Int1 ? 1f : 0f, hoverHalf);
                if (hoverT > 0.005f)
                {
                    var fill = Interaction.ResolveAnimated(menu.Item, new VisualState { Hovered = true }, hoverT, 0f);
                    view.Box(r, fill with { Fill = Fade(fill.Fill, appear) });
                }

                var label = Interaction.ResolveAnimated(menu.Label, new VisualState { Hovered = true }, hoverT, 0f);
                view.Text(options[i], r, label with { AlignY = 0.5f, Color = Fade(label.Color, appear) });

                if (i == item.Int0)
                {
                    float size = MathF.Min(16f, itemH * 0.6f);
                    view.Icon(IconId.Check, new Rect(r.Right - m.PaddingX - size, r.CenterY - size * 0.5f, size, size),
                        Fade(Color.Lerp(t.Palette.Accent, label.Color, hoverT), appear));
                }
            }
        }

        private static void DrawMenuStatic(ref Ui view, UiContext ctx, Theme t, in OverlayItem item)
        {
            var m = t.Metrics;
            ref readonly var menu = ref ctx.Styles.Menu();
            var span = item.Entries.Span;
            float rowH = m.ControlHeight * 0.85f;
            float pad = m.Padding * 0.5f;

            float appear = Appear(ctx, item.Key, t.Motion);
            var bounds = item.Bounds.Offset(0f, -(1f - appear) * 6f);
            var body = menu.Body.Normal;
            view.Surface(bounds, body with
            {
                Fill = Fade(body.Fill, appear),
                Border = Fade(body.Border, appear),
            }, SurfaceLevel.Overlay, 0f, 1f - appear);

            for (int k = 0; k < span.Length; k++)
            {
                var e = span[k];
                var r = new Rect(bounds.X + pad, bounds.Y + pad + rowH * k,
                    bounds.W - m.Padding, rowH);

                bool selected = k == item.Selected;
                float selectT = e.Enabled
                    ? view.AnimValue(Interaction.Mix(item.Key, k), selected ? 1f : 0f, (float)t.Motion.HoverSeconds * 0.5f)
                    : 0f;
                if (selectT > 0.005f)
                {
                    var fill = Interaction.ResolveAnimated(menu.Item, new VisualState { Selected = true },
                        0f, 0f, selectT);
                    view.Box(r, fill with
                    {
                        Radius = MathF.Max(4f, m.RadiusSmall - 2f),
                        Fill = Fade(fill.Fill, appear),
                    });
                }

                var labelStyle = e.Enabled
                    ? Interaction.ResolveAnimated(menu.Label, new VisualState { Selected = selected },
                        0f, 0f, selectT)
                    : menu.Label.Disabled;
                var color = labelStyle.Color;
                float textX = r.X + m.PaddingX;
                if (e.Checked)
                {
                    view.Text("✓", new Rect(textX, r.Y, 14f, r.H),
                        labelStyle with { Color = Fade(menu.Check.Selected, appear) });
                    textX += 16f;
                }
                view.Text(e.Label, new Rect(textX, r.Y, r.W - (textX - r.X) - 16f, r.H),
                    labelStyle with { Color = Fade(color, appear) });
                if (!e.Submenu.IsEmpty)
                    view.Text("›", new Rect(r.Right - 16f, r.Y, 14f, r.H),
                        labelStyle with { AlignX = 0.5f, Color = Fade(color, appear) });
            }
        }

        private static void DrawToastsStatic(ref Ui view, UiContext ctx, Theme t, float lineH)
        {
            var p = t.Palette;
            var m = t.Metrics;
            ref readonly var skin = ref ctx.Styles.Toast();
            double lifetime = t.Motion.ToastSeconds;
            ctx.OverlayHost.Toasts.Advance(ctx.Now, lifetime);

            var toasts = ctx.OverlayHost.Toasts.Items;
            float y = ctx.ViewportH - (m.ToastInset > 0f ? m.ToastInset : m.Padding);
            int drawn = 0;

            for (int i = 0; i < toasts.Length; i++)
            {
                ref readonly var toast = ref toasts[i];
                if (!toast.IsActive) continue;

                double age = ctx.Now - toast.ShownAt;
                float appear = Ease.Clamp01((float)(age / 0.18));
                float fade = age > lifetime - 0.3 ? Ease.Clamp01((float)((lifetime - age) / 0.3)) : 1f;
                float alpha = appear * fade;
                if (alpha <= 0f) continue;

                var text = ToastQueue.TextOf(in toast);
                float w = view.MeasureText(text) + m.Padding * 2f;
                float h = lineH + m.Padding * 1.6f;
                float x = (ctx.ViewportW - w) * 0.5f;
                y -= h + 6f;

                var r = new Rect(x, y + (1f - appear) * 12f, w, h);
                view.Shadow(r, m.RadiusSmall, p.Shadow.WithAlpha(p.Shadow.A * alpha / 255f));
                var body = skin.Body.Normal;
                view.Box(r, body with
                {
                    Fill = body.Fill.WithAlpha(alpha),
                    Border = toast.Color.WithAlpha(alpha),
                });
                var label = skin.Label.Normal;
                view.Text(text, r,
                    label with { Color = label.Color.WithAlpha(alpha), AlignX = 0.5f });

                if (age < lifetime) ctx.RequestWake(ctx.Now + 1.0 / 60.0);

                drawn++;
                if (drawn >= 3) break;
            }
        }
    }

    // WithAlpha 是替换透明度不是相乘
    internal static Color Fade(in Color c, float alpha) => c.WithAlpha(c.A / 255f * alpha);

    // 浮层出现进度：控件关闭时把进度归零，展开时从 0 缓动到 1
    internal static float Appear(UiContext ctx, int key, in Motion motion)
        => ctx.AnimationsEnabled ? ctx.Values.Advance(ctx, key, 1f, (float)motion.PopupSeconds * 0.5f) : 1f;
}
