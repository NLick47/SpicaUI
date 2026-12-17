using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Native.Sdl;

namespace Spica.Render.Sdl;

public sealed unsafe class SdlRenderBackend : IRenderBackend
{
    private readonly nint _renderer;
    private readonly string _rendererName;
    private bool _disposed;
    private nint _cornerMaskTexture;
    private int _cornerMaskRadius;
    private int _cornerMaskBlendMode;

    public Action<Color>? FrameBeginOverride { get; set; }
    public Action? FrameEndOverride { get; set; }
    public Func<string, int, int, bool>? CaptureOverride { get; set; }

    public SdlRenderBackend(nint renderer, bool logicalPresentation = true)
    {
        _renderer = renderer;
        if (_renderer == 0) throw new ArgumentException("SDL renderer handle is null", nameof(renderer));

        byte* name = SdlTextures.SDL_GetRendererName(renderer);
        string rendererName = name is null ? "" : Marshal.PtrToStringUTF8((nint)name) ?? "";
        _rendererName = rendererName;

        bool software = rendererName.Equals("software", StringComparison.OrdinalIgnoreCase);
        bool flipU;
        bool flipV;
        if (ProbeOrientation() is { } measured)
        {
            (flipU, flipV) = measured;
        }
        else
        {
            flipU = !logicalPresentation && !software;
            flipV = false;
        }

        if (Environment.GetEnvironmentVariable("SPICA_FLIP_U") is { } flipOverride)
            flipU = flipOverride != "0";
        if (Environment.GetEnvironmentVariable("SPICA_FLIP_V") is { } flipVOverride)
            flipV = flipVOverride != "0";

        Caps = BackendCaps.Standard.WithFlipU(flipU).WithFlipV(flipV) with { LogicalPresentation = logicalPresentation };
        SdlTextures.SDL_SetRenderDrawBlendMode(renderer, SdlTextures.BlendModeBlend);
        SdlTextures.SDL_SetRenderVSync(renderer, 1);
    }

    // 纹理方向探针：不同渲染器（Metal / GL / Vulkan / 软件）不保证一致，按名字猜会错，必须实测。
    // 左上应为红；读到绿说明 U 被镜像，蓝说明 V 被镜像，白说明两者都被镜像。
    private (bool FlipU, bool FlipV)? ProbeOrientation()
    {
        TextureHandle probe = CreateTexture(2, 2);
        if (probe.IsNull) return null;

        int logicalW, logicalH, mode;
        SdlTextures.SDL_GetRenderLogicalPresentation(_renderer, &logicalW, &logicalH, &mode);

        try
        {
            // RGBA8888 是 0xRRGGBBAA，小端内存顺序是 A、B、G、R。
            Span<byte> pixels = stackalloc byte[16];
            pixels[0] = 255; pixels[1] = 0; pixels[2] = 0; pixels[3] = 255;
            pixels[4] = 255; pixels[5] = 0; pixels[6] = 255; pixels[7] = 0;
            pixels[8] = 255; pixels[9] = 255; pixels[10] = 0; pixels[11] = 0;
            pixels[12] = 255; pixels[13] = 255; pixels[14] = 255; pixels[15] = 255;
            UpdateTexture(probe, 0, 0, 2, 2, pixels, 8);

            SdlTextures.SDL_SetRenderLogicalPresentation(_renderer, 0, 0, SdlTextures.LogicalPresentationDisabled);
            SdlTextures.SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
            SdlTextures.SDL_RenderClear(_renderer);

            Span<Vertex> quad = stackalloc Vertex[4];
            quad[0] = new Vertex { X = 0f, Y = 0f, R = 1f, G = 1f, B = 1f, A = 1f, U = 0f, V = 0f };
            quad[1] = new Vertex { X = 2f, Y = 0f, R = 1f, G = 1f, B = 1f, A = 1f, U = 1f, V = 0f };
            quad[2] = new Vertex { X = 2f, Y = 2f, R = 1f, G = 1f, B = 1f, A = 1f, U = 1f, V = 1f };
            quad[3] = new Vertex { X = 0f, Y = 2f, R = 1f, G = 1f, B = 1f, A = 1f, U = 0f, V = 1f };
            Span<int> indices = stackalloc int[6] { 0, 1, 2, 0, 2, 3 };
            DrawGeometry(probe, quad, indices, null);

            var rect = new SdlTextures.Rect { X = 0, Y = 0, W = 2, H = 2 };
            var surface = SdlTextures.SDL_RenderReadPixels(_renderer, &rect);
            if (surface == null) return null;

            var rgba = SdlTextures.SDL_ConvertSurface(surface, SdlTextures.PixelFormatRGBA8888);
            SdlTextures.SDL_DestroySurface(surface);
            if (rgba == null) return null;

            byte* p = (byte*)rgba->Pixels;
            var result = Classify(p, p + rgba->Pitch + 4);
            SdlTextures.SDL_DestroySurface(rgba);
            return result;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            SdlTextures.SDL_SetRenderLogicalPresentation(_renderer, logicalW, logicalH, mode);
            SdlTextures.SDL_RenderClear(_renderer);
            DestroyTexture(probe);
        }
    }

