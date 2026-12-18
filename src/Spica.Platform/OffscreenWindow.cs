using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;

using Spica.Runtime;
using Spica.Native.Sdl;
namespace Spica.Platform;

public enum HeadlessRendering
{
    Offscreen = 0,
    MeasureOnly = 1,
}

public sealed unsafe class OffscreenWindow : IUiWindow
{
    private nint _window;
    private nint _renderer;
    private nint _target;
    private long _frame;
    private readonly float _logicalScale = 1f;
    private bool _disposed;

    public nint Renderer => _renderer;
    public int LogicalWidth { get; private set; }
    public int LogicalHeight { get; private set; }
    public int PixelWidth { get; private set; }
    public int PixelHeight { get; private set; }
    public float DpiScale { get; private set; }

    public float DisplayScale => DpiScale;
    public double Now => _frame / 60.0;
    public bool ShouldClose { get; set; }

    public bool Visible { get; set; } = true;

    public Func<bool>? OnCloseRequested { get; set; }

    public HeadlessRendering Rendering { get; init; } = HeadlessRendering.Offscreen;

    public OffscreenWindow(string title, int width, int height, int scale = 2)
        : this(title, width, height, (float)scale)
    {
    }

    // 分数缩放（Windows 125%/150% 等）也能离屏复现，不依赖真窗口
    public OffscreenWindow(string title, int width, int height, float scale)
    {
        if (scale < 1f) scale = 1f;
        _logicalScale = scale;
        LogicalWidth = Math.Max(1, width);
        LogicalHeight = Math.Max(1, height);
        PixelWidth = Math.Max(1, (int)MathF.Round(LogicalWidth * scale));
        PixelHeight = Math.Max(1, (int)MathF.Round(LogicalHeight * scale));
        DpiScale = (float)PixelWidth / LogicalWidth;

        Sdl.AcquireVideo();
        try
        {
            byte* titlePtr = Utf8(title);
            try { _window = Sdl.SDL_CreateWindow(titlePtr, LogicalWidth, LogicalHeight, Sdl.WindowHidden); }
            finally { Marshal.FreeHGlobal((nint)titlePtr); }
            if (_window == 0) throw new InvalidOperationException("SDL_CreateWindow failed");

            _renderer = Sdl.SDL_CreateRenderer(_window, null);
            if (_renderer == 0) throw new InvalidOperationException("SDL_CreateRenderer failed");

            _target = Sdl.SDL_CreateTexture(_renderer, Sdl.PixelFormatRGBA8888, Sdl.TextureAccessTarget,
                PixelWidth, PixelHeight);
            if (_target == 0) throw new InvalidOperationException("SDL_CreateTexture(TARGET) failed");

            if (!Sdl.SDL_SetRenderTarget(_renderer, _target))
                throw new InvalidOperationException("SDL_SetRenderTarget failed");

            Sdl.SDL_SetRenderLogicalPresentation(_renderer, LogicalWidth, LogicalHeight,
                Sdl.LogicalPresentationLetterbox);
        }
        catch
        {
            if (_target != 0) { Sdl.SDL_DestroyTexture(_target); _target = 0; }
            if (_renderer != 0) { Sdl.SDL_DestroyRenderer(_renderer); _renderer = 0; }
            if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
            Sdl.ReleaseVideo();
            throw;
        }
    }

    public void PumpEvents(InputSnapshot input) => _frame++;
    public void SyncTextInput(in InputSnapshot input, bool anyFocused) { }
    public void Delay(int ms) { }
    public void SetTitle(string title) { }

    // 离屏窗口的缩放按构造时的倍率重建渲染目标，供正文大小变化等运行时改尺寸的流程使用
    public void SetLogicalSize(int width, int height)
    {
        if (_disposed) return;
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == LogicalWidth && height == LogicalHeight) return;

        int pixelW = Math.Max(1, (int)MathF.Round(width * _logicalScale));
        int pixelH = Math.Max(1, (int)MathF.Round(height * _logicalScale));
        nint target = Sdl.SDL_CreateTexture(_renderer, Sdl.PixelFormatRGBA8888, Sdl.TextureAccessTarget, pixelW, pixelH);
        if (target == 0) return;
        if (!Sdl.SDL_SetRenderTarget(_renderer, target))
        {
            Sdl.SDL_DestroyTexture(target);
            return;
        }
        if (_target != 0) Sdl.SDL_DestroyTexture(_target);
        _target = target;
        LogicalWidth = width;
        LogicalHeight = height;
        PixelWidth = pixelW;
        PixelHeight = pixelH;
        DpiScale = (float)pixelW / width;
        Sdl.SDL_SetRenderLogicalPresentation(_renderer, LogicalWidth, LogicalHeight, Sdl.LogicalPresentationLetterbox);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_renderer != 0 && _target != 0)
            Sdl.SDL_SetRenderTarget(_renderer, 0);

        if (_target != 0) { Sdl.SDL_DestroyTexture(_target); _target = 0; }
        if (_renderer != 0) { Sdl.SDL_DestroyRenderer(_renderer); _renderer = 0; }
        if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
        Sdl.ReleaseVideo();
    }

    private static byte* Utf8(string s)
    {
        int n = Encoding.UTF8.GetByteCount(s);
        byte* p = (byte*)Marshal.AllocHGlobal(n + 1);
        fixed (char* src = s) Encoding.UTF8.GetBytes(src, s.Length, p, n);
        p[n] = 0;
        return p;
    }
}
