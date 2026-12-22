using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;

using Spica.Runtime;
using Spica.Native.Sdl;
namespace Spica.Platform;

public sealed unsafe class Window : IUiWindow
{
    // 事件队列全局共享：每帧第一个 PumpEvents 抽干全部事件，再按 windowID 分发
    private static readonly List<Window> Windows = new();

    private readonly PlatformBackend _backend = PlatformBackends.Current;
    private nint _window;
    private nint _renderer;
    private ulong _freq;
    private ulong _startCounter;
    private bool _textInputActive;
    private readonly bool _lowDpi;
    private readonly int _minWidth;
    private readonly int _minHeight;
    private int _appliedMinW;
    private int _appliedMinH;
    private bool _disposed;
    private uint _id;
    private InputSnapshot? _input;
    private Sdl.Event[] _pending = new Sdl.Event[32];
    private string?[] _pendingText = new string?[32];
    private int _pendingCount;
    private Func<int, int, WindowHit>? _hitTest;
    private GCHandle _hitTestHandle;
    private bool _clickThrough;
    private bool _clickThroughNative;
    private bool _hasWaitedEvent;
    private Sdl.Event _waitedEvent;

    public nint Renderer => _renderer;
    public int LogicalWidth { get; private set; }
    public int LogicalHeight { get; private set; }
    public int PixelWidth { get; private set; }
    public int PixelHeight { get; private set; }
    public float DpiScale { get; private set; } = 1f;

    public float RefreshRate { get; private set; } = 60f;

    public float DisplayScale { get; private set; } = 1f;
    public bool ShouldClose { get; set; }

    public IWindowChrome Chrome { get; }

    public double Now => (double)(Sdl.SDL_GetPerformanceCounter() - _startCounter) / _freq;

    public nint NativeWindowHandle => _disposed || _window == 0 ? 0 : _backend.NativeWindowHandle(_window);

    public int X
    {
        get { int x, y; Sdl.SDL_GetWindowPosition(_window, &x, &y); return x; }
    }

    public int Y
    {
        get { int x, y; Sdl.SDL_GetWindowPosition(_window, &x, &y); return y; }
    }

    /// <summary>Whether the pointer is over the window. Polled: the system does not send enter and leave to every window.</summary>
    public bool PointerInside => TryGetPointer(out _, out _);

    /// <summary>
    /// 轮询全局鼠标并换算成窗口逻辑坐标（左上角为原点）。
    /// 返回指针是否落在窗口范围内；即使窗口开了鼠标穿透也能用。
    /// </summary>
    public bool TryGetPointer(out float x, out float y)
    {
        x = y = 0f;
        if (_disposed || _window == 0) return false;
        float gx, gy;
        Sdl.SDL_GetGlobalMouseState(&gx, &gy);
        int wx, wy;
        Sdl.SDL_GetWindowPosition(_window, &wx, &wy);
        float scale = _backend.PointerScale(DpiScale, _lowDpi);
        x = (gx - wx) * scale;
        y = (gy - wy) * scale;
        return x >= 0f && x < LogicalWidth && y >= 0f && y < LogicalHeight;
    }

    /// <summary>窗口位置/全局鼠标坐标与逻辑坐标之间的倍率（Windows 高 DPI 下大于 1）。</summary>
    public float CoordinateScale
    {
        get
        {
            float scale = _backend.PointerScale(DpiScale, _lowDpi);
            return scale > 0f ? 1f / scale : 1f;
        }
    }

    public Window(string title, int width, int height, int minWidth = 0, int minHeight = 0)
        : this(new WindowOptions
        {
            Title = title,
            Width = width,
            Height = height,
            MinWidth = minWidth,
            MinHeight = minHeight,
        })
    {
    }

