namespace Spica.Abstractions;

public readonly record struct BackendCaps
{
    public bool FlipU { get; init; }

    public bool FlipV { get; init; }

    public bool TopLeftOrigin { get; init; }

    public bool SupportsScissor { get; init; }

    public bool SupportsVertexColor { get; init; }

    public int MaxVerticesPerDraw { get; init; }

    public bool LogicalPresentation { get; init; }

    public static BackendCaps Standard { get; } = new()
    {
        TopLeftOrigin = true,
        SupportsScissor = true,
        SupportsVertexColor = true,
    };

    public BackendCaps WithFlipU(bool value) => this with { FlipU = value };
    public BackendCaps WithFlipV(bool value) => this with { FlipV = value };
}
