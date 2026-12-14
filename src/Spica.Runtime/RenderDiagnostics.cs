using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public readonly record struct RenderInfo
{
    public float DpiScale { get; init; }
    public bool FlipU { get; init; }
    public bool FlipV { get; init; }
    public bool LogicalPresentation { get; init; }
    public string RendererName { get; init; }
    public int AtlasSize { get; init; }
    public bool LinearAtlasSampling { get; init; }
}

public static class RenderDiagnostics
{
    extension(ref Ui ui)
    {
        public RenderInfo RenderInfo => new()
        {
            DpiScale = ui.Context.DpiScale,
            FlipU = ui.Context.Caps.FlipU,
            FlipV = ui.Context.Caps.FlipV,
            LogicalPresentation = ui.Context.Caps.LogicalPresentation,
        };
    }
}
