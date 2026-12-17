using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Native.Sdl;

namespace Spica.Platform;

internal abstract unsafe class LinuxWindowChrome : IWindowChrome
{
    private const float ResizeBand = 6f;

    protected readonly nint SdlWindow;
    protected bool SessionActive;
    private readonly Action _afterApply;
    private bool _wasDown;

    protected LinuxWindowChrome(nint sdlWindow, Action afterApply)
    {
        SdlWindow = sdlWindow;
        _afterApply = afterApply;
    }

    public static IWindowChrome Create(nint sdlWindow, Action afterApply)
    {
        if (Environment.GetEnvironmentVariable("SPICA_CHROME_NATIVE") == "0")
            return NullWindowChrome.Instance;

        byte* driver = Sdl.SDL_GetCurrentVideoDriver();
        string name = driver == null ? "" : Marshal.PtrToStringUTF8((nint)driver) ?? "";

        IWindowChrome? chrome = name switch
        {
            "x11" => X11WindowChrome.TryCreate(sdlWindow, afterApply),
            "wayland" => WaylandWindowChrome.TryCreate(sdlWindow, afterApply),
            _ => null,
        };
        return chrome ?? NullWindowChrome.Instance;
    }

    public WindowChromeCapabilities Caps => new()
    {
        SupportsOverlayContent = true,
        HasServerSideDecorations = true,
    };

    public WindowChromeOptions Options { get; private set; } = WindowChromeOptions.Default;

    public bool IsMaximized => (Sdl.SDL_GetWindowFlags(SdlWindow) & Sdl.WindowMaximized) != 0;

    public float TitleBarHeight => 0f;

    public Rect SystemButtonRegion => default;

    public void Apply(in WindowChromeOptions options)
    {
        Sdl.SDL_SetWindowBordered(SdlWindow, options.TitleBar != TitleBarStyle.Overlay);
        Options = options;
        _afterApply();
    }

    public void BeginFrame()
    {
        float x, y;
        bool down = (Sdl.SDL_GetMouseState(&x, &y) & Sdl.ButtonLeftMask) != 0;
        bool pressed = down && !_wasDown;
        _wasDown = down;
        if (!down) SessionActive = false;
        if (!pressed || SessionActive || Options.TitleBar != TitleBarStyle.Overlay) return;

        // 无边框窗口没有 WM 缩放边框，按下时按边缘发起缩放
        int w, h;
        Sdl.SDL_GetWindowSize(SdlWindow, &w, &h);
        int direction = EdgeDirection(x, y, w, h);
        if (direction >= 0) MoveResize(direction);
    }

    public void AddCaptionRegion(in Rect r) { }
    public void AddInteractiveRegion(in Rect r) { }

    public void BeginDrag(float x, float y) => MoveResize(8);

    public void ToggleMaximize()
    {
        if ((Sdl.SDL_GetWindowFlags(SdlWindow) & Sdl.WindowMaximized) != 0) Sdl.SDL_RestoreWindow(SdlWindow);
        else Sdl.SDL_MaximizeWindow(SdlWindow);
    }

    public void Minimize() => Sdl.SDL_MinimizeWindow(SdlWindow);

    public void Close()
    {
        Sdl.Event ev = default;
        ev.Type = (uint)Sdl.EventQuit;
        Sdl.SDL_PushEvent(&ev);
    }

    protected abstract void MoveResize(int direction);

    protected static int EdgeDirection(float x, float y, int w, int h)
    {
        bool left = x < ResizeBand, right = x >= w - ResizeBand;
        bool top = y < ResizeBand, bottom = y >= h - ResizeBand;

        if (left && top) return 0;
        if (top && right) return 2;
        if (right && bottom) return 4;
        if (bottom && left) return 6;
        if (top) return 1;
        if (right) return 3;
        if (bottom) return 5;
        if (left) return 7;
        return -1;
    }
}
