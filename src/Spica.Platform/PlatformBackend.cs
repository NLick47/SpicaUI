using System;
using System.Runtime.CompilerServices;
using System.Text;
using Spica.Native.Sdl;
using Spica.Runtime;

[assembly: InternalsVisibleTo("Spica.Hosting")]

namespace Spica.Platform;

// 平台差异集中在这里：窗口坐标/DPI、输入坐标、IME 区域、修饰键、系统外观和窗口外观实现。
// Window 和 PlatformServices 只依赖这个抽象，不再自己判断操作系统。
internal abstract class PlatformBackend
{
    public abstract string Name { get; }

    public virtual bool UsesPixelWindowCoordinates => false;

    public virtual bool PrimaryModifierIsGui => false;

    public virtual float CreateWindowScale(bool lowDpi) => 1f;

    public virtual float PointerScale(float dpiScale, bool lowDpi) => 1f;

    public virtual float ImeAreaScale(float dpiScale, bool lowDpi) => 1f;

    public virtual float MinimumSizeScale(float dpiScale, bool lowDpi) => 1f;

    public virtual bool ReduceMotion => false;

    public virtual void ConfigureHints()
    {
        // 关窗语义统一由 Window.OnCloseRequested / ShouldClose 决定。SDL 默认在关闭最后一个可见窗口时
        // 追加 SDL_EVENT_QUIT；多窗口下事件可能被附属窗口抽走，QUIT 会先把所有窗口标记为关闭，
        // 导致主窗口的关闭拦截还没来得及处理就退出。这里关闭自动退出，只保留显式关闭请求。
        SetSdlHint("SDL_QUIT_ON_LAST_WINDOW_CLOSE", "0");
    }

    // 窗口创建后的平台级行为修正：把 WindowOptions 的平台无关语义落实到原生窗口。
    public virtual void ConfigureWindow(nint sdlWindow, in WindowOptions options) { }

    public virtual void Activate(nint sdlWindow)
    {
        Sdl.SDL_ShowWindow(sdlWindow);
        Sdl.SDL_RestoreWindow(sdlWindow);
        Sdl.SDL_RaiseWindow(sdlWindow);
    }

    public virtual ITrayIcon? CreateTray(TrayIconOptions options) => null;

    // 应用被系统重新激活（macOS 点击 Dock 图标）时回调；其他平台没有对应行为。
    public virtual void SetReopenHandler(Action? handler) { }

    // 运行时设置应用图标（PNG 字节）；系统依赖打包资源的平台可以保持空实现。
    public virtual void SetApplicationIcon(ReadOnlySpan<byte> png) { }

    // 整窗鼠标穿透。返回 false 时 Window 退回 SDL_SetWindowShape 的通用实现。
    public virtual bool SetClickThrough(nint sdlWindow, bool enabled) => false;

    // 某些平台的 SDL 会在事件泵里自行改写穿透状态，需要在每帧泵事件后重申。
    public virtual void ReapplyClickThrough(nint sdlWindow) { }

    public virtual nint NativeWindowHandle(nint sdlWindow) => 0;

    public abstract IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight);

    protected static unsafe void SetSdlHint(string name, string value)
    {
        byte[] n = Encoding.UTF8.GetBytes(name + "\0");
        byte[] v = Encoding.UTF8.GetBytes(value + "\0");
        fixed (byte* np = n)
        fixed (byte* vp = v)
        {
            Sdl.SDL_SetHint(np, vp);
        }
    }
}

internal static class PlatformBackends
{
    public static readonly PlatformBackend Current =
        OperatingSystem.IsWindows() ? new WindowsPlatformBackend()
        : OperatingSystem.IsMacOS() ? new MacPlatformBackend()
        : OperatingSystem.IsLinux() ? new LinuxPlatformBackend()
        : new NullPlatformBackend();
}

internal sealed class NullPlatformBackend : PlatformBackend
{
    public override string Name => "none";

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => NullWindowChrome.Instance;
}
