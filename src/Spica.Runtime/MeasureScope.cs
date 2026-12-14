using System;

namespace Spica.Runtime;

// 测量遍必须用作用域打开，异常时也能复位
public ref struct MeasureScope
{
    private readonly UiContext _ctx;
    private readonly bool _previous;

    internal MeasureScope(UiContext ctx)
    {
        _ctx = ctx;
        _previous = ctx.MeasureOnly;
        ctx.MeasureOnly = true;
    }

    // 上一帧测量没正常结束，这一帧必须回到绘制
    internal static void Reset(UiContext ctx) => ctx.MeasureOnly = false;

    public readonly void Dispose() => _ctx.MeasureOnly = _previous;
}

public static class MeasureScopeExtensions
{
    extension(ref Ui ui)
    {
        public MeasureScope Measure() => new(ui.Context);
    }
}
