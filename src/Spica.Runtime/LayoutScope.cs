using System;
using Spica.Abstractions;

namespace Spica.Runtime;

// 持有 UiContext 而非 ref Ui，否则 CS9050
public ref struct LayoutScope
{
    private readonly UiContext _ctx;
    private readonly int _frameIndex;
    private readonly bool _advanceParent;

    public LayoutScope(UiContext ctx, int frameIndex, bool advanceParent = true)
    {
        _ctx = ctx;
        _frameIndex = frameIndex;
        _advanceParent = advanceParent;
    }

    public readonly Rect Content
    {
        get
        {
            ref var f = ref _ctx.LayoutStack[_frameIndex];
            return f.Content;
        }
    }

    public readonly void Dispose()
    {
        ref var f = ref _ctx.LayoutStack[_frameIndex];
        float usedW = f.IsRow
            ? MathF.Max(0f, f.CursorX - f.Content.X - f.Gap)
            : f.MaxChildW;
        float usedH = f.IsRow
            ? f.MaxChildH
            : MathF.Max(0f, f.CursorY - f.Content.Y - f.Gap);
        if (f.Wrap)
        {
            usedH = f.CursorY - f.Content.Y + f.RowHeight;
            if (_frameIndex > 0 && !_ctx.LayoutStack[_frameIndex - 1].IsRow)
                usedW = f.Content.W;
        }

        _ctx.LayoutDepth = _frameIndex;

        // 外层已推进父光标，这里再推进会多出一整块内容高度
        if (_frameIndex > 0 && _advanceParent)
        {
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
}

public ref struct ClipScope
{
    private readonly UiContext _ctx;
    private readonly int _savedClipDepth;

    public ClipScope(UiContext ctx, int savedClipDepth)
    {
        _ctx = ctx;
        _savedClipDepth = savedClipDepth;
    }

    public readonly void Dispose() => _ctx.PopClip(_savedClipDepth);
}
