using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public readonly record struct SizeSpec
{
    public float Value { get; init; }
    public float Min { get; init; }
    public float Max { get; init; }
    public bool IsFill { get; init; }

    public bool IsFit { get; init; }

    public static SizeSpec Fixed(float value) => new() { Value = MathF.Max(0f, value), Min = value, Max = value };
    public static SizeSpec Fill(float min = 0f, float max = float.MaxValue) => FillRemaining(min, max);
    public static SizeSpec FillRemaining(float min = 0f, float max = float.MaxValue) => new() { Min = min, Max = max, IsFill = true };
    public static SizeSpec Clamped(float preferred, float min, float max) => new() { Value = preferred, Min = min, Max = max };
    public static SizeSpec Fit(float min = 0f, float max = float.MaxValue) => new() { Min = min, Max = max, IsFit = true };

    public float Resolve(float preferred, float available = float.MaxValue)
    {
        float raw = IsFill ? available : (Value > 0f ? Value : preferred);
        if (raw < Min) raw = Min;
        if (raw > Max) raw = Max;
        if (available < float.MaxValue && raw > available) raw = MathF.Max(0f, available);
        return raw;
    }
}

public readonly record struct LayoutSlot
{
    public Rect Rect { get; init; }
    public bool IsValid => !Rect.IsEmpty;
}

public static class SizeLayout
{
    extension(ref Ui ui)
    {
        public LayoutSlot Slot(SizeSpec width, SizeSpec height)
        {
            var ctx = ui.Context;
            if (ctx.LayoutDepth == 0)
            {
                float w = width.Resolve(width.IsFill ? ctx.ViewportW : 0f, ctx.ViewportW);
                float h = height.Resolve(height.IsFill ? ctx.ViewportH : 0f, ctx.ViewportH);
                return new LayoutSlot { Rect = ctx.Allocate(w, h, width.IsFill) };
            }

            ref var f = ref ctx.LayoutStack[ctx.LayoutDepth - 1];
            float availableMain = f.IsRow ? MathF.Max(0f, f.Content.Right - f.CursorX) : MathF.Max(0f, f.Content.Bottom - f.CursorY);
            float availableCross = f.IsRow ? f.Content.H : f.Content.W;

            float rw = width.IsFill && f.IsRow
                ? width.Resolve(0f, availableMain)
                : width.Resolve(0f, f.IsRow ? float.MaxValue : availableCross);
            float rh = height.IsFill && !f.IsRow
                ? height.Resolve(0f, availableMain)
                : height.Resolve(0f, !f.IsRow ? float.MaxValue : availableCross);

            return new LayoutSlot { Rect = ctx.Allocate(rw, rh, width.IsFill && !f.IsRow) };
        }

        public LayoutSlot SlotIn(Rect area, SizeSpec width, SizeSpec height,
            float alignX = 0f, float alignY = 0f, float padding = 0f)
        {
            var inner = padding > 0f ? area.Deflate(padding, padding) : area;
            float w = width.Resolve(0f, inner.W);
            float h = height.Resolve(0f, inner.H);
            return new LayoutSlot
            {
                Rect = new Rect(
                    inner.X + (inner.W - w) * alignX,
                    inner.Y + (inner.H - h) * alignY,
                    w, h)
            };
        }

            public void Row(Rect area, float gap, scoped ReadOnlySpan<SizeSpec> widths, scoped Span<Rect> cells)
            => SplitCells(area, gap, widths, cells, horizontal: true);

        public void Column(Rect area, float gap, scoped ReadOnlySpan<SizeSpec> heights, scoped Span<Rect> cells)
            => SplitCells(area, gap, heights, cells, horizontal: false);
    }

    // 固定 + 弹性一次算完，按光标顺序申请会让 Fill 吃掉后面的空间
    public static void SplitCells(in Rect area, float gap, ReadOnlySpan<SizeSpec> specs,
        Span<Rect> cells, bool horizontal)
    {
        int n = Math.Min(specs.Length, cells.Length);
        if (n == 0) return;

        float end = horizontal ? area.Right : area.Bottom;
        float available = MathF.Max(0f, end - (horizontal ? area.X : area.Y) - gap * (n - 1));

        float fixedTotal = 0f;
        int fills = 0;
        for (int i = 0; i < n; i++)
        {
            if (specs[i].IsFill) fills++;
            else fixedTotal += specs[i].Value;
        }
        float share = fills > 0 ? MathF.Max(0f, available - fixedTotal) / fills : 0f;

        float pos = horizontal ? area.X : area.Y;
        for (int i = 0; i < n; i++)
        {
            var spec = specs[i];
            float size = spec.IsFill ? share : spec.Value;
            if (size < spec.Min) size = spec.Min;
            if (size > spec.Max) size = spec.Max;
            size = MathF.Min(size, MathF.Max(0f, end - pos));

            cells[i] = horizontal ? new Rect(pos, area.Y, size, area.H) : new Rect(area.X, pos, area.W, size);
            pos += size + gap;
        }
    }
}
