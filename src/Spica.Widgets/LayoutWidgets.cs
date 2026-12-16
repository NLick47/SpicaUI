using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class LayoutWidgets
{
    extension(ref Ui ui)
    {
        public LayoutScope Column(float gap = -1f)
        {
            var ctx = ui.Context;
            if (gap < 0f) gap = ui.Theme.Spacing;

            Rect area = ctx.NextSlot();
            int idx = ctx.PushLayout(area, gap, isRow: false);
            return new LayoutScope(ctx, idx, advanceParent: true);
        }

        public LayoutScope Column(Rect area, float gap = -1f, bool advanceParent = false)
        {
            var ctx = ui.Context;
            if (gap < 0f) gap = ui.Theme.Spacing;
            int idx = ctx.PushLayout(area, gap, isRow: false);
            return new LayoutScope(ctx, idx, advanceParent);
        }

        public LayoutScope Row(float gap = -1f)
        {
            var ctx = ui.Context;
            if (gap < 0f) gap = ui.Theme.Spacing;

            Rect area = ctx.NextSlot();
            int idx = ctx.PushLayout(area, gap, isRow: true);
            return new LayoutScope(ctx, idx, advanceParent: true);
        }

        public LayoutScope Row(Rect area, float gap = -1f, bool advanceParent = false)
        {
            var ctx = ui.Context;
            if (gap < 0f) gap = ui.Theme.Spacing;
            int idx = ctx.PushLayout(area, gap, isRow: true);
            return new LayoutScope(ctx, idx, advanceParent);
        }

        public LayoutScope Wrap(float gapX = -1f, float gapY = -1f)
        {
            var ctx = ui.Context;
            if (gapX < 0f) gapX = ui.Theme.Spacing;
            if (gapY < 0f) gapY = ui.Theme.Spacing;
            Rect area = ctx.NextSlot();
            int idx = ctx.PushLayout(area, gapX, isRow: true);
            ref var f = ref ctx.LayoutStack[idx];
            f.Wrap = true;
            f.WrapGapY = gapY;
            return new LayoutScope(ctx, idx);
        }

        public LayoutScope Wrap(Rect area, float gapX = -1f, float gapY = -1f)
        {
            var ctx = ui.Context;
            if (gapX < 0f) gapX = ui.Theme.Spacing;
            if (gapY < 0f) gapY = ui.Theme.Spacing;
            int idx = ctx.PushLayout(area, gapX, isRow: true);
            ref var f = ref ctx.LayoutStack[idx];
            f.Wrap = true;
            f.WrapGapY = gapY;
            return new LayoutScope(ctx, idx, advanceParent: false);
        }

        public float AspectHeight(float width, float aspect)
            => aspect > 0f ? width / aspect : 0f;

        public float AspectWidth(float height, float aspect)
            => aspect > 0f ? height * aspect : 0f;

        public Rect AspectRect(in Rect area, float aspect, float alignX = 0f, float alignY = 0f)
        {
            if (aspect <= 0f || area.IsEmpty) return default;
            float w = area.W, h = w / aspect;
            if (h > area.H)
            {
                h = area.H;
                w = h * aspect;
            }
            return new Rect(area.X + (area.W - w) * alignX, area.Y + (area.H - h) * alignY, w, h);
        }

        public ClipScope Clip(Rect r)
        {
            var ctx = ui.Context;
            int saved = ctx.PushClip(r);
            return new ClipScope(ctx, saved);
        }

        public ClipScope ClipRounded(Rect r, float radius)
        {
            var ctx = ui.Context;
            int saved = ctx.PushClipRounded(r, radius);
            return new ClipScope(ctx, saved);
        }

        public LayoutScope Panel(Rect r, BoxStyle style = default)
        {
            if (style.Fill.A == 0 && style.BorderWidth == 0f) style = ui.Theme.BoxStyle;

            ui.Box(r, style);
            float p = style.Padding;
            var content = r.Deflate(p, p);
            return ui.Column(content, ui.Theme.Spacing);
        }
    }
}
