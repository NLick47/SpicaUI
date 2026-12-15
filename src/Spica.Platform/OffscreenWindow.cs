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
    private bool _disposed;

    public nint Renderer => _renderer;
    public int LogicalWidth { get; }
    public int LogicalHeight { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public float DpiScale { get; }

    public float DisplayScale => DpiScale;
    public double Now => _frame / 60.0;
    public bool ShouldClose { get; set; }

    public HeadlessRendering Rendering { get; init; } = HeadlessRendering.Offscreen;

    public OffscreenWindow(string title, int width, int height, int scale = 2)
    {
        if (scale < 1) scale = 1;
        LogicalWidth = Math.Max(1, width);
        LogicalHeight = Math.Max(1, height);
        PixelWidth = LogicalWidth * scale;
        PixelHeight = LogicalHeight * scale;
        DpiScale = scale;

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