    private static (bool, bool)? Classify(byte* topLeft, byte* bottomRight)
    {
        bool tlRed = IsColor(topLeft, 255, 0, 0), tlGreen = IsColor(topLeft, 0, 255, 0);
        bool tlBlue = IsColor(topLeft, 0, 0, 255), tlWhite = IsColor(topLeft, 255, 255, 255);
        bool brWhite = IsColor(bottomRight, 255, 255, 255), brBlue = IsColor(bottomRight, 0, 0, 255);
        bool brGreen = IsColor(bottomRight, 0, 255, 0), brRed = IsColor(bottomRight, 255, 0, 0);

        if (tlRed && brWhite) return (false, false);
        if (tlGreen && brBlue) return (true, false);
        if (tlBlue && brGreen) return (false, true);
        if (tlWhite && brRed) return (true, true);
        return null;
    }

    private static bool IsColor(byte* p, int r, int g, int b)
        => Math.Abs(p[3] - r) < 40 && Math.Abs(p[2] - g) < 40 && Math.Abs(p[1] - b) < 40;

    public BackendCaps Caps { get; }
    public string Name => string.IsNullOrEmpty(_rendererName) ? "SDL" : _rendererName;
    public string? LastError => SdlTextures.GetError();

    // SDL_RenderGeometry 路径没有 stencil 契约，也不支持自定义 shader 模糊。
    public bool SupportsStencil => false;
    public bool SupportsShaderBlur => false;

    public void BeginFrame(in Color clear)
    {
        if (FrameBeginOverride is { } begin) { begin(clear); return; }
        SdlTextures.SDL_SetRenderDrawColor(_renderer, clear.R, clear.G, clear.B, clear.A);
        SdlTextures.SDL_RenderClear(_renderer);
    }

    public void EndFrame()
    {
        if (FrameEndOverride is { } end) { end(); return; }
        SdlTextures.SDL_RenderPresent(_renderer);
    }

    public bool Capture(string path, int width, int height)
    {
        if (CaptureOverride is { } capture) return capture(path, width, height);
        return SdlScreenshot.Save(_renderer, path, width, height);
    }

