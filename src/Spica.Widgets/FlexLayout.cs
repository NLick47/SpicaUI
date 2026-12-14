using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class FlexLayout
{
    extension(ref Ui ui)
    {
        public LayoutScope FlexRow(Rect area, float gap, scoped ReadOnlySpan<float> weights)
        {
            var ctx = ui.Context;
            int idx = ctx.PushLayout(area, gap, isRow: true);
            ref var f = ref ctx.LayoutStack[idx];
            f.GrowTotal = Sum(weights);
            f.GrowCount = weights.Length;
            return new LayoutScope(ctx, idx);
        }

        public LayoutScope FlexColumn(Rect area, float gap, scoped ReadOnlySpan<float> weights)
        {
            var ctx = ui.Context;
            int idx = ctx.PushLayout(area, gap, isRow: false);
            ref var f = ref ctx.LayoutStack[idx];
            f.GrowTotal = Sum(weights);
            f.GrowCount = weights.Length;
            return new LayoutScope(ctx, idx);
        }

        public Rect FlexItem(int index, scoped ReadOnlySpan<float> weights, float crossSize,
            float alignCross = 0f, float padding = 0f)
        {
            var ctx = ui.Context;
            if (ctx.LayoutDepth == 0 || index < 0 || index >= weights.Length || weights.Length == 0)
                return default;

            ref var f = ref ctx.LayoutStack[ctx.LayoutDepth - 1];
            float total = f.GrowTotal > 0f ? f.GrowTotal : Sum(weights);
            if (total <= 0f) total = weights.Length;
            float gapTotal = f.Gap * (weights.Length - 1);
            float available = f.IsRow ? f.Content.W - gapTotal : f.Content.H - gapTotal;
            if (available < 0f) available = 0f;

            float main = available * (weights[index] / total);
            float slotW = f.IsRow ? main : (crossSize > 0f ? crossSize : f.Content.W);
            float slotH = f.IsRow ? (crossSize > 0f ? crossSize : f.Content.H) : main;

            if (padding > 0f)
            {
                slotW = MathF.Max(0f, slotW - padding * 2f);
                slotH = MathF.Max(0f, slotH - padding * 2f);
            }

            float x = f.CursorX;
            float y = f.CursorY;
            if (f.IsRow)
            {
                y = f.Content.Y;
                if (alignCross > 0f && slotH < f.Content.H)
                    y += (f.Content.H - slotH) * alignCross;
                if (padding > 0f) { x += padding; y += padding; }
                f.CursorX += main + f.Gap;
            }
            else
            {
                x = f.Content.X;
                if (alignCross > 0f && slotW < f.Content.W)
                    x += (f.Content.W - slotW) * alignCross;
                if (padding > 0f) { x += padding; y += padding; }
                f.CursorY += main + f.Gap;
            }

            if (slotW > f.MaxChildW) f.MaxChildW = slotW;
            if (slotH > f.MaxChildH) f.MaxChildH = slotH;
            return new Rect(x, y, slotW, slotH);
        }

        public Rect Inset(Rect r, float pad) => r.Deflate(pad, pad);
        public Rect Inset(Rect r, float padX, float padY) => r.Deflate(padX, padY);

        public Rect DockTop(Rect area, float height, out Rect top)
        {
            top = new Rect(area.X, area.Y, area.W, height);
            return new Rect(area.X, area.Y + height, area.W, MathF.Max(0f, area.H - height));
        }

        public Rect DockBottom(Rect area, float height, out Rect bottom)
        {
            bottom = new Rect(area.X, area.Bottom - height, area.W, height);
            return new Rect(area.X, area.Y, area.W, MathF.Max(0f, area.H - height));
        }

        public Rect DockLeft(Rect area, float width, out Rect left)
        {
            left = new Rect(area.X, area.Y, width, area.H);
            return new Rect(area.X + width, area.Y, MathF.Max(0f, area.W - width), area.H);
        }

        public Rect DockRight(Rect area, float width, out Rect right)
        {
            right = new Rect(area.Right - width, area.Y, width, area.H);
            return new Rect(area.X, area.Y, MathF.Max(0f, area.W - width), area.H);
        }

        public Rect Center(Rect area, float w, float h)
            => new(area.X + (area.W - w) * 0.5f, area.Y + (area.H - h) * 0.5f, w, h);

        public Rect Align(Rect area, float w, float h, float alignX, float alignY)
            => new(area.X + (area.W - w) * alignX, area.Y + (area.H - h) * alignY, w, h);
    }

    private static float Sum(ReadOnlySpan<float> values)
    {
        float total = 0f;
        for (int i = 0; i < values.Length; i++) total += values[i];
        return total;
    }
}
