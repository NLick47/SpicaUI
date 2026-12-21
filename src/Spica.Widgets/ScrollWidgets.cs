using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public ref struct ScrollViewScope
{
    private readonly UiContext _ctx;
    private readonly int _frameIndex;
    private readonly int _savedClipDepth;
    private readonly int _key;
    private readonly Rect _viewport;
    private readonly float _maxX;
    private readonly float _maxY;
    private ScrollState _scroll;

    internal ScrollViewScope(UiContext ctx, int frameIndex, int savedClipDepth, int key,
        ScrollState scroll, Rect viewport, float maxX, float maxY)
    {
        _ctx = ctx;
        _frameIndex = frameIndex;
        _savedClipDepth = savedClipDepth;
        _key = key;
        _scroll = scroll;
        _viewport = viewport;
        _maxX = maxX;
        _maxY = maxY;
    }

    public readonly float ScrollX => _scroll.X;
    public readonly float ScrollY => _scroll.Y;
    public readonly Rect Viewport => _viewport;
    public readonly float MaxScroll => _maxY;
    public readonly float MaxScrollX => _maxX;
    public readonly float MaxScrollY => _maxY;

    public void EnsureVisible(float itemTop, float itemHeight)
        => _scroll.EnsureVisible(itemTop, itemHeight, _viewport.H, _maxY);

    public void EnsureVisibleX(float itemLeft, float itemWidth)
        => _scroll.EnsureVisibleX(itemLeft, itemWidth, _viewport.W, _maxX);

    public void EnsureVisible(float itemLeft, float itemTop, float itemWidth, float itemHeight)
    {
        _scroll.EnsureVisibleX(itemLeft, itemWidth, _viewport.W, _maxX);
        _scroll.EnsureVisible(itemTop, itemHeight, _viewport.H, _maxY);
    }

    public readonly void Dispose()
    {
        if (_key != 0)
        {
            ScrollWidgets.Remember(_ctx, _key, _scroll);
            _ctx.PopClip(_savedClipDepth);
        }
        _ctx.LayoutDepth = _frameIndex;
    }
}

public static class ScrollWidgets
{
    private sealed class Entry
    {
        public ScrollState Scroll;
        public int Revision;
        public long LastFrame;
    }

    private static readonly ConditionalWeakTable<UiContext, Dictionary<int, Entry>> States = new();
    private static readonly List<int> StaleKeys = new(16);

    internal static void Remember(UiContext ctx, int key, in ScrollState scroll)
    {
        var entry = Entries(ctx)[key];
        entry.Scroll = scroll;
        entry.LastFrame = ctx.FrameIndex;
    }

    private static Dictionary<int, Entry> Entries(UiContext ctx)
        => States.GetValue(ctx, static _ => new Dictionary<int, Entry>());

    private static void Sweep(UiContext ctx, Dictionary<int, Entry> table)
    {
        if (table.Count == 0) return;
        var stale = StaleKeys;
        stale.Clear();
        foreach (var pair in table)
        {
            if (ctx.FrameIndex - pair.Value.LastFrame > 600) stale.Add(pair.Key);
        }
        for (int i = 0; i < stale.Count; i++) table.Remove(stale[i]);
        stale.Clear();
    }

    private static Entry EntryOf(UiContext ctx, int key, Dictionary<int, Entry> table)
    {
        if (!table.TryGetValue(key, out var entry))
        {
            entry = new Entry();
            table[key] = entry;
        }
        entry.LastFrame = ctx.FrameIndex;
        return entry;
    }

    extension(ref Ui ui)
    {
        public ScrollViewScope ScrollView(string id, float viewportHeight, UiFrame build, float scrollBarOutset = 0f)
        {
            var ctx = ui.Context;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            Rect viewport = ctx.Allocate(w, viewportHeight, stretchWidth: true);
            return ui.ScrollViewCore(id, viewport, build, ScrollAxis.Vertical, scrollBarOutset);
        }

        public ScrollViewScope ScrollView(string id, Rect viewport, UiFrame build,
            ScrollAxis axis = ScrollAxis.Vertical, float scrollBarOutset = 0f)
            => ui.ScrollViewCore(id, viewport, build, axis, scrollBarOutset);

        public ScrollViewScope HScrollView(string id, float viewportHeight, UiFrame build, float scrollBarOutset = 0f)
        {
            var ctx = ui.Context;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            Rect viewport = ctx.Allocate(w, viewportHeight, stretchWidth: true);
            return ui.ScrollViewCore(id, viewport, build, ScrollAxis.Horizontal, scrollBarOutset);
        }

