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
