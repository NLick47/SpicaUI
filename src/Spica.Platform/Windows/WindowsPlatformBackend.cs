using System;
using System.Runtime.InteropServices;
using Spica.Native.Sdl;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed unsafe class WindowsPlatformBackend : PlatformBackend
{
    private const uint SpiGetClientAreaAnimation = 0x1042;
    private const int SwShowNormal = 1;
    private const int SwRestore = 9;

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExLayered = 0x00080000L;
    private const uint LwaAlpha = 0x00000002;

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(uint action, uint param, int* value, uint winIni);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtrW(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(nint hwnd, uint colorKey, byte alpha, uint flags);

    public override string Name => "windows";

    public override bool UsesPixelWindowCoordinates => true;

    public override float CreateWindowScale(bool lowDpi)
    {
        if (lowDpi) return 1f;
        uint display = Sdl.SDL_GetPrimaryDisplay();
        float scale = display != 0 ? Sdl.SDL_GetDisplayContentScale(display) : 0f;
        return scale > 0f ? scale : 1f;
    }

    public override float PointerScale(float dpiScale, bool lowDpi)
        => !lowDpi && dpiScale > 0f ? 1f / dpiScale : 1f;

    public override float ImeAreaScale(float dpiScale, bool lowDpi)
        => !lowDpi ? dpiScale : 1f;

    public override float MinimumSizeScale(float dpiScale, bool lowDpi)
        => !lowDpi ? dpiScale : 1f;

    public override bool ReduceMotion
    {
        get
        {
            int animations = 1;
            return SystemParametersInfoW(SpiGetClientAreaAnimation, 0, &animations, 0) && animations == 0;
        }
    }

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => WindowsWindowChrome.TryCreate(sdlWindow, afterApply, getDpiScale, getLogicalWidth, getLogicalHeight)
            ?? NullWindowChrome.Instance;

    private static nint HwndOf(nint sdlWindow)
    {
        uint props = Sdl.SDL_GetWindowProperties(sdlWindow);
        return props != 0 ? Sdl.SDL_GetPointerProperty(props, "SDL.window.win32.hwnd", 0) : 0;
    }

    public override void Activate(nint sdlWindow)
    {
        nint hwnd = HwndOf(sdlWindow);
        if (hwnd == 0)
        {
            base.Activate(sdlWindow);
            return;
        }
        // SDL_ShowWindow 只负责显示；最小化过的窗口要 SW_RESTORE，再从托盘点击时抢回前台
        ShowWindow(hwnd, IsIconic(hwnd) ? SwRestore : SwShowNormal);
        SetForegroundWindow(hwnd);
    }

    public override nint NativeWindowHandle(nint sdlWindow) => HwndOf(sdlWindow);

    public override bool SetClickThrough(nint sdlWindow, bool enabled)
    {
        nint hwnd = HwndOf(sdlWindow);
        if (hwnd == 0) return false;
        long style = GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
        // WS_EX_TRANSPARENT 只在分层窗口上让鼠标消息穿透到下层；
        // 透明窗口创建时 SDL 已经加了 WS_EX_LAYERED，这里保持它并用 LWA_ALPHA 不动内容。
        long updated = enabled ? style | WsExTransparent | WsExLayered : style & ~WsExTransparent;
        if (updated == style) return true;
        SetWindowLongPtrW(hwnd, GwlExStyle, (nint)updated);
        if ((updated & WsExLayered) != 0)
            SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha);
        return true;
    }

    public override ITrayIcon? CreateTray(TrayIconOptions options) => WindowsTrayIcon.TryCreate(options);
}
