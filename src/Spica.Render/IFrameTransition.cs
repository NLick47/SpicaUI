using System;
using Spica.Abstractions;

namespace Spica.Render;

/// <summary>帧末整帧过渡：宿主在场景提交后调用 Draw 叠在画面最上层，应用通过 IHostedApp.TakeTransitionRequest 按需提供</summary>
public interface IFrameTransition : IDisposable
{
    bool Active { get; }

    double EndAt { get; }

    bool Capture(IRenderBackend backend, in Rect viewport, int pixelWidth, int pixelHeight, double now);

    void Draw(GeometryRenderer renderer, float viewportW, float viewportH, in Color accent, double now);
}
