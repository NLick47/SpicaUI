using System;

namespace Spica.Abstractions;

public interface IRenderBackend : IDisposable
{
    BackendCaps Caps { get; }

    TextureHandle CreateTexture(int width, int height, bool renderTarget = false);

    void DestroyTexture(TextureHandle texture);

    void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
        ReadOnlySpan<byte> pixels, int pitch);

    bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
        ReadOnlySpan<int> indices, Rect? clip);

    string Name { get; }

    string? LastError { get; }

    void BeginFrame(in Color clear);

    void EndFrame();

    bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height);

    bool Capture(string path, int width, int height);

    bool SupportsStencil { get; }
    bool SupportsShaderBlur { get; }
}