    public Window(WindowOptions options)
    {
        _backend.ConfigureHints();
        Sdl.AcquireVideo();

        // 让 macOS 直接分配 2x drawable，先画 1x 再放大会模糊
        // SPICA_LOWDPI=1 仅用于对比诊断
        _lowDpi = Environment.GetEnvironmentVariable("SPICA_LOWDPI") is not null;
        ulong flags = (options.Resizable ? Sdl.WindowResizable : 0ul)
            | (_lowDpi ? 0ul : Sdl.WindowHighPixelDensity);
        if (options.Borderless) flags |= Sdl.WindowBorderless;
        if (options.Transparent) flags |= Sdl.WindowTransparent;
        if (options.AlwaysOnTop) flags |= Sdl.WindowAlwaysOnTop;
        if (options.Utility) flags |= Sdl.WindowUtility;
        if (options.Hidden) flags |= Sdl.WindowHidden;
        if (!options.Focusable) flags |= Sdl.WindowNotFocusable;

        // Windows 的 SDL 窗口尺寸是物理像素：按显示器缩放把逻辑尺寸换成物理尺寸创建
        float initialScale = _backend.CreateWindowScale(_lowDpi);
        int createW = _backend.UsesPixelWindowCoordinates
            ? Math.Max(1, (int)MathF.Round(options.Width * initialScale))
            : options.Width;
        int createH = _backend.UsesPixelWindowCoordinates
            ? Math.Max(1, (int)MathF.Round(options.Height * initialScale))
            : options.Height;

        IWindowChrome? chrome = null;
        try
        {
            byte* titlePtr = Utf8(options.Title);
            try { _window = Sdl.SDL_CreateWindow(titlePtr, createW, createH, flags); }
            finally { Marshal.FreeHGlobal((nint)titlePtr); }
            if (_window == 0) throw new InvalidOperationException("SDL_CreateWindow failed");
            _minWidth = Math.Max(0, options.MinWidth);
            _minHeight = Math.Max(0, options.MinHeight);
            if (options.X is { } x && options.Y is { } y) Sdl.SDL_SetWindowPosition(_window, x, y);

            _renderer = Sdl.SDL_CreateRenderer(_window, null);
            if (_renderer == 0) throw new InvalidOperationException("SDL_CreateRenderer failed");

            chrome = _backend.CreateChrome(_window, RefreshSize,
                () => DpiScale, () => LogicalWidth, () => LogicalHeight);
            Chrome = chrome;
            _backend.ConfigureWindow(_window, options);

            _freq = Sdl.SDL_GetPerformanceFrequency();
            _startCounter = Sdl.SDL_GetPerformanceCounter();
            _id = Sdl.SDL_GetWindowID(_window);
            Windows.Add(this);

            RefreshSize();
            if (options.MinWidth > 0 || options.MinHeight > 0)
                Sdl.SDL_SetWindowMinimumSize(_window, Math.Max(1, options.MinWidth), Math.Max(1, options.MinHeight));
            ApplyMinimumSize();
            RefreshRate = QueryRefreshRate();
        }
        catch
        {
            Windows.Remove(this);
            if (chrome is IDisposable disposable) disposable.Dispose();
            if (_renderer != 0) { Sdl.SDL_DestroyRenderer(_renderer); _renderer = 0; }
            if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
            Sdl.ReleaseVideo();
            throw;
        }
    }

    private float QueryRefreshRate()
    {
        uint display = Sdl.SDL_GetDisplayForWindow(_window);
        var mode = display != 0 ? Sdl.SDL_GetCurrentDisplayMode(display) : null;
        float hz = mode != null ? mode->RefreshRate : 0f;
        return hz is >= 24f and <= 480f ? hz : 60f;
    }

    private void RefreshSize()
    {
        int lw, lh, pw, ph;
        Sdl.SDL_GetWindowSize(_window, &lw, &lh);
        Sdl.SDL_GetWindowSizeInPixels(_window, &pw, &ph);

        // 尺寸可能是 0，保持上一帧，否则 DpiScale 为 0 图集失效
        if (lw <= 0 || lh <= 0) return;
        if (pw <= 0 || ph <= 0) { pw = lw; ph = lh; }

        float displayScale = Sdl.SDL_GetWindowDisplayScale(_window);
        DisplayScale = displayScale > 0f ? displayScale : 1f;

        if (_backend.UsesPixelWindowCoordinates && !_lowDpi)
        {
            // Windows 上 SDL 的窗口坐标是物理像素，按系统缩放折成 96dpi 逻辑坐标，
            // 这样 125%/150% 下界面尺寸和 macOS 的点坐标一致。
            LogicalWidth = Math.Max(1, (int)MathF.Round(pw / DisplayScale));
            LogicalHeight = Math.Max(1, (int)MathF.Round(ph / DisplayScale));
            PixelWidth = pw;
            PixelHeight = ph;
            DpiScale = (float)pw / LogicalWidth;
            ApplyMinimumSize();
        }
        else
        {
            LogicalWidth = lw;
            LogicalHeight = lh;
            PixelWidth = pw;
            PixelHeight = ph;
            DpiScale = (float)pw / lw;
        }

        Sdl.SDL_SetRenderLogicalPresentation(_renderer, LogicalWidth, LogicalHeight,
            Sdl.LogicalPresentationLetterbox);
    }

