using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public ref struct OpacityScope
{
    private readonly UiContext _ctx;
    private readonly float _saved;

    internal OpacityScope(UiContext ctx, float alpha)
    {
        _ctx = ctx;
        _saved = ctx.LayerAlpha;
        if (float.IsNaN(alpha)) alpha = 1f;
        ctx.LayerAlpha = _saved * Math.Clamp(alpha, 0f, 1f);
    }

    public readonly void Dispose() => _ctx.LayerAlpha = _saved;
}

public ref struct TransformScope
{
    private readonly UiContext _ctx;
    private readonly float _scale;
    private readonly float _ox;
    private readonly float _oy;

    internal TransformScope(UiContext ctx, in Rect bounds, float scale, float offsetX, float offsetY)
    {
        _ctx = ctx;
        _scale = ctx.LayerScale;
        _ox = ctx.LayerOffsetX;
        _oy = ctx.LayerOffsetY;
        if (float.IsNaN(scale) || scale <= 0f) scale = 1f;
        float lx = bounds.CenterX * (1f - scale) + offsetX;
        float ly = bounds.CenterY * (1f - scale) + offsetY;
        // 内层先变换、外层再叠加
        ctx.LayerScale = _scale * scale;
        ctx.LayerOffsetX = _ox + lx * _scale;
        ctx.LayerOffsetY = _oy + ly * _scale;
    }

    public readonly void Dispose()
    {
        _ctx.LayerScale = _scale;
        _ctx.LayerOffsetX = _ox;
        _ctx.LayerOffsetY = _oy;
    }
}

public static class LayerScopes
{
    extension(ref Ui ui)
    {
        public OpacityScope PushOpacity(float alpha) => new(ui.Context, alpha);

        /// <summary>把状态变更留到帧末统一提交，避免绘制中改状态造成前后不一致</summary>
        public void Post(Action command) => ui.Context.Post(command);

        /// <summary>以 bounds 中心为轴做缩放与平移；裁剪与命中测试同步变换</summary>
        public TransformScope PushTransform(in Rect bounds, float scale = 1f, float offsetX = 0f, float offsetY = 0f)
            => new(ui.Context, bounds, scale, offsetX, offsetY);
    }
}
