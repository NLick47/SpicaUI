using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;

using Spica.Runtime;
using Spica.Native.Sdl;
namespace Spica.Platform;

public sealed unsafe class Window : IUiWindow
{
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

    public Window(string title, int width, int height, int minWidth = 0, int minHeight = 0)
    {
        _backend.ConfigureHints();

        if (!Sdl.SDL_Init(Sdl.InitVideo))
            throw new InvalidOperationException("SDL_Init failed");

        // 让 macOS 直接分配 2x drawable，先画 1x 再放大会模糊
        // SPICA_LOWDPI=1 仅用于对比诊断
        _lowDpi = Environment.GetEnvironmentVariable("SPICA_LOWDPI") is not null;
        uint flags = Sdl.WindowResizable | (_lowDpi ? 0u : Sdl.WindowHighPixelDensity);

        // Windows 的 SDL 窗口尺寸是物理像素：按显示器缩放把逻辑尺寸换成物理尺寸创建
        float initialScale = _backend.CreateWindowScale(_lowDpi);
        int createW = _backend.UsesPixelWindowCoordinates
            ? Math.Max(1, (int)MathF.Round(width * initialScale))
            : width;
        int createH = _backend.UsesPixelWindowCoordinates
            ? Math.Max(1, (int)MathF.Round(height * initialScale))
            : height;

        byte* titlePtr = Utf8(title);
        _window = Sdl.SDL_CreateWindow(titlePtr, createW, createH, flags);
        Marshal.FreeHGlobal((nint)titlePtr);
        if (_window == 0) throw new InvalidOperationException("SDL_CreateWindow failed");
        _minWidth = Math.Max(0, minWidth);
        _minHeight = Math.Max(0, minHeight);

        _renderer = Sdl.SDL_CreateRenderer(_window, null);
        if (_renderer == 0) throw new InvalidOperationException("SDL_CreateRenderer failed");

        Chrome = _backend.CreateChrome(_window, RefreshSize,
            () => DpiScale, () => LogicalWidth, () => LogicalHeight);

        _freq = Sdl.SDL_GetPerformanceFrequency();
        _startCounter = Sdl.SDL_GetPerformanceCounter();

        RefreshSize();
        ApplyMinimumSize();
        RefreshRate = QueryRefreshRate();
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
        Sdl.SDL_SetWindowTitle(_window, p);
        Marshal.FreeHGlobal((nint)p);
    }


    public void Delay(int ms) => Sdl.SDL_Delay((uint)ms);

