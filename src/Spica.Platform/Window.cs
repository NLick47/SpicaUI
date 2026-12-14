using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Platform;

public sealed unsafe class Window : IUiWindow
{
    private nint _window;
    private nint _renderer;
    private ulong _freq;
    private ulong _startCounter;
    private bool _textInputActive;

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
        // SDL 默认把 macOS 的惯性滚动关掉，触摸板抬手后内容会立刻停住
        if (OperatingSystem.IsMacOS())
        {
            byte* hintName = Utf8("SDL_MAC_SCROLL_MOMENTUM");
            byte* hintValue = Utf8("1");
            Sdl.SDL_SetHint(hintName, hintValue);
            Marshal.FreeHGlobal((nint)hintName);
            Marshal.FreeHGlobal((nint)hintValue);
        }

        if (!Sdl.SDL_Init(Sdl.InitVideo))
            throw new InvalidOperationException("SDL_Init failed");

        // 让 macOS 直接分配 2x drawable，先画 1x 再放大会模糊
        // SPICA_LOWDPI=1 仅用于对比诊断
        bool lowDpi = Environment.GetEnvironmentVariable("SPICA_LOWDPI") is not null;
        uint flags = Sdl.WindowResizable | (lowDpi ? 0u : Sdl.WindowHighPixelDensity);
        byte* titlePtr = Utf8(title);
        _window = Sdl.SDL_CreateWindow(titlePtr, width, height, flags);
        Marshal.FreeHGlobal((nint)titlePtr);
        if (_window == 0) throw new InvalidOperationException("SDL_CreateWindow failed");
        if (minWidth > 0 || minHeight > 0)
            Sdl.SDL_SetWindowMinimumSize(_window, Math.Max(1, minWidth), Math.Max(1, minHeight));

        _renderer = Sdl.SDL_CreateRenderer(_window, null);
        if (_renderer == 0) throw new InvalidOperationException("SDL_CreateRenderer failed");

        Chrome = OperatingSystem.IsMacOS()
            ? MacWindowChrome.TryCreate(_window, RefreshSize) ?? NullWindowChrome.Instance
            : OperatingSystem.IsLinux()
                ? LinuxWindowChrome.Create(_window, RefreshSize)
                : NullWindowChrome.Instance;

        _freq = Sdl.SDL_GetPerformanceFrequency();
        _startCounter = Sdl.SDL_GetPerformanceCounter();

        RefreshSize();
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

        LogicalWidth = lw;
        LogicalHeight = lh;
        PixelWidth = pw;
        PixelHeight = ph;
        DpiScale = (float)pw / lw;

        float displayScale = Sdl.SDL_GetWindowDisplayScale(_window);
        DisplayScale = displayScale > 0f ? displayScale : 1f;

        Sdl.SDL_SetRenderLogicalPresentation(_renderer, LogicalWidth, LogicalHeight,
            Sdl.LogicalPresentationLetterbox);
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
                    input.MouseX = ev.X;
                    input.MouseY = ev.Y;
                    input.Push(InputEvent.PointerMove(ev.X, ev.Y, input.Modifiers));
                    break;

                case Sdl.EventMouseButtonDown:
                {
                    input.MouseX = ev.X;
                    input.MouseY = ev.Y;
                    var button = MapButton(ev.Button);
                    input.Push(InputEvent.PointerDown(ev.X, ev.Y, button, ev.Clicks, input.Modifiers));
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
                    input.MouseX = ev.X;
                    input.MouseY = ev.Y;
                    var button = MapButton(ev.Button);
                    input.Push(InputEvent.PointerUp(ev.X, ev.Y, button, input.Modifiers));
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
        if ((keymod & (OperatingSystem.IsMacOS() ? Sdl.KeymodGui : Sdl.KeymodCtrl)) != 0)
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
        }
        else if (!anyFocused && _textInputActive)
        {
            Sdl.SDL_StopTextInput(_window);
            _textInputActive = false;
        }

        if (_textInputActive && !input.TextInputArea.IsEmpty)
        {
            var r = new Sdl.Rect
            {
                X = (int)input.TextInputArea.X,
                Y = (int)input.TextInputArea.Y,
                W = (int)input.TextInputArea.W,
                H = (int)input.TextInputArea.H,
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
        if (_window != 0) { Sdl.SDL_DestroyWindow(_window); _window = 0; }
        _renderer = 0;
        Sdl.SDL_Quit();
    }
}