        public ScrollViewScope ScrollView2D(string id, Rect viewport, UiFrame build, float scrollBarOutset = 0f)
            => ui.ScrollViewCore(id, viewport, build, ScrollAxis.Both, scrollBarOutset);

        internal ScrollViewScope ScrollViewCore(string id, Rect viewport, UiFrame build, ScrollAxis axis,
            float scrollBarOutset)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var input = ctx.Input;
            bool horizontal = axis != ScrollAxis.Vertical;
            bool vertical = axis != ScrollAxis.Horizontal;
            if (viewport.W <= 0f || viewport.H <= 0f)
                return new ScrollViewScope(ctx, ctx.LayoutDepth, ctx.ClipStackDepth, 0, default, viewport, 0f, 0f);

            int key = ctx.ScopedHash(id);
            var table = Entries(ctx);
            if (table.Count >= 64 && ctx.FrameIndex % 300 == 0) Sweep(ctx, table);
            var entry = EntryOf(ctx, key, table);
            var scroll = entry.Scroll;

            var cache = ctx.LayoutNodes;
            var dbg = ctx.Layout;
            int frame = ctx.Diagnostics.Frame;
            long nodeKey = LayoutCache.KeyFor(ctx.LayoutParentKey, ctx.LayoutChildOrdinal, key);
            ctx.LayoutChildOrdinal++;
            long savedKey = ctx.LayoutParentKey;
            int savedOrdinal = ctx.LayoutChildOrdinal;

            bool hit = cache.TryHit(nodeKey, entry.Revision, viewport.W, viewport.H, frame,
                out float cachedW, out float cachedH, out byte flags);
            float totalW = viewport.W;
            float totalH = viewport.H;
            double measureMs = 0d;
            if (hit)
            {
                if (axis == ScrollAxis.Vertical)
                {
                    totalH = cachedH;
                }
                else if (axis == ScrollAxis.Horizontal)
                {
                    totalW = cachedW;
                    totalH = viewport.H;
                }
                else
                {
                    totalW = cachedW;
                    totalH = cachedH;
                }
                dbg.Hit();
            }
            else
            {
                long started = LayoutDebug.Enabled ? Stopwatch.GetTimestamp() : 0;
                ctx.LayoutParentKey = nodeKey;
                ctx.LayoutChildOrdinal = 0;
                MeasureAxis(ref ui, viewport, axis, build, out totalW, out totalH);
                ctx.LayoutParentKey = savedKey;
                ctx.LayoutChildOrdinal = savedOrdinal;
                if (started != 0)
                    measureMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                float storeW = axis == ScrollAxis.Vertical ? viewport.W : totalW;
                cache.Store(nodeKey, entry.Revision, viewport.W, viewport.H, storeW, totalH, 0, frame);
                dbg.Miss();
                dbg.Measure(measureMs);
            }

            float maxX = horizontal ? MathF.Max(0f, totalW - viewport.W) : 0f;
            float maxY = vertical ? MathF.Max(0f, totalH - viewport.H) : 0f;
            bool pointerInside = !ctx.InputOccluded && viewport.Contains(input.MouseX, input.MouseY);
            float xBefore = scroll.X, yBefore = scroll.Y;
            if (pointerInside) ScrollWheel.Apply(ref scroll, ctx, t, horizontal, vertical);
            bool stepping = axis switch
            {
                ScrollAxis.Vertical => scroll.Step(t.Motion, ScrollWheel.FrameDelta(ctx), maxY, ctx.Now),
                ScrollAxis.Horizontal => scroll.Step2D(t.Motion, ScrollWheel.FrameDelta(ctx), maxX, 0f, ctx.Now),
                _ => scroll.Step2D(t.Motion, ScrollWheel.FrameDelta(ctx), maxX, maxY, ctx.Now),
            };
            if (stepping) ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
            if (MathF.Abs(scroll.X - xBefore) > 0.01f || MathF.Abs(scroll.Y - yBefore) > 0.01f
                || ScrollWheel.RecentlyScrolled(scroll, ctx.Now))
                ctx.ScrollActive = true;
            if (UiProbe.Enabled) ctx.Probe.Scroll(key, scroll.Y, maxY, viewport.H, totalH);

            // 滚动条先于内容更新与绘制：外探到留白时不落在内容区的裁剪里，
            // 命中也不会被视口裁剪挡住；更新提前后拖动滚动条当帧就能同步内容位移。
            float barW = viewport.W + (vertical ? scrollBarOutset : 0f);
            float barH = viewport.H + (horizontal ? scrollBarOutset : 0f);
            var barArea = new Rect(viewport.X, viewport.Y, barW, barH);
            ScrollBarState bar = default;
            if (vertical)
            {
                bar = ScrollBar.Update(ref ui, key, barArea, ref scroll, maxY, viewport.H, totalH,
                    pointerInside, ctx.Now);
                ScrollBar.Draw(ref ui, in bar);
            }
            ScrollBarXState barX = default;
            if (horizontal)
            {
                barX = ScrollBar.UpdateX(ref ui, key, barArea, ref scroll, maxX, viewport.W, totalW,
                    pointerInside, ctx.Now);
                ScrollBar.DrawX(ref ui, in barX);
            }