    public void PumpEvents(InputSnapshot input)
    {
        // Windows 的事件坐标是物理像素，界面用的是逻辑坐标
        float coordScale = _backend.PointerScale(DpiScale, _lowDpi);
        Sdl.Event ev;
        while (Sdl.SDL_PollEvent(&ev))
        {
            switch ((int)ev.Type)
            {
                case Sdl.EventQuit:
                case Sdl.EventWindowCloseRequested:
                    ShouldClose = true;
                    break;

                case Sdl.EventWindowFocusLost:
                    // 失焦后收不到释放，不清掉会一直卡住捕获和修饰键
                    if (input.LeftDown) { input.LeftDown = false; input.LeftReleased = true; }
                    if (input.MiddleDown) { input.MiddleDown = false; input.MiddleReleased = true; }
                    input.RightDown = false;
                    ApplyModifiers(input, KeyModifiers.None);
                    break;

                case Sdl.EventWindowResized:
                case Sdl.EventWindowPixelSizeChanged:
                case Sdl.EventWindowDisplayScaleChanged:
                case Sdl.EventWindowDisplayChanged:
                    RefreshSize();
                    break;

                case Sdl.EventMouseMotion:
                {
                    float mx = ev.X * coordScale;
                    float my = ev.Y * coordScale;
                    input.MouseX = mx;
                    input.MouseY = my;
                    input.Push(InputEvent.PointerMove(mx, my, input.Modifiers));
                    break;
                }

                case Sdl.EventMouseButtonDown:
                {
                    float mx = ev.X * coordScale;
                    float my = ev.Y * coordScale;
                    input.MouseX = mx;
                    input.MouseY = my;
                    var button = MapButton(ev.Button);
                    input.Push(InputEvent.PointerDown(mx, my, button, ev.Clicks, input.Modifiers));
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
                    float mx = ev.X * coordScale;
                    float my = ev.Y * coordScale;
                    input.MouseX = mx;
                    input.MouseY = my;
                    var button = MapButton(ev.Button);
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
                    bool fractional = MathF.Abs(ev.WheelY - MathF.Round(ev.WheelY)) > 0.0001f;
                    // 这么大的增量只可能是连续滚动的点数
                    const float TrackpadDeltaThreshold = 4f;
                    // 小数和大增量都是连续滚动
                    // 整数里外接鼠标是滚轮，内置设备交给输入层再判断
                    var kind = fractional ? WheelKind.Trackpad
                        : MathF.Abs(ev.WheelY) >= TrackpadDeltaThreshold ? WheelKind.Trackpad
                        : ev.Data1 != 0 ? WheelKind.Mouse
                        : WheelKind.Unknown;
                    // SDL 把点数乘 0.1 当格，定性后乘回来
                    const float TrackpadScale = 10f;
                    if (WheelTrace.Enabled)
                        WheelTrace.Log($"[event] now={Now:F4} which={ev.Data1} dir={ev.WheelDirection} raw=({ev.WheelX:F3},{ev.WheelY:F3}) kind={kind}");
                    input.AddWheel(ev.WheelX, ev.WheelY, kind, TrackpadScale, Now);
                    float scale = kind == WheelKind.Trackpad ? TrackpadScale : 1f;
                    input.Push(InputEvent.Wheel(input.MouseX, input.MouseY, ev.WheelX * scale, ev.WheelY * scale, input.Modifiers));
                    break;
                }

                case Sdl.EventKeyDown:
                {
                    // repeat 字段在 37，读 25 会把按键码当成重复标记
                    var modifiers = MapModifiers(ev.Keymod);
                    ApplyModifiers(input, modifiers);
                    var key = MapKeyCode(ev.Scancode);
                    input.Push(InputEvent.KeyDown(key, modifiers, ev.KeyRepeat != 0));
                    if (ev.KeyRepeat == 0)
                    {
                        MapKey(input, ev.Scancode, (modifiers & KeyModifiers.Primary) != 0);
                        input.AnyKeyPressed = true;
                    }
                    break;
                }

                case Sdl.EventKeyUp:
                {
                    var modifiers = MapModifiers(ev.Keymod);
                    ApplyModifiers(input, modifiers);
                    input.Push(InputEvent.KeyUp(MapKeyCode(ev.Scancode), modifiers));
                    break;
                }

                case Sdl.EventTextEditing:
                    // TextEditing 的 start 在 32，键事件字段是错的
                    SetPreedit(input, ev.Text, ev.EditStart);
                    break;

                case Sdl.EventTextInput:
                    SetText(input, ev.Text);
                    break;
            }
        }
    }

    private static void SetText(InputSnapshot input, nint utf8)
    {
        if (utf8 == 0) return;
        int len = 0;
        while (((byte*)utf8)[len] != 0) len++;
        if (len == 0) return;

        Span<char> buf = stackalloc char[256];
        int written = Encoding.UTF8.GetChars(new ReadOnlySpan<byte>((void*)utf8, len), buf);
        input.AppendText(buf[..written]);
    }

    private static void SetPreedit(InputSnapshot input, nint utf8, int cursor)
    {
        if (utf8 == 0)
        {
            input.SetPreedit(default, 0);
            return;
        }
        int len = 0;
        while (((byte*)utf8)[len] != 0) len++;
        if (len == 0)
        {
            input.SetPreedit(default, 0);
            return;
        }

        Span<char> buf = stackalloc char[256];
        int written = Encoding.UTF8.GetChars(new ReadOnlySpan<byte>((void*)utf8, len), buf);
        input.SetPreedit(buf[..written], cursor < 0 ? 0 : cursor);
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
                case Sdl.ScancodeZ: input.UndoPressed = true; return;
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
            Sdl.SDL_SetTextInputArea(_window, &r, 0);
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
        if (Chrome is IDisposable disposable) disposable.Dispose();
        if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
        _renderer = 0;
        Sdl.SDL_Quit();
    }
}