    private void ApplyMinimumSize()
    {
        if (_minWidth <= 0 && _minHeight <= 0) return;
        float scale = _backend.MinimumSizeScale(DpiScale, _lowDpi);
        int w = _minWidth > 0 ? Math.Max(1, (int)MathF.Round(_minWidth * scale)) : 1;
        int h = _minHeight > 0 ? Math.Max(1, (int)MathF.Round(_minHeight * scale)) : 1;
        if (w == _appliedMinW && h == _appliedMinH) return;
        _appliedMinW = w;
        _appliedMinH = h;
        Sdl.SDL_SetWindowMinimumSize(_window, w, h);
    }

    public void SetTitle(string title)
    {
        byte* p = Utf8(title);
        try { Sdl.SDL_SetWindowTitle(_window, p); }
        finally { Marshal.FreeHGlobal((nint)p); }
    }


    public void SetPosition(int x, int y) => Sdl.SDL_SetWindowPosition(_window, x, y);

    /// <summary>按逻辑尺寸调整窗口大小；Windows 的 SDL 窗口坐标是物理像素，需要按显示缩放换算。</summary>
    public void SetLogicalSize(int width, int height)
    {
        if (_disposed || _window == 0) return;
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == LogicalWidth && height == LogicalHeight) return;
        if (_backend.UsesPixelWindowCoordinates && !_lowDpi)
        {
            float scale = DisplayScale > 0f ? DisplayScale : 1f;
            width = Math.Max(1, (int)MathF.Round(width * scale));
            height = Math.Max(1, (int)MathF.Round(height * scale));
        }
        Sdl.SDL_SetWindowSize(_window, width, height);
        RefreshSize();
    }

    /// <summary>Desktop area of the window's display without the menu bar and dock, in screen coordinates.</summary>
    public Rect UsableBounds
    {
        get
        {
            var r = new Sdl.Rect();
            uint display = Sdl.SDL_GetDisplayForWindow(_window);
            if (display == 0 || !Sdl.SDL_GetDisplayUsableBounds(display, &r)) return default;
            return new Rect(r.X, r.Y, r.W, r.H);
        }
    }

    public bool Visible
    {
        get => (Sdl.SDL_GetWindowFlags(_window) & Sdl.WindowHidden) == 0;
        set
        {
            if (_disposed || _window == 0) return;
            if (value) Sdl.SDL_ShowWindow(_window);
            else Sdl.SDL_HideWindow(_window);
        }
    }

    public Func<bool>? OnCloseRequested { get; set; }

    public void Activate()
    {
        if (_disposed || _window == 0) return;
        Sdl.SDL_ShowWindow(_window);
        _backend.Activate(_window);
    }

    public void SetAlwaysOnTop(bool onTop) => Sdl.SDL_SetWindowAlwaysOnTop(_window, onTop);

    // 系统在分发事件时回调：只读窗口里存的状态，不分配
    public void SetHitTest(Func<int, int, WindowHit>? test)
    {
        if (_disposed || _window == 0) return;
        if (test is null)
        {
            _hitTest = null;
            if (_hitTestHandle.IsAllocated) _hitTestHandle.Free();
            Sdl.SDL_SetWindowHitTest(_window, (delegate* unmanaged[Cdecl]<nint, nint, nint, int>)null, 0);
            return;
        }
        _hitTest = test;
        if (!_hitTestHandle.IsAllocated) _hitTestHandle = GCHandle.Alloc(this);
        Sdl.SDL_SetWindowHitTest(_window, &HitTestHook, GCHandle.ToIntPtr(_hitTestHandle));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int HitTestHook(nint window, nint area, nint data)
    {
        var target = (Window)GCHandle.FromIntPtr(data).Target!;
        return target.HitTestAt(area);
    }

    private int HitTestAt(nint area)
    {
        if (_hitTest is null) return 0;
        // SDL 把系统命中测试的原始坐标直接传进来（Windows 上是物理像素），
        // 回调约定和界面绘制一样使用逻辑坐标。
        float scale = _backend.PointerScale(DpiScale, _lowDpi);
        int x = (int)MathF.Round(*(int*)area * scale);
        int y = (int)MathF.Round(*((int*)area + 1) * scale);
        return _hitTest(x, y) == WindowHit.Draggable ? 1 : 0;
    }

    public void SetClickThrough(bool enabled)
    {
        if (enabled && !_clickThrough && _input is { } input)
        {
            // 进入穿透后窗口不再接收鼠标事件，清掉按住的按钮避免状态卡住
            input.LeftDown = false;
            input.MiddleDown = false;
            input.RightDown = false;
        }
        _clickThrough = enabled;
        if (_disposed || _window == 0) return;
        if (_backend.SetClickThrough(_window, enabled))
        {
            _clickThroughNative = true;
            return;
        }

        // 其他平台退回窗口形状：全透明的形状不接收点击（要求创建时带透明标志）
        if (!enabled)
        {
            Sdl.SDL_SetWindowShape(_window, 0);
            return;
        }
        nint shape = Sdl.SDL_CreateSurface(LogicalWidth, LogicalHeight, Sdl.PixelFormatRGBA8888);
        if (shape == 0) return;
        Sdl.SDL_ClearSurface(shape, 0f, 0f, 0f, 0f);
        Sdl.SDL_SetWindowShape(_window, shape);
        Sdl.SDL_DestroySurface(shape);
    }

    public void Delay(int ms) => Sdl.SDL_Delay((uint)ms);

    public void DelayPrecise(double seconds)
    {
        if (_disposed || seconds <= 0.0) return;
        double ns = seconds * 1_000_000_000.0;
        if (ns >= ulong.MaxValue) ns = ulong.MaxValue;
        Sdl.SDL_DelayPrecise((ulong)ns);
    }

    public bool HasPendingEvents => _pendingCount > 0;

    // 等事件而不是按帧轮询：有输入立刻醒，空闲时不占 CPU。事件先存着，等 PumpEvents 在帧首统一分发。
    public bool WaitEvents(int timeoutMs)
    {
        if (_disposed) return false;
        if (_hasWaitedEvent) return true;
        if (timeoutMs < 0) timeoutMs = 0;
        Sdl.Event ev;
        if (!Sdl.SDL_WaitEventTimeout(&ev, timeoutMs)) return false;
        // 仅用于打断等待的 user event 与 SDL 内部哨兵都不算输入，也不留给 PumpEvents
        if (ev.Type == Sdl.EventUser || ev.Type == Sdl.EventPollSentinel) return false;
        _waitedEvent = ev;
        _hasWaitedEvent = true;
        return true;
    }

    // SDL_PushEvent 线程安全：后台线程用它叫醒睡在 WaitEvents 里的主循环
    public void Wake()
    {
        if (_disposed) return;
        Sdl.Event ev = default;
        ev.Type = Sdl.EventUser;
        Sdl.SDL_PushEvent(&ev);
    }

    public void PumpEvents(InputSnapshot input)
    {
        _input = input;
        if (_hasWaitedEvent)
        {
            _hasWaitedEvent = false;
            var first = _waitedEvent;
            if (first.Type != Sdl.EventUser && first.Type != Sdl.EventPollSentinel)
                Dispatch(&first);
        }
        Sdl.Event ev;
        while (Sdl.SDL_PollEvent(&ev))
        {
            if (ev.Type == Sdl.EventUser || ev.Type == Sdl.EventPollSentinel) continue;
            Dispatch(&ev);
        }

        // 别的窗口抽干队列时已经把自己的事件攒在这里：现在才写进快照，否则会被本帧的 BeginFrame 清掉
        fixed (Sdl.Event* pending = _pending)
        {
            for (int i = 0; i < _pendingCount; i++)
            {
                Handle(&pending[i], _pendingText[i]);
                _pendingText[i] = null;
            }
        }
        _pendingCount = 0;

        // SDL 的 macOS 透明窗口会在每次鼠标移动时按窗口形状重写 ignoresMouseEvents，
        // 把外部设置的整窗穿透冲回 false；这里在事件泵之后重申框架记录的穿透状态
        if (_clickThrough && _clickThroughNative && !_disposed && _window != 0)
            _backend.ReapplyClickThrough(_window);
    }

    private static void Dispatch(Sdl.Event* ev)
    {
        if (ev->Type == Sdl.EventQuit)
        {
            for (int i = 0; i < Windows.Count; i++) Windows[i].ShouldClose = true;
            return;
        }
        for (int i = 0; i < Windows.Count; i++)
        {
            if (Windows[i]._id != ev->WindowId) continue;
            // 关闭请求必须立刻落到目标窗口：事件队列是全局的，任何窗口的 PumpEvents 都可能抽到它。
            // 若先入队等目标窗口下次 PumpEvents，宿主的循环条件可能先读到别处设置的 ShouldClose 而退出。
            if (ev->Type == (uint)Sdl.EventWindowCloseRequested)
                Windows[i].RequestClose();
            else
                Windows[i].Enqueue(ev);
            return;
        }
    }

    // OnCloseRequested 返回 true 表示接管关闭（如隐藏到托盘），否则标记该窗口应关闭。
    private void RequestClose()
    {
        if (OnCloseRequested is { } onClose && onClose())
        {
            ShouldClose = false;
            return;
        }
        ShouldClose = true;
    }

    private void Enqueue(Sdl.Event* ev)
    {
        if (_pendingCount == _pending.Length)
        {
            int size = _pending.Length * 2;
            Array.Resize(ref _pending, size);
            Array.Resize(ref _pendingText, size);
        }
        // SDL 的文本事件指针只在下一次 PollEvent 前有效：入队时就把文本拷出来，
        // 多窗口排队后再读指针会拿到被覆盖的内容，输入框里就成了乱码
        string? text = null;
        if (ev->Type is Sdl.EventTextInput or Sdl.EventTextEditing && ev->Text != 0)
            text = Marshal.PtrToStringUTF8(ev->Text) ?? "";
        _pending[_pendingCount] = *ev;
        _pendingText[_pendingCount] = text;
        _pendingCount++;
    }

    // 按下 / 抬起事件自带的窗口坐标在多窗口下不可靠（实测抬起会按别的窗口换算），
    // 用全局鼠标位置减窗口位置自己算
    private void LocalPointer(out float x, out float y)
    {
        float gx, gy;
        Sdl.SDL_GetGlobalMouseState(&gx, &gy);
        int wx, wy;
        Sdl.SDL_GetWindowPosition(_window, &wx, &wy);
        x = gx - wx;
        y = gy - wy;
    }

    private void Handle(Sdl.Event* ev, string? text)
    {
        var input = _input;
        if (input is null) return;

        // 穿透状态下即便 SDL 事件队列里还有切到穿透前排队的鼠标事件，也不能再消费
        if (_clickThrough)
        {
            int type = (int)ev->Type;
            if (type is Sdl.EventMouseMotion or Sdl.EventMouseButtonDown or Sdl.EventMouseButtonUp or Sdl.EventMouseWheel)
                return;
        }

        // Windows 的事件坐标是物理像素，界面用的是逻辑坐标
        float coordScale = _backend.PointerScale(DpiScale, _lowDpi);
        switch ((int)ev->Type)
        {
            case Sdl.EventWindowFocusLost:
                // 失焦后收不到释放，不清掉会一直卡住捕获和修饰键
                if (input.LeftDown) { input.LeftDown = false; input.LeftReleased = true; }
                if (input.MiddleDown) { input.MiddleDown = false; input.MiddleReleased = true; }
                input.RightDown = false;
                input.FocusLost = true;
                ApplyModifiers(input, KeyModifiers.None);
                break;

            case Sdl.EventWindowResized:
            case Sdl.EventWindowPixelSizeChanged:
            case Sdl.EventWindowDisplayScaleChanged:
            case Sdl.EventWindowDisplayChanged:
                RefreshSize();
                break;

            case Sdl.EventWindowLeaveFullscreen:
                // SDL 退出全屏时会重写窗口样式，把覆盖式标题栏冲掉，这里重新应用一次
                Chrome.Apply(Chrome.Options);
                break;

            case Sdl.EventMouseMotion:
                input.MouseX = ev->X * coordScale;
                input.MouseY = ev->Y * coordScale;
                input.Push(InputEvent.PointerMove(input.MouseX, input.MouseY, input.Modifiers));
                break;

            case Sdl.EventMouseButtonDown:
            {
                LocalPointer(out float px, out float py);
                float mx = px * coordScale, my = py * coordScale;
                input.MouseX = mx;
                input.MouseY = my;
                var button = MapButton(ev->Button);
                input.Push(InputEvent.PointerDown(mx, my, button, ev->Clicks, input.Modifiers));
                switch (button)
                {
                    case MouseButton.Left:
                        input.LeftDown = true;
                        input.LeftPressed = true;
                        input.AnyKeyPressed = true;
                        break;
                    case MouseButton.Middle:
                        input.MiddleDown = true;
                        input.MiddlePressed = true;
                        break;
                    case MouseButton.Right:
                        input.RightDown = true;
                        input.RightPressed = true;
                        break;
                }
                break;
            }

            case Sdl.EventMouseButtonUp:
            {
                LocalPointer(out float px, out float py);
                float mx = px * coordScale, my = py * coordScale;
                input.MouseX = mx;
                input.MouseY = my;
                var button = MapButton(ev->Button);
                input.Push(InputEvent.PointerUp(mx, my, button, input.Modifiers));
                switch (button)
                {
                    case MouseButton.Left:
                        input.LeftDown = false;
                        input.LeftReleased = true;
                        break;
                    case MouseButton.Middle:
                        input.MiddleDown = false;
                        input.MiddleReleased = true;
                        break;
                    case MouseButton.Right:
                        input.RightDown = false;
                        break;
                }
                break;
            }

            case Sdl.EventMouseWheel:
            {
                // 一帧多个滚轮事件必须累加，覆盖写会丢增量
                // FLIPPED 时数值已是屏幕方向，再乘 -1 会反
                bool fractional = MathF.Abs(ev->WheelY - MathF.Round(ev->WheelY)) > 0.0001f
                    || MathF.Abs(ev->WheelX - MathF.Round(ev->WheelX)) > 0.0001f;
                // 这么大的增量只可能是连续滚动的点数
                const float TrackpadDeltaThreshold = 4f;
                // 小数和大增量都是连续滚动；横向纯滑时 WheelY 可能正好是 0，两个轴都要看
                // 整数里外接鼠标是滚轮，内置设备交给输入层再判断
                var kind = fractional || MathF.Abs(ev->WheelY) >= TrackpadDeltaThreshold
                    || MathF.Abs(ev->WheelX) >= TrackpadDeltaThreshold ? WheelKind.Trackpad
                    : ev->Data1 != 0 ? WheelKind.Mouse
                    : WheelKind.Unknown;
                // SDL 把点数乘 0.1 当格，定性后乘回来
                const float TrackpadScale = 10f;
                if (WheelTrace.Enabled)
                    WheelTrace.Log($"[event] now={Now:F4} which={ev->Data1} dir={ev->WheelDirection} raw=({ev->WheelX:F3},{ev->WheelY:F3}) kind={kind}");
                input.AddWheel(ev->WheelX, ev->WheelY, kind, TrackpadScale, Now);
                float scale = kind == WheelKind.Trackpad ? TrackpadScale : 1f;
                input.Push(InputEvent.Wheel(input.MouseX, input.MouseY, ev->WheelX * scale, ev->WheelY * scale, input.Modifiers));
                break;
            }

            case Sdl.EventKeyDown:
            {
                // repeat 字段在 37，读 25 会把按键码当成重复标记
                var modifiers = MapModifiers(ev->Keymod);
                ApplyModifiers(input, modifiers);
                var key = MapKeyCode(ev->Scancode);
                input.Push(InputEvent.KeyDown(key, modifiers, ev->KeyRepeat != 0));
                if (ev->KeyRepeat == 0)
                {
                    MapKey(input, ev->Scancode, (modifiers & KeyModifiers.Primary) != 0);
                    input.AnyKeyPressed = true;
                }
                else
                {
                    // 长按只重复编辑与导航键；回车、空格、快捷键这些一次性动作不跟着连发。
                    MapRepeatKey(input, ev->Scancode);
                    input.AnyKeyPressed = true;
                }
                break;
            }

            case Sdl.EventKeyUp:
            {
                var modifiers = MapModifiers(ev->Keymod);
                ApplyModifiers(input, modifiers);
                input.Push(InputEvent.KeyUp(MapKeyCode(ev->Scancode), modifiers));
                break;
            }

            case Sdl.EventTextEditing:
                // TextEditing 的 start 在 32，键事件字段是错的
                if (text is { Length: > 0 }) input.SetPreedit(text, ev->EditStart);
                else input.SetPreedit(default, 0);
                break;

            case Sdl.EventTextInput:
                if (!string.IsNullOrEmpty(text)) input.AppendText(text);
                break;
        }
    }

    private static MouseButton MapButton(byte sdlButton) => sdlButton switch
    {
        Sdl.ButtonLeft => MouseButton.Left,
        Sdl.ButtonMiddle => MouseButton.Middle,
        Sdl.ButtonRight => MouseButton.Right,
        _ => MouseButton.None,
    };

    private static KeyModifiers MapModifiers(ushort keymod)
    {
        var modifiers = KeyModifiers.None;
        if ((keymod & Sdl.KeymodShift) != 0) modifiers |= KeyModifiers.Shift;
        if ((keymod & Sdl.KeymodCtrl) != 0) modifiers |= KeyModifiers.Ctrl;
        if ((keymod & Sdl.KeymodAlt) != 0) modifiers |= KeyModifiers.Alt;
        if ((keymod & Sdl.KeymodGui) != 0) modifiers |= KeyModifiers.Gui;
        if ((keymod & (PlatformBackends.Current.PrimaryModifierIsGui ? Sdl.KeymodGui : Sdl.KeymodCtrl)) != 0)
            modifiers |= KeyModifiers.Primary;
        return modifiers;
    }

    private static void ApplyModifiers(InputSnapshot input, KeyModifiers modifiers)
    {
        input.Modifiers = modifiers;
        input.ShiftDown = (modifiers & KeyModifiers.Shift) != 0;
        input.CtrlDown = (modifiers & KeyModifiers.Ctrl) != 0;
        input.AltDown = (modifiers & KeyModifiers.Alt) != 0;
        input.GuiDown = (modifiers & KeyModifiers.Gui) != 0;
        input.PrimaryDown = (modifiers & KeyModifiers.Primary) != 0;
    }

    private static KeyCode MapKeyCode(int scancode)
    {
        switch (scancode)
        {
            case Sdl.ScancodeEscape: return KeyCode.Escape;
            case Sdl.ScancodeReturn: return KeyCode.Enter;
            case Sdl.ScancodeTab: return KeyCode.Tab;
            case Sdl.ScancodeBackspace: return KeyCode.Backspace;
            case Sdl.ScancodeDelete: return KeyCode.Delete;
            case Sdl.ScancodeLeft: return KeyCode.Left;
            case Sdl.ScancodeRight: return KeyCode.Right;
            case Sdl.ScancodeUp: return KeyCode.Up;
            case Sdl.ScancodeDown: return KeyCode.Down;
            case Sdl.ScancodeHome: return KeyCode.Home;
            case Sdl.ScancodeEnd: return KeyCode.End;
            case Sdl.ScancodePageUp: return KeyCode.PageUp;
            case Sdl.ScancodePageDown: return KeyCode.PageDown;
            case Sdl.ScancodeSpace: return KeyCode.Space;
        }

        if (scancode >= 4 && scancode <= 29) return KeyCode.A + (scancode - 4);
        if (scancode >= 30 && scancode <= 38) return KeyCode.D1 + (scancode - 30);
        if (scancode == 39) return KeyCode.D0;
        if (scancode >= 58 && scancode <= 69) return KeyCode.F1 + (scancode - 58);
        return KeyCode.None;
    }

    private static void MapRepeatKey(InputSnapshot input, int scancode)
    {
        switch (scancode)
        {
            case Sdl.ScancodeBackspace: input.BackspacePressed = true; break;
            case Sdl.ScancodeDelete: input.DeletePressed = true; break;
            case Sdl.ScancodeLeft: input.LeftPressedKey = true; break;
            case Sdl.ScancodeRight: input.RightPressedKey = true; break;
            case Sdl.ScancodeHome: input.HomePressed = true; break;
            case Sdl.ScancodeEnd: input.EndPressed = true; break;
            case Sdl.ScancodeUp: input.UpPressedKey = true; break;
            case Sdl.ScancodeDown: input.DownPressedKey = true; break;
        }
    }

    private static void MapKey(InputSnapshot input, int scancode, bool primary)
    {
        if (primary)
        {
            switch (scancode)
            {
                case Sdl.ScancodeA: input.CtrlAPressed = true; input.SelectAllPressed = true; return;
                case Sdl.ScancodeC: input.CopyPressed = true; return;
                case Sdl.ScancodeV: input.PastePressed = true; return;
                case Sdl.ScancodeX: input.CutPressed = true; return;
                case Sdl.ScancodeZ:
                    if (input.ShiftDown) input.RedoPressed = true;
                    else input.UndoPressed = true;
                    return;
                case Sdl.ScancodeY: input.RedoPressed = true; return;
            }
        }

        switch (scancode)
        {
            case Sdl.ScancodeTab: input.TabPressed = true; break;
            case Sdl.ScancodeReturn: input.EnterPressed = true; break;
            case Sdl.ScancodeEscape: input.EscapePressed = true; break;
            case Sdl.ScancodeBackspace: input.BackspacePressed = true; break;
            case Sdl.ScancodeDelete: input.DeletePressed = true; break;
            case Sdl.ScancodeLeft: input.LeftPressedKey = true; break;
            case Sdl.ScancodeRight: input.RightPressedKey = true; break;
            case Sdl.ScancodeHome: input.HomePressed = true; break;
            case Sdl.ScancodeEnd: input.EndPressed = true; break;
            case Sdl.ScancodeSpace: input.SpacePressed = true; break;
            case Sdl.ScancodeUp: input.UpPressedKey = true; break;
            case Sdl.ScancodeDown: input.DownPressedKey = true; break;
        }
    }

    public void SyncTextInput(in InputSnapshot input, bool anyFocused)
    {
        if (anyFocused && !_textInputActive)
        {
            Sdl.SDL_StartTextInput(_window);
            _textInputActive = true;
            // 上一次组字没收干净时别带进新的输入框
            input.ClearPreedit();
        }
        else if (!anyFocused && _textInputActive)
        {
            Sdl.SDL_StopTextInput(_window);
            _textInputActive = false;
            // 失去焦点时输入法可能不会再发一次空组字，自己把预编辑收掉
            input.ClearPreedit();
        }

        if (_textInputActive && !input.TextInputArea.IsEmpty)
        {
            // Windows 上 IME 候选框坐标按物理像素算
            float areaScale = _backend.ImeAreaScale(DpiScale, _lowDpi);
            var r = new Sdl.Rect
            {
                X = (int)MathF.Round(input.TextInputArea.X * areaScale),
                Y = (int)MathF.Round(input.TextInputArea.Y * areaScale),
                W = (int)MathF.Round(input.TextInputArea.W * areaScale),
                H = (int)MathF.Round(input.TextInputArea.H * areaScale),
            };
            Sdl.SDL_SetTextInputArea(_window, &r, input.TextInputCursor);
        }
    }

    private static byte* Utf8(string s)
    {
        int n = Encoding.UTF8.GetByteCount(s);
        byte* p = (byte*)Marshal.AllocHGlobal(n + 1);
        fixed (char* src = s) Encoding.UTF8.GetBytes(src, s.Length, p, n);
        p[n] = 0;
        return p;
    }

    // renderer 先于 window 销毁；调用方必须先 Dispose GeometryRenderer
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hitTest = null;
        if (_hitTestHandle.IsAllocated) _hitTestHandle.Free();
        Windows.Remove(this);
        if (Chrome is IDisposable disposable) disposable.Dispose();
        if (_renderer != 0) { Sdl.SDL_DestroyRenderer(_renderer); _renderer = 0; }
        if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
        Sdl.ReleaseVideo();
    }
}
