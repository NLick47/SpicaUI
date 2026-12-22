using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Platform;

public interface IUiWindow : IDisposable
{
    [Obsolete("Host should own an IRenderBackend instead of reading NativeRenderer directly.")]
    nint Renderer { get; }
    int LogicalWidth { get; }
    int LogicalHeight { get; }
    int PixelWidth { get; }
    int PixelHeight { get; }
    float DpiScale { get; }

    float RefreshRate => 60f;

    float DisplayScale => DpiScale;
    double Now { get; }
    bool ShouldClose { get; set; }

    /// <summary>窗口当前是否可见。隐藏后宿主停止绘制主窗口，但继续处理事件和更新应用状态。</summary>
    bool Visible { get; set; }

    /// <summary>窗口关闭请求（标题栏关闭按钮、Alt+F4 等）。返回 true 表示由应用接管，窗口不关闭。</summary>
    Func<bool>? OnCloseRequested { get; set; }

    /// <summary>显示窗口并尝试激活到前台（托盘恢复窗口用）。</summary>
    void Activate() { }

    /// <summary>平台原生顶层窗口句柄（Windows 上是 HWND）；没有时返回 0。</summary>
    nint NativeWindowHandle => 0;

    IWindowChrome Chrome => NullWindowChrome.Instance;

    void PumpEvents(InputSnapshot input);

    /// <summary>
    /// 阻塞等待事件直到超时；返回是否取到真实事件。取到的事件留在窗口里，由下一次 PumpEvents 处理。
    /// 离屏/测试实现可以只等待并返回 false。
    /// </summary>
    bool WaitEvents(int timeoutMs)
    {
        Delay(timeoutMs);
        return false;
    }

    /// <summary>从任意线程打断 WaitEvents（例如后台任务完成请求出帧）。</summary>
    void Wake()
    {
    }

    /// <summary>
    /// 是否有已被分发到本窗口、但还没在 PumpEvents 里处理的事件（典型情况：别的窗口抽队列时把目标为本窗口的事件排进了待处理队列）。
    /// 宿主据此保证不会把这类事件漏在睡眠里。
    /// </summary>
    bool HasPendingEvents => false;

    void SyncTextInput(in InputSnapshot input, bool anyFocused);
    void Delay(int ms);

    /// <summary>高精度等待（纳秒级）；用于按显示器刷新节拍排帧。离屏/测试实现可退化为毫秒等待。</summary>
    void DelayPrecise(double seconds)
    {
        if (seconds <= 0.0) return;
        double ms = Math.Ceiling(seconds * 1000.0);
        Delay(ms >= int.MaxValue ? int.MaxValue : (int)ms);
    }

    void SetTitle(string title);

    /// <summary>按逻辑尺寸调整窗口大小；离屏宿主与不支持缩放的平台可保持空实现。</summary>
    void SetLogicalSize(int width, int height) { }
}