    public bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height)
    {
        width = height = 0;
        if (_disposed) return false;

        // 读回用的是当前渲染目标的像素坐标：开了逻辑分辨率时要自己把逻辑矩形换算过去。
        // 必须取 Current 版本，GetRenderOutputSize 只看窗口，离屏纹理目标会被读成左上角一块。
        int outW, outH, logicalW, logicalH, mode;
        SdlTextures.SDL_GetCurrentRenderOutputSize(_renderer, &outW, &outH);
        SdlTextures.SDL_GetRenderLogicalPresentation(_renderer, &logicalW, &logicalH, &mode);
        bool logical = mode != SdlTextures.LogicalPresentationDisabled && logicalW > 0 && logicalH > 0;
        float sx = logical ? (float)outW / logicalW : 1f;
        float sy = logical ? (float)outH / logicalH : 1f;

        var r = new SdlTextures.Rect
        {
            X = (int)MathF.Round(rect.X * sx), Y = (int)MathF.Round(rect.Y * sy),
            W = (int)MathF.Round(rect.W * sx), H = (int)MathF.Round(rect.H * sy),
        };
        if (r.W <= 0 || r.H <= 0) return false;

        var surface = SdlTextures.SDL_RenderReadPixels(_renderer, &r);
        if (surface == null) return false;
        try
        {
            width = surface->W;
            height = surface->H;
            if (width <= 0 || height <= 0 || pixels.Length < width * height * 4)
            {
                width = height = 0;
                return false;
            }
            var src = new ReadOnlySpan<byte>(surface->Pixels, surface->Pitch * height);
            int row = width * 4;
            for (int y = 0; y < height; y++)
                src.Slice(y * surface->Pitch, row).CopyTo(pixels.Slice(y * row, row));
            return true;
        }
        finally
        {
            SdlTextures.SDL_DestroySurface(surface);
        }
    }

    public nint NativeRenderer => _renderer;

    public TextureHandle CreateTexture(int width, int height, bool renderTarget = false)
    {
        if (renderTarget)
        {
            var handle = SdlTextures.SDL_CreateTexture(_renderer, SdlTextures.PixelFormatRGBA8888,
                SdlTextures.TextureAccessTarget, width, height);
            if (handle != 0)
            {
                SdlTextures.SDL_SetTextureBlendMode(handle, SdlTextures.BlendModeBlend);
                SdlTextures.SDL_SetTextureScaleMode(handle, SdlTextures.ScaleModeLinear);
            }
            return new TextureHandle(handle);
        }

        uint props = SdlTextures.SDL_CreateProperties();
        if (props == 0) return TextureHandle.Null;
        try
        {
            SetNum(props, "SDL.texture.create.format", SdlTextures.PixelFormatRGBA8888);
            SetNum(props, "SDL.texture.create.access", SdlTextures.TextureAccessStatic);
            SetNum(props, "SDL.texture.create.width", width);
            SetNum(props, "SDL.texture.create.height", height);
            var handle = SdlTextures.SDL_CreateTextureWithProperties(_renderer, props);
            if (handle != 0)
            {
                SdlTextures.SDL_SetTextureBlendMode(handle, SdlTextures.BlendModeBlend);
                SdlTextures.SDL_SetTextureScaleMode(handle, SdlTextures.ScaleModeLinear);
            }
            return new TextureHandle(handle);
        }
        finally
        {
            SdlTextures.SDL_DestroyProperties(props);
        }
    }

    public void DestroyTexture(TextureHandle texture)
    {
        if (!texture.IsNull) SdlTextures.SDL_DestroyTexture(texture.Value);
    }

    public void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
        ReadOnlySpan<byte> pixels, int pitch)
    {
        if (texture.IsNull || pixels.IsEmpty) return;
        var rect = new SdlTextures.Rect { X = x, Y = y, W = width, H = height };
        fixed (byte* p = pixels)
        {
            if (!SdlTextures.SDL_UpdateTexture(texture.Value, &rect, p, pitch))
                throw new InvalidOperationException($"SDL_UpdateTexture failed: {SdlTextures.GetError()}");
        }
    }

    public bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
        ReadOnlySpan<int> indices, Rect? clip)
    {
        if (vertices.IsEmpty || indices.IsEmpty) return true;
        ApplyClip(clip);
        fixed (Vertex* vp = vertices)
        fixed (int* ip = indices)
        {
            return SdlTextures.SDL_RenderGeometry(_renderer, texture.Value,
                vp, vertices.Length, ip, indices.Length);
        }
    }

    /// <summary>
    /// 透明窗口帧末擦掉四个圆角外的像素，圆角边缘按像素覆盖率抗锯齿。
    /// 用物理像素坐标绘制（临时关闭逻辑缩放），避免系统窗口区域裁剪产生锯齿。
    /// </summary>
    public bool ApplyRoundedWindowMask(float viewportWidth, float viewportHeight, float radiusLogical)
    {
        if (_disposed || radiusLogical <= 0f || viewportWidth <= 0f || viewportHeight <= 0f) return false;

        int outW, outH;
        if (!SdlTextures.SDL_GetCurrentRenderOutputSize(_renderer, &outW, &outH)) return false;
        if (outW <= 0 || outH <= 0) return false;

        float scale = MathF.Min(outW / viewportWidth, outH / viewportHeight);
        if (scale <= 0f) return false;
        int radius = Math.Max(1, (int)MathF.Round(radiusLogical * scale));
        radius = Math.Min(radius, Math.Min(outW, outH) / 2);
        if (radius <= 0 || !EnsureCornerMask(radius)) return false;

        int logicalW = 0, logicalH = 0, logicalMode = SdlTextures.LogicalPresentationDisabled;
        bool hadLogical = SdlTextures.SDL_GetRenderLogicalPresentation(_renderer, &logicalW, &logicalH, &logicalMode);
        bool disableLogical = hadLogical && logicalMode != SdlTextures.LogicalPresentationDisabled;
        if (disableLogical)
            SdlTextures.SDL_SetRenderLogicalPresentation(_renderer, 0, 0, SdlTextures.LogicalPresentationDisabled);

        Span<Vertex> vertices = stackalloc Vertex[16];
        Span<int> indices = stackalloc int[24];
        bool flipU = Caps.FlipU, flipV = Caps.FlipV;
        float r = radius;
        AddCornerQuad(vertices, indices, 0, 0f, 0f, r, r, flipU, flipV, mirrorX: false, mirrorY: false);
        AddCornerQuad(vertices, indices, 1, outW - r, 0f, outW, r, flipU, flipV, mirrorX: true, mirrorY: false);
        AddCornerQuad(vertices, indices, 2, 0f, outH - r, r, outH, flipU, flipV, mirrorX: false, mirrorY: true);
        AddCornerQuad(vertices, indices, 3, outW - r, outH - r, outW, outH, flipU, flipV, mirrorX: true, mirrorY: true);

        SdlTextures.SDL_SetRenderClipRect(_renderer, null);
        SdlTextures.SDL_SetRenderDrawBlendMode(_renderer, _cornerMaskBlendMode);
        bool ok;
        fixed (Vertex* vp = vertices)
        fixed (int* ip = indices)
        {
            // 每个角 4 个顶点 / 6 个索引
            ok = SdlTextures.SDL_RenderGeometry(_renderer, _cornerMaskTexture, vp, vertices.Length, ip, indices.Length);
        }
        SdlTextures.SDL_SetRenderDrawBlendMode(_renderer, SdlTextures.BlendModeBlend);
        if (disableLogical)
            SdlTextures.SDL_SetRenderLogicalPresentation(_renderer, logicalW, logicalH, logicalMode);
        return ok;
    }

    private bool EnsureCornerMask(int radius)
    {
        if (_cornerMaskTexture != 0 && _cornerMaskRadius == radius) return true;

        if (_cornerMaskTexture != 0)
        {
            SdlTextures.SDL_DestroyTexture(_cornerMaskTexture);
            _cornerMaskTexture = 0;
            _cornerMaskRadius = 0;
        }

        if (_cornerMaskBlendMode == 0)
        {
            // 目标 -= 源（destination-out）：RGB 与 Alpha 都乘以 1 - 源 Alpha
            _cornerMaskBlendMode = SdlTextures.SDL_ComposeCustomBlendMode(
                SdlTextures.BlendFactorZero, SdlTextures.BlendFactorOneMinusSrcAlpha, SdlTextures.BlendOperationAdd,
                SdlTextures.BlendFactorZero, SdlTextures.BlendFactorOneMinusSrcAlpha, SdlTextures.BlendOperationAdd);
            if (_cornerMaskBlendMode == 0) return false;
        }

        nint texture = SdlTextures.SDL_CreateTexture(_renderer, SdlTextures.PixelFormatRGBA8888,
            SdlTextures.TextureAccessStatic, radius, radius);
        if (texture == 0) return false;

        byte[] pixels = GC.AllocateUninitializedArray<byte>(radius * radius * 4);
        for (int y = 0; y < radius; y++)
        for (int x = 0; x < radius; x++)
        {
            float dx = x + 0.5f - radius;
            float dy = y + 0.5f - radius;
            float coverage = Math.Clamp(radius - MathF.Sqrt(dx * dx + dy * dy) + 0.5f, 0f, 1f);
            byte cut = (byte)MathF.Round((1f - coverage) * 255f);
            int o = (y * radius + x) * 4;
            // PixelFormatRGBA8888 在小端内存顺序是 A、B、G、R；这里只关心 Alpha
            pixels[o] = cut;
            pixels[o + 1] = 255;
            pixels[o + 2] = 255;
            pixels[o + 3] = 255;
        }

        bool updated;
        fixed (byte* p = pixels)
            updated = SdlTextures.SDL_UpdateTexture(texture, null, p, radius * 4);
        if (!updated)
        {
            SdlTextures.SDL_DestroyTexture(texture);
            return false;
        }

        SdlTextures.SDL_SetTextureBlendMode(texture, _cornerMaskBlendMode);
        SdlTextures.SDL_SetTextureScaleMode(texture, SdlTextures.ScaleModeLinear);
        _cornerMaskTexture = texture;
        _cornerMaskRadius = radius;
        return true;
    }

    private static void AddCornerQuad(Span<Vertex> vertices, Span<int> indices, int corner,
        float x0, float y0, float x1, float y1, bool flipU, bool flipV, bool mirrorX, bool mirrorY)
    {
        float tx0 = mirrorX ? 1f : 0f, tx1 = mirrorX ? 0f : 1f;
        float ty0 = mirrorY ? 1f : 0f, ty1 = mirrorY ? 0f : 1f;
        if (flipU) (tx0, tx1) = (1f - tx0, 1f - tx1);
        if (flipV) (ty0, ty1) = (1f - ty0, 1f - ty1);

        int v = corner * 4;
        vertices[v + 0] = new Vertex { X = x0, Y = y0, R = 1f, G = 1f, B = 1f, A = 1f, U = tx0, V = ty0 };
        vertices[v + 1] = new Vertex { X = x1, Y = y0, R = 1f, G = 1f, B = 1f, A = 1f, U = tx1, V = ty0 };
        vertices[v + 2] = new Vertex { X = x1, Y = y1, R = 1f, G = 1f, B = 1f, A = 1f, U = tx1, V = ty1 };
        vertices[v + 3] = new Vertex { X = x0, Y = y1, R = 1f, G = 1f, B = 1f, A = 1f, U = tx0, V = ty1 };

        int idx = corner * 6;
        indices[idx + 0] = v;
        indices[idx + 1] = v + 1;
        indices[idx + 2] = v + 2;
        indices[idx + 3] = v;
        indices[idx + 4] = v + 2;
        indices[idx + 5] = v + 3;
    }

    private void ApplyClip(Rect? clip)
    {
        if (clip is not { } c || c.W <= 0f || c.H <= 0f)
        {
            SdlTextures.SDL_SetRenderClipRect(_renderer, null);
            return;
        }

        int x0 = (int)MathF.Floor(c.X);
        int y0 = (int)MathF.Floor(c.Y);
        int x1 = (int)MathF.Ceiling(c.Right);
        int y1 = (int)MathF.Ceiling(c.Bottom);
        var r = new SdlTextures.Rect
        {
            X = x0, Y = y0,
            W = Math.Max(0, x1 - x0),
            H = Math.Max(0, y1 - y0),
        };
        SdlTextures.SDL_SetRenderClipRect(_renderer, &r);
    }

    private static unsafe void SetNum(uint props, string name, long value)
    {
        int n = System.Text.Encoding.UTF8.GetByteCount(name);
        byte* buf = stackalloc byte[n + 1];
        fixed (char* src = name) System.Text.Encoding.UTF8.GetBytes(src, name.Length, buf, n);
        buf[n] = 0;
        SdlTextures.SDL_SetNumberProperty(props, buf, value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_cornerMaskTexture != 0)
        {
            SdlTextures.SDL_DestroyTexture(_cornerMaskTexture);
            _cornerMaskTexture = 0;
        }
    }
}
