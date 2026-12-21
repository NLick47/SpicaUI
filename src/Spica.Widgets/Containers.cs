using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public ref struct ContainerScope
{
    private readonly UiContext _ctx;
    private readonly int _frameIndex;
    private readonly bool _advanceParent;
    private readonly bool _fixedSize;
    private readonly float _fixedW;
    private readonly float _fixedH;
    private readonly float _extraW;
    private readonly float _extraH;

    internal ContainerScope(UiContext ctx, int frameIndex, bool advanceParent,
        bool fixedSize, float fixedW, float fixedH, float extraW, float extraH)
    {
        _ctx = ctx;
        _frameIndex = frameIndex;
        _advanceParent = advanceParent;
        _fixedSize = fixedSize;
        _fixedW = fixedW;
        _fixedH = fixedH;
        _extraW = extraW;
        _extraH = extraH;
    }

    public readonly Rect Content => _ctx.LayoutStack[_frameIndex].Content;

    public readonly void Dispose()
    {
        ref var f = ref _ctx.LayoutStack[_frameIndex];
        float usedW, usedH;
        if (_fixedSize)
        {
            usedW = _fixedW;
            usedH = _fixedH;
        }
        else
        {
            float extentW = f.IsRow
                ? MathF.Max(0f, f.CursorX - f.Content.X - f.Gap)
                : f.MaxChildW;
            float extentH = f.IsRow
                ? f.MaxChildH
                : MathF.Max(0f, f.CursorY - f.Content.Y - f.Gap);
            usedW = extentW + _extraW;
            usedH = extentH + _extraH;
        }

        _ctx.LayoutDepth = _frameIndex;

        if (!_advanceParent || _frameIndex <= 0) return;

        ref var parent = ref _ctx.LayoutStack[_frameIndex - 1];
        if (parent.IsRow)
        {
            parent.CursorX += usedW + parent.Gap;
            if (usedH > parent.MaxChildH) parent.MaxChildH = usedH;
        }
        else
        {
            parent.CursorY += usedH + parent.Gap;
            if (usedW > parent.MaxChildW) parent.MaxChildW = usedW;
        }
    }
}

public static class ContainerWidgets
{
    extension(ref Ui ui)
    {
        public ContainerScope Padding(float pad) => ui.Padding(pad, pad);

        public ContainerScope Padding(float padX, float padY)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            Rect content = slot.Deflate(padX, padY);
            if (content.W < 0f) content = new Rect(content.X, content.Y, 0f, content.H);
            if (content.H < 0f) content = new Rect(content.X, content.Y, content.W, 0f);

            int idx = ctx.PushLayout(content, ctx.Theme.Spacing, isRow: false,
                0f, content.W, 0f, content.H);
            return new ContainerScope(ctx, idx, advanceParent: true,
                fixedSize: false, 0f, 0f, padX * 2f, padY * 2f);
        }

        public ContainerScope SizedBox(float width, float height)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            var content = new Rect(slot.X, slot.Y, MathF.Max(0f, width), MathF.Max(0f, height));

            int idx = ctx.PushLayout(content, ctx.Theme.Spacing, isRow: false,
                0f, content.W, 0f, content.H);
            return new ContainerScope(ctx, idx, advanceParent: true,
                fixedSize: true, content.W, content.H, 0f, 0f);
        }

        public ContainerScope Center(float width, float height) => ui.Align(width, height, 0.5f, 0.5f);

        public ContainerScope Align(float width, float height, float alignX, float alignY)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            Rect content = ui.Align(slot, width, height, alignX, alignY);

            int idx = ctx.PushLayout(content, ctx.Theme.Spacing, isRow: false,
                0f, content.W, 0f, content.H);
            return new ContainerScope(ctx, idx, advanceParent: true,
                fixedSize: true, content.W, content.H, 0f, 0f);
        }

        public ContainerScope Stack(Rect area)
        {
            var ctx = ui.Context;
            int idx = ctx.PushLayout(area, 0f, isRow: false, 0f, area.W, 0f, area.H);
            return new ContainerScope(ctx, idx, advanceParent: false,
                fixedSize: true, area.W, area.H, 0f, 0f);
        }

        public Rect MeasureContent(UiFrame build)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            int idx = ctx.PushLayout(slot, ctx.Theme.Spacing, isRow: false);

            using (ui.Measure()) build(ref ui);

            ref var f = ref ctx.LayoutStack[idx];
            // 光标走过的才是内容高度：MaxChildH 只是最高的那一项，末尾的间距不算
            float extent = f.CursorY - slot.Y;
            if (f.MaxChildH > 0f) extent -= f.Gap;
            var size = new Rect(slot.X, slot.Y, f.MaxChildW, MathF.Max(0f, extent));
            ctx.LayoutDepth = idx;
            return size;
        }

        public ContainerScope CenterContent(UiFrame build, float alignX = 0.5f, float alignY = 0.5f)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            Rect measured = ui.MeasureContent(build);
            Rect content = ui.Align(slot, measured.W, measured.H, alignX, alignY);

            int idx = ctx.PushLayout(content, ctx.Theme.Spacing, isRow: false,
                0f, content.W, 0f, content.H);
            build(ref ui);
            return new ContainerScope(ctx, idx, advanceParent: true,
                fixedSize: true, measured.W, measured.H, 0f, 0f);
        }
    }
}
