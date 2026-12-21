using System;
using System.Diagnostics;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public ref struct LayoutBoxScope
{
    private readonly UiContext _ctx;
    private readonly int _parentDepth;
    private readonly long _savedKey;
    private readonly int _savedOrdinal;

    internal LayoutBoxScope(UiContext ctx, int parentDepth, long savedKey, int savedOrdinal, Rect rect)
    {
        _ctx = ctx;
        _parentDepth = parentDepth;
        _savedKey = savedKey;
        _savedOrdinal = savedOrdinal;
        Rect = rect;
    }

    public Rect Rect { get; }

    public readonly void Dispose()
    {
        _ctx.LayoutDepth = _parentDepth;
        _ctx.LayoutParentKey = _savedKey;
        _ctx.LayoutChildOrdinal = _savedOrdinal;
    }
}

public static class LayoutBox
{
    extension(ref Ui ui)
    {
        public LayoutBoxScope Box(string id, int version, SizeSpec width, SizeSpec height, UiFrame build)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var cache = ctx.LayoutNodes;
            var dbg = ctx.Layout;
            int frame = ctx.Diagnostics.Frame;

            Rect area = ctx.NextSlot();
            long parentKey = ctx.LayoutParentKey;
            long key = LayoutCache.KeyFor(parentKey, ctx.LayoutChildOrdinal, ctx.ScopedHash(id));
            int nextOrdinal = ctx.LayoutChildOrdinal + 1;
            ctx.LayoutChildOrdinal = nextOrdinal;

            float availableW = MathF.Max(0f, area.W);
            float availableH = MathF.Max(0f, area.H);
            bool fitW = width.IsFit;
            bool fitH = height.IsFit;

            float w = fitW ? 0f : width.Resolve(availableW, availableW);
            float h = fitH ? 0f : height.Resolve(availableH, availableH);

            // 固定尺寸方向用解析值，否则父容器变高就会每帧重测
            float constraintW = fitW ? availableW : w;
            float constraintH = fitH ? availableH : h;

            bool hit = cache.TryHit(key, version, constraintW, constraintH, frame,
                out float cachedW, out float cachedH, out byte flags);
            if (hit)
            {
                w = cachedW;
                h = cachedH;
                dbg.Hit();
            }
            else
            {
                dbg.Miss();
            }

            double measureMs = 0d;
            bool verify = hit && dbg.ShouldVerify(key, frame);
            if (!hit || verify)
            {
                float maxW = fitW ? availableW : w;
                float maxH = fitH ? MathF.Max(1f, availableH) : h;
                var content = new Rect(area.X, area.Y, MathF.Max(1f, maxW), MathF.Max(1f, maxH));
                int idx = ctx.PushLayout(content, t.Spacing, isRow: false, 0f, content.W, 0f, content.H);

                long started = LayoutDebug.Enabled ? Stopwatch.GetTimestamp() : 0;
                ctx.LayoutParentKey = key;
                ctx.LayoutChildOrdinal = 0;
                try
                {
                    using (ui.Measure()) build(ref ui);
                }
                finally
                {
                    ctx.LayoutParentKey = parentKey;
                    ctx.LayoutChildOrdinal = nextOrdinal;
                    ctx.LayoutDepth = idx;
                }
                if (started != 0)
                    measureMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;

                ref var f = ref ctx.LayoutStack[idx];
                float extentW = f.MaxChildW;
                float extentH = f.CursorY - content.Y;
                if (extentH > 0f) extentH -= t.Spacing;

                if (hit)
                {
                    if (fitW && MathF.Abs(extentW - w) > 0.5f) dbg.Mismatch(key, w, extentW);
                    if (fitH && MathF.Abs(extentH - h) > 0.5f) dbg.Mismatch(key, h, extentH);
                }
                else
                {
                    if (fitW) w = Resolve(extentW, width, availableW);
                    if (fitH) h = Resolve(extentH, height, availableH);

                    bool overflow = extentH > h + 0.5f || extentW > w + 0.5f;
                    flags = overflow ? LayoutCache.FlagOverflowed : (byte)0;
                    cache.Store(key, version, constraintW, constraintH, w, h, flags, frame);
                    if (fitW || fitH) dbg.Measure(measureMs);
                }
            }

            var rect = new Rect(area.X, area.Y, w, h);

            if (ctx.LayoutDepth > 0)
            {
                ref var parent = ref ctx.LayoutStack[ctx.LayoutDepth - 1];
                if (parent.IsRow)
                {
                    parent.CursorX += w + parent.Gap;
                    if (h > parent.MaxChildH) parent.MaxChildH = h;
                }
                else
                {
                    parent.CursorY += h + parent.Gap;
                    if (w > parent.MaxChildW) parent.MaxChildW = w;
                }
            }

            long savedKey = ctx.LayoutParentKey;
            int savedOrdinal = ctx.LayoutChildOrdinal;
            int parentDepth = ctx.LayoutDepth;

            int frameIdx = ctx.PushLayout(rect, t.Spacing, isRow: false, 0f, w, 0f, h);
            ctx.LayoutParentKey = key;
            ctx.LayoutChildOrdinal = 0;

            build(ref ui);

            // 和缓存尺寸比对，溢出就标记
            ref var boxFrame = ref ctx.LayoutStack[frameIdx];
            float drawnW = boxFrame.MaxChildW;
            float drawnH = boxFrame.CursorY - rect.Y;
            if (drawnH > 0f) drawnH -= t.Spacing;

            if (dbg.Verify && hit)
            {
                if (fitH && MathF.Abs(drawnH - h) > 0.5f) dbg.Mismatch(key, h, drawnH);
                if (fitW && MathF.Abs(drawnW - w) > 0.5f) dbg.Mismatch(key, w, drawnW);
            }

            bool overflowed = (flags & LayoutCache.FlagOverflowed) != 0
                              || drawnH > h + 0.5f || drawnW > w + 0.5f;
            if (overflowed) cache.MarkOverflow(key);

            ui.Anchor(id, rect);
            dbg.Node(key, constraintW, constraintH, w, h, hit, overflowed, measureMs);

            return new LayoutBoxScope(ctx, parentDepth, savedKey, savedOrdinal, rect);
        }
    }

    private static float Resolve(float measured, in SizeSpec spec, float available)
    {
        float value = MathF.Max(measured, spec.Min);
        if (value > spec.Max) value = spec.Max;
        if (value > available) value = available;
        return MathF.Max(0f, value);
    }
}
