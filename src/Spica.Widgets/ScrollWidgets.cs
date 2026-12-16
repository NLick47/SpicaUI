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
    private readonly float _max;
    private ScrollState _scroll;

    internal ScrollViewScope(UiContext ctx, int frameIndex, int savedClipDepth, int key,
        ScrollState scroll, Rect viewport, float max)
    {
        _ctx = ctx;
        _frameIndex = frameIndex;
        _savedClipDepth = savedClipDepth;
        _key = key;
        _scroll = scroll;
        _viewport = viewport;
        _max = max;
    }

    public readonly float ScrollY => _scroll.Y;
    public readonly Rect Viewport => _viewport;
    public readonly float MaxScroll => _max;

    public void EnsureVisible(float itemTop, float itemHeight)
        => _scroll.EnsureVisible(itemTop, itemHeight, _viewport.H, _max);

    public readonly void Dispose()
    {
        ScrollWidgets.Remember(_ctx, _key, _scroll);
        _ctx.PopClip(_savedClipDepth);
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
            var t = ui.Theme;
            var input = ctx.Input;

            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            Rect viewport = ctx.Allocate(w, viewportHeight, stretchWidth: true);

            int key = WidgetId.Hash(id);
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

            bool hit = cache.TryHit(nodeKey, entry.Revision, viewport.W, viewportHeight, frame,
                out _, out float totalH, out byte flags);
            double measureMs = 0d;
            if (hit)
            {
                dbg.Hit();
            }
            else
            {
                long started = LayoutDebug.Enabled ? Stopwatch.GetTimestamp() : 0;
                ctx.LayoutParentKey = nodeKey;
                ctx.LayoutChildOrdinal = 0;
                totalH = MeasureContent(ref ui, viewport, build);
                ctx.LayoutParentKey = savedKey;
                ctx.LayoutChildOrdinal = savedOrdinal;
                if (started != 0)
                    measureMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
                cache.Store(nodeKey, entry.Revision, viewport.W, viewportHeight, viewport.W, totalH, 0, frame);
                dbg.Miss();
                dbg.Measure(measureMs);
            }

            float maxScroll = MathF.Max(0f, totalH - viewportHeight);
            bool pointerInside = !ctx.InputOccluded && viewport.Contains(input.MouseX, input.MouseY);
            float scrollBefore = scroll.Y;
            if (pointerInside) ScrollWheel.Apply(ref scroll, ctx, t);
            if (scroll.Step(t.Motion, ScrollWheel.FrameDelta(ctx), maxScroll, ctx.Now))
                ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
            if (MathF.Abs(scroll.Y - scrollBefore) > 0.01f) ctx.ScrollActive = true;
            if (UiProbe.Enabled) ctx.Probe.Scroll(key, scroll.Y, maxScroll, viewportHeight, totalH);

            // 滚动条先于内容更新与绘制：外探到右侧留白时不落在内容区的裁剪里，
            // 命中也不会被视口裁剪挡住；更新提前后拖动滚动条当帧就能同步内容位移。
            var barArea = scrollBarOutset > 0f
                ? new Rect(viewport.X, viewport.Y, viewport.W + scrollBarOutset, viewport.H)
                : viewport;
            var bar = ScrollBar.Update(ref ui, key, barArea, ref scroll, maxScroll,
                viewportHeight, totalH, pointerInside, ctx.Now);
            ScrollBar.Draw(ref ui, in bar);

            int clipSaved = ctx.PushClip(viewport);

            var content = new Rect(viewport.X, viewport.Y - scroll.Y, viewport.W, totalH);
            int idx = ctx.PushLayout(content, 0f, isRow: false);

            ctx.LayoutParentKey = nodeKey;
            ctx.LayoutChildOrdinal = 0;
            build(ref ui);
            ctx.LayoutParentKey = savedKey;
            ctx.LayoutChildOrdinal = savedOrdinal;

            ref var frameRef = ref ctx.LayoutStack[idx];
            float extent = frameRef.CursorY - content.Y;
            bool changed = MathF.Abs(extent - totalH) > 0.5f;
            if (changed)
            {
                entry.Revision++;
                ctx.RequestWakeAt(ctx.Now + 1.0 / 60.0);
            }
            dbg.Node(nodeKey, viewport.W, viewportHeight, viewport.W, totalH, hit, false, measureMs);

            return new ScrollViewScope(ctx, idx, clipSaved, key, scroll, viewport, maxScroll);
        }
    }

    private static float MeasureContent(ref Ui ui, in Rect viewport, UiFrame build)
    {
        var ctx = ui.Context;
        var content = new Rect(viewport.X, viewport.Y, viewport.W, 1e7f);
        int idx = ctx.PushLayout(content, 0f, isRow: false);
        int clip = ctx.PushClip(viewport);
        using (ui.Measure()) build(ref ui);
        ctx.PopClip(clip);
        float extent = ctx.LayoutStack[idx].CursorY - content.Y;
        ctx.LayoutDepth = idx;
        return MathF.Max(0f, extent);
    }
}