            int clipSaved = ctx.PushClip(viewport);

            Rect content = axis switch
            {
                ScrollAxis.Vertical => new Rect(viewport.X, viewport.Y - scroll.Y, viewport.W, totalH),
                ScrollAxis.Horizontal => new Rect(viewport.X - scroll.X, viewport.Y, totalW, viewport.H),
                _ => new Rect(viewport.X - scroll.X, viewport.Y - scroll.Y, viewport.W, totalH),
            };
            int idx = ctx.PushLayout(content, 0f, isRow: axis == ScrollAxis.Horizontal);
            // 水平/双轴与垂直共用外层布局父键；测量时也使用同一个 nodeKey
            ctx.LayoutParentKey = nodeKey;
            ctx.LayoutChildOrdinal = 0;
            build(ref ui);
            ctx.LayoutParentKey = savedKey;
            ctx.LayoutChildOrdinal = savedOrdinal;

            ref var frameRef = ref ctx.LayoutStack[idx];
            bool changed;
            if (axis == ScrollAxis.Horizontal)
            {
                float extent = frameRef.CursorX - content.X;
                changed = MathF.Abs(extent - totalW) > 0.5f;
            }
            else if (axis == ScrollAxis.Vertical)
            {
                float extent = frameRef.CursorY - content.Y;
                changed = MathF.Abs(extent - totalH) > 0.5f;
            }
            else
            {
                float extentW = MathF.Max(viewport.W, frameRef.MaxChildW);
                float extentH = frameRef.CursorY - content.Y;
                changed = MathF.Abs(extentW - totalW) > 0.5f || MathF.Abs(extentH - totalH) > 0.5f;
            }
            if (changed)
            {
                entry.Revision++;
                ctx.RequestWakeAt(ctx.Now + 1.0 / 60.0);
            }
            dbg.Node(nodeKey, viewport.W, viewport.H,
                axis == ScrollAxis.Vertical ? viewport.W : totalW, totalH, hit, false, measureMs);

            return new ScrollViewScope(ctx, idx, clipSaved, key, scroll, viewport, maxX, maxY);
        }
    }

    private static void MeasureAxis(ref Ui ui, in Rect viewport, ScrollAxis axis, UiFrame build,
        out float totalW, out float totalH)
    {
        var ctx = ui.Context;
        if (axis == ScrollAxis.Horizontal)
        {
            totalH = viewport.H;
            totalW = MeasureHorizontal(ref ui, viewport, build);
            return;
        }
        if (axis == ScrollAxis.Both)
        {
            totalH = MeasureVertical(ref ui, viewport, build, out totalW);
            totalW = MathF.Max(viewport.W, totalW);
            return;
        }
        totalW = viewport.W;
        totalH = MeasureContent(ref ui, viewport, build);
    }

    private static float MeasureContent(ref Ui ui, in Rect viewport, UiFrame build)
        => MeasureVertical(ref ui, viewport, build, out _);

    private static float MeasureVertical(ref Ui ui, in Rect viewport, UiFrame build, out float totalW)
    {
        var ctx = ui.Context;
        var content = new Rect(viewport.X, viewport.Y, viewport.W, 1e7f);
        int idx = ctx.PushLayout(content, 0f, isRow: false);
        int clip = ctx.PushClip(viewport);
        using (ui.Measure()) build(ref ui);
        ctx.PopClip(clip);
        ref var frameRef = ref ctx.LayoutStack[idx];
        float extent = frameRef.CursorY - content.Y;
        totalW = frameRef.MaxChildW;
        ctx.LayoutDepth = idx;
        return MathF.Max(0f, extent);
    }

    private static float MeasureHorizontal(ref Ui ui, in Rect viewport, UiFrame build)
    {
        var ctx = ui.Context;
        var content = new Rect(viewport.X, viewport.Y, 1e7f, viewport.H);
        int idx = ctx.PushLayout(content, 0f, isRow: true);
        int clip = ctx.PushClip(viewport);
        using (ui.Measure()) build(ref ui);
        ctx.PopClip(clip);
        float extent = ctx.LayoutStack[idx].CursorX - content.X;
        ctx.LayoutDepth = idx;
        return MathF.Max(0f, extent);
    }
}
