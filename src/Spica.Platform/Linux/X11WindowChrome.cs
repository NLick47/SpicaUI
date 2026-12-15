using System;
using System.Runtime.InteropServices;
using Spica.Runtime;
using Spica.Native.Sdl;

namespace Spica.Platform;

internal sealed unsafe class X11WindowChrome : LinuxWindowChrome
{
    private const string X11 = "libX11.so.6";

    private const int ClientMessage = 33;
    private const long SubstructureRedirectMask = 1 << 20;
    private const long SubstructureNotifyMask = 1 << 19;

    // XEvent 联合体是 192 字节，结构体必须补齐
    [StructLayout(LayoutKind.Sequential)]
    private struct XClientMessageEvent
    {
        public int Type;
        public nint Serial;
        public int SendEvent;
        public nint Display;
        public nint Window;
        public nint MessageType;
        public int Format;
        public nint Data0;
        public nint Data1;
        public nint Data2;
        public nint Data3;
        public nint Data4;
        private nint _pad0, _pad1, _pad2, _pad3, _pad4, _pad5, _pad6, _pad7, _pad8, _pad9, _pad10, _pad11;
    }

    [DllImport(X11)]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);

    [DllImport(X11)]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport(X11)]
    private static extern int XSendEvent(nint display, nint window, int propagate, long eventMask,
        XClientMessageEvent* eventSend);

    [DllImport(X11)]
    private static extern int XFlush(nint display);

    private readonly nint _display;
    private readonly nint _xWindow;
    private readonly nint _moveResizeAtom;

    private X11WindowChrome(nint sdlWindow, nint display, nint xWindow, Action afterApply)
        : base(sdlWindow, afterApply)
    {
        _display = display;
        _xWindow = xWindow;
        _moveResizeAtom = XInternAtom(display, "_NET_WM_MOVERESIZE", 0);
    }

    public static IWindowChrome? TryCreate(nint sdlWindow, Action afterApply)
    {
        uint props = Sdl.SDL_GetWindowProperties(sdlWindow);
        if (props == 0) return null;

        nint display = Sdl.SDL_GetPointerProperty(props, "SDL.window.x11.display", 0);
        nint xWindow = (nint)Sdl.SDL_GetNumberProperty(props, "SDL.window.x11.window", 0);
        return display == 0 || xWindow == 0 ? null : new X11WindowChrome(sdlWindow, display, xWindow, afterApply);
    }

    protected override void MoveResize(int direction)
    {
        float gx, gy;
        Sdl.SDL_GetGlobalMouseState(&gx, &gy);

        var ev = new XClientMessageEvent
        {
            Type = ClientMessage,
            Window = _xWindow,
            MessageType = _moveResizeAtom,
            Format = 32,
            Data0 = (nint)(long)gx,
            Data1 = (nint)(long)gy,
            Data2 = direction,
            Data3 = 1,
            Data4 = 1,
        };
        XSendEvent(_display, XDefaultRootWindow(_display), 0,
            SubstructureRedirectMask | SubstructureNotifyMask, &ev);
        XFlush(_display);
        SessionActive = true;
    }
}
