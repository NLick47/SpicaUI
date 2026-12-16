using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class OverlayWidgets
{
    public enum TooltipPlacement
    {
        Below,
        Right,
        Above,
        Left,
        Auto,
    }

    extension(ref Ui ui)
    {
        public void Toast([InterpolatedStringHandlerArgument("ui")] TextHandler h, in Color? color = null)
        {
            var ctx = ui.Context;
            ctx.OverlayHost.Toasts.Show(h.Text, ctx.Now, color ?? ui.Context.Styles.Toast().Accent.Normal);
            ctx.RequestWake(ctx.Now + ui.Theme.Motion.ToastSeconds + 0.4);
        }

        public void Toast(string message, in Color? color = null)
        {
            var ctx = ui.Context;
            ctx.OverlayHost.Toasts.Show(message, ctx.Now, color ?? ui.Context.Styles.Toast().Accent.Normal);
            ctx.RequestWake(ctx.Now + ui.Theme.Motion.ToastSeconds + 0.4);
        }

        public void Toast(ReadOnlySpan<char> message, in Color? color = null)
        {
            var ctx = ui.Context;
            ctx.OverlayHost.Toasts.Show(message, ctx.Now, color ?? ui.Context.Styles.Toast().Accent.Normal);
            ctx.RequestWake(ctx.Now + ui.Theme.Motion.ToastSeconds + 0.4);
        }

        public void TooltipFor(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            in Rect anchor, bool hovered, TooltipPlacement placement = TooltipPlacement.Below)
            => ui.TooltipFor(WidgetId.Hash(id), h.Text, anchor, hovered, placement);

        public void TooltipFor(int id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            in Rect anchor, bool hovered, TooltipPlacement placement = TooltipPlacement.Below)
            => ui.TooltipFor(id, h.Text, anchor, hovered, placement);

        public void TooltipFor(string id, ReadOnlySpan<char> text, in Rect anchor, bool hovered,
            TooltipPlacement placement = TooltipPlacement.Below)
            => ui.TooltipFor(WidgetId.Hash(id), text, anchor, hovered, placement);

        public void TooltipFor(int id, ReadOnlySpan<char> text, in Rect anchor, bool hovered,
            TooltipPlacement placement = TooltipPlacement.Below)
        {
            var ctx = ui.Context;
            int wid = id;
            if (!hovered || text.IsEmpty)
            {
                ctx.Values.Set(wid, 0f);
                return;
            }
            if (ctx.HoverStartedId != wid)
            {
                ctx.HoverStartedId = wid;
                ctx.HoverStartedAt = ctx.Now;
            }

            double delay = ui.Theme.Motion.TooltipDelaySeconds;
            if (ctx.Now - ctx.HoverStartedAt < delay)
            {
                ctx.RequestWake(ctx.HoverStartedAt + delay);
                return;
            }

            var m = ui.Theme.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;
            float tw = ui.MeasureText(text) + m.Padding * 1.6f;
            float th = lineH + m.Padding * 1.2f;

            var viewport = new Rect(0f, 0f, ctx.ViewportW, ctx.ViewportH);
            PopoverSide side = placement switch
            {
                TooltipPlacement.Right => PopoverSide.Right,
                TooltipPlacement.Above => PopoverSide.Above,
                TooltipPlacement.Left => PopoverSide.Left,
                TooltipPlacement.Auto => PopoverSide.Auto,
                _ => PopoverSide.Below,
            };
            var bounds = PopoverLayout.Place(anchor, tw, th, viewport, side,
                side is PopoverSide.Left or PopoverSide.Right ? PopoverAlign.Center : PopoverAlign.Start,
                offset: side == PopoverSide.Right ? 8f : 6f, margin: 4f);

            ref var item = ref ctx.OverlayHost.Queue.Push();
            item.Kind = OverlayKind.Tooltip;
            item.Variant = ctx.CurrentVariant;
            item.Bounds = bounds;
            item.Key = wid;
            var memory = ctx.RentTextMemory(text.Length);
            text.CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsMemory(memory).Span);
            item.Text = memory;
        }

        public bool Modal(string id, ReadOnlySpan<char> title, ReadOnlySpan<char> body,
            ReadOnlySpan<char> confirmLabel, ReadOnlySpan<char> cancelLabel, ref bool open)
        {
            var ctx = ui.Context;
            int wid = WidgetId.Hash(id);
            if (!open)
            {
                ctx.Values.Set(wid, 0f);
                return false;
            }

            var t = ui.Theme;
            var m = t.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;
            ref readonly var modal = ref ctx.Styles.Modal();

            float appear = FrameWidgets.Appear(ctx, wid, t.Motion);

            float w = MathF.Min(420f, ctx.ViewportW - 80f);
            float h = lineH * 3f + m.Padding * 4f + m.ControlHeight;
            var panel = new Rect((ctx.ViewportW - w) * 0.5f, (ctx.ViewportH - h) * 0.45f + (1f - appear) * 12f, w, h);

            ref var item = ref ctx.OverlayHost.Queue.Push();
            item.Kind = OverlayKind.Modal;
            item.Bounds = panel;
            item.Key = wid;
            item.Int0 = open ? 1 : 0;
            item.Progress = 0f;

            bool confirmed = false;

            var full = new Rect(0, 0, ctx.ViewportW, ctx.ViewportH);
            var mst = Interaction.Update(ctx, wid ^ 0x33, full, focusable: false);
            if (mst.Clicked) open = false;

            ui.Surface(panel, FadeBox(modal.Body.Normal, appear), SurfaceLevel.Overlay, 0f, 1f - appear);

            ui.Text(title, new Rect(panel.X + m.Padding, panel.Y + m.Padding, panel.W - m.Padding * 2, lineH),
                FadeText(modal.Title.Normal, appear));

            ui.Text(body, new Rect(panel.X + m.Padding, panel.Y + m.Padding + lineH * 1.6f,
                panel.W - m.Padding * 2, lineH * 2), FadeText(modal.Text.Normal, appear));
            float btnY = panel.Bottom - m.Padding - m.ControlHeight;
            float btnW = 96f;

            var cancelRect = new Rect(panel.Right - m.Padding - btnW, btnY, btnW, m.ControlHeight);
            var cst = Interaction.Update(ctx, wid ^ 0x11, cancelRect, focusable: true);
            if (cst.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            ref readonly var cancelSkin = ref ctx.Styles.Button();
            var cancelState = new VisualState { Hovered = cst.Hovered, Pressed = cst.Held, Focused = cst.Focused };
            ui.Surface(cancelRect,
                FadeBox(Interaction.ResolveAnimated(cancelSkin.Body, cancelState, cst.HoverT, cst.PressT), appear),
                SurfaceLevel.Raised, cst.HoverT, cst.PressT);
            ui.Text(cancelLabel, new Rect(cancelRect.X, cancelRect.Y + cst.PressT, cancelRect.W, cancelRect.H),
                FadeText(Interaction.ResolveAnimated(cancelSkin.Label, cancelState, cst.HoverT, cst.PressT)
                    with { AlignX = 0.5f, AlignY = 0.5f }, appear));
            if (cst.Clicked || cst.Activated) open = false;

            var okRect = new Rect(cancelRect.X - btnW - m.Spacing, btnY, btnW, m.ControlHeight);
            var ost = Interaction.Update(ctx, wid ^ 0x22, okRect, focusable: true);
            if (ost.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            using (ui.Variant(Variants.Primary))
            {
                ref readonly var okSkin = ref ctx.Styles.Button();
                var okState = new VisualState { Hovered = ost.Hovered, Pressed = ost.Held, Focused = ost.Focused };
                ui.Surface(okRect,
                    FadeBox(Interaction.ResolveAnimated(okSkin.Body, okState, ost.HoverT, ost.PressT), appear),
                    SurfaceLevel.Raised, ost.HoverT, ost.PressT);
                ui.Text(confirmLabel, okRect,
                    FadeText(Interaction.ResolveAnimated(okSkin.Label, okState, ost.HoverT, ost.PressT)
                        with { AlignX = 0.5f, AlignY = 0.5f }, appear));
            }
            if (ost.Clicked || ost.Activated) { confirmed = true; open = false; }

            return confirmed;
        }

        public bool MenuItem(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            bool enabled = true)
            => ui.MenuItem(id, h.Text, enabled);

        public bool MenuItem(string id, ReadOnlySpan<char> label, bool enabled = true)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;
            ref readonly var menu = ref ctx.Styles.Menu();

            float w = ctx.MenuWidth;
            Rect r = ctx.Allocate(w, m.ControlHeight * 0.9f);
            var st = Interaction.Update(ctx, WidgetId.Hash(id), r, focusable: enabled);

            if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);

            float highlight = enabled ? st.HoverT : 0f;
            if (highlight > 0.01f)
                ui.Box(r, Interaction.ResolveAnimated(menu.Item, new VisualState { Hovered = enabled },
                    0f, 0f, highlight));

            var labelStyle = enabled
                ? Interaction.ResolveAnimated(menu.Label, new VisualState { Hovered = st.Hovered },
                    0f, 0f, highlight)
                : menu.Label.Disabled;
            ui.Text(label, new Rect(r.X + m.Padding, r.Y, r.W, r.H), labelStyle);

            return enabled && (st.Clicked || st.Activated);
        }
    }

    private static BoxStyle FadeBox(in BoxStyle s, float alpha) => s with
    {
        Fill = FrameWidgets.Fade(s.Fill, alpha),
        Border = FrameWidgets.Fade(s.Border, alpha),
    };

    private static TextStyle FadeText(in TextStyle s, float alpha)
        => s with { Color = FrameWidgets.Fade(s.Color, alpha) };
}
