using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Native.Sdl;

namespace Spica.Platform;

// Windows 的覆盖标题栏用无边框窗口 + 子类化 WndProc 实现：
// 标题栏区域返回 HTCAPTION（系统负责拖动、双击最大化、贴边分屏），
// 边缘返回缩放命中，登记过类型的系统按钮返回 HTMIN/HTMAX/HTCLOSE（Win11 贴靠布局靠 HTMAXBUTTON 触发）。
internal sealed unsafe class WindowsWindowChrome : IWindowChrome, IDisposable
{
    private const float ResizeBand = 6f;

    private const uint WmNcMouseMove = 0x00A0;
    private const uint WmSize = 0x0005;
    private const int WmNcLButtonDown = 0x00A1;
    private const uint WmNcLButtonUp = 0x00A2;
    private const uint WmNcMouseLeave = 0x02A2;
    private const uint WmNcHitTest = 0x0084;
    private const uint WmCaptureChanged = 0x0215;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmCancelMode = 0x001F;
    private const uint WmClose = 0x0010;

    private const uint TmeLeave = 0x0002;
    private const uint TmeNonClient = 0x0010;

    private const int HtClient = 1;
    private const int HtCaption = 2;
    private const int HtMinButton = 8;
    private const int HtMaxButton = 9;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;
    private const int HtClose = 20;

    private const int GwlpWndProc = -4;

    private const int DwmWindowCornerPreference = 33;
    private const int DwmCornerDefault = 0;
    private const int DwmCornerDoNotRound = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrackMouseEventData
    {
        public uint Size;
        public uint Flags;
        public nint HwndTrack;
        public uint HoverTime;
    }

    private readonly struct SystemButton
    {
        public readonly CaptionButtonKind Kind;
        public readonly Rect Rect;

        public SystemButton(CaptionButtonKind kind, in Rect rect)
        {
            Kind = kind;
            Rect = rect;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SetCapture(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool TrackMouseEvent(TrackMouseEventData* track);

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(nint hwnd, WinPoint* point);

    [DllImport("user32.dll")]
    private static extern nint GetWindowLongPtrW(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint newLong);

    [DllImport("user32.dll")]
    private static extern nint CallWindowProcW(nint prevWndProc, nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hwnd, WinRect* rect);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(nint hwnd, nint hRgn, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseW, int ellipseH);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, int* value, int size);

    private static readonly ConcurrentDictionary<nint, WindowsWindowChrome> Active = new();

    private readonly nint _sdlWindow;
    private readonly nint _hwnd;
    private readonly Action _afterApply;
    private readonly Func<float> _getDpiScale;
    private readonly Func<int> _getLogicalWidth;
    private readonly Func<int> _getLogicalHeight;
    private readonly bool _transparent;

    private List<Rect> _captionRegions = new(4);
    private List<Rect> _nextCaptionRegions = new(4);
    private List<Rect> _interactiveRegions = new(4);
    private List<Rect> _nextInteractiveRegions = new(4);
    private List<SystemButton> _systemButtons = new(3);
    private List<SystemButton> _nextSystemButtons = new(3);

    private nint _originalWndProc;
    private bool _subclassed;
    private bool _disposed;
    private CaptionButtonKind _pressedButton;
    private CaptionButtonKind _hoverButton;
    private bool _ncTracked;
    private bool _regionActive;
    private bool _updatingRegion;
    private int _regionWidth;
    private int _regionHeight;
    private int _regionRadius;

    private WindowsWindowChrome(nint sdlWindow, nint hwnd, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
    {
        _sdlWindow = sdlWindow;
        _hwnd = hwnd;
        _afterApply = afterApply;
        _getDpiScale = getDpiScale;
        _getLogicalWidth = getLogicalWidth;
        _getLogicalHeight = getLogicalHeight;
        _transparent = (Sdl.SDL_GetWindowFlags(sdlWindow) & Sdl.WindowTransparent) != 0;
    }

    public static IWindowChrome? TryCreate(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
    {
        uint props = Sdl.SDL_GetWindowProperties(sdlWindow);
        if (props == 0) return null;

        // 属性表归窗口所有，只读不销毁
        nint hwnd = Sdl.SDL_GetPointerProperty(props, "SDL.window.win32.hwnd", 0);
        if (hwnd == 0) return null;

        return new WindowsWindowChrome(sdlWindow, hwnd, afterApply, getDpiScale, getLogicalWidth, getLogicalHeight);
    }

    private static bool Windows11 => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public WindowChromeCapabilities Caps => new()
    {
        SupportsTransparentTitleBar = true,
        SupportsOverlayContent = true,
        SupportsCornerRadius = true,
        SupportsSnapLayout = Windows11,
        HasServerSideDecorations = true,
    };

    public WindowChromeOptions Options { get; private set; } = WindowChromeOptions.Default;

    public bool IsMaximized => _hwnd != 0 && IsZoomed(_hwnd);

    public float TitleBarHeight => 0f;

    // 覆盖模式下系统按钮由应用用 CaptionButton 自绘
    public Rect SystemButtonRegion => default;

    public void Apply(in WindowChromeOptions options)
    {
        Options = options;
        if (_pressedButton != CaptionButtonKind.None)
        {
            _pressedButton = CaptionButtonKind.None;
            ReleaseCapture();
        }
        _hoverButton = CaptionButtonKind.None;
        _ncTracked = false;

        bool overlay = options.TitleBar != TitleBarStyle.Native;

        if (overlay)
        {
            Sdl.SDL_SetWindowBordered(_sdlWindow, false);
            InstallSubclass();
            if (options.CornerRadius > 0f)
            {
                // 圆角由应用/主机在透明窗口上按像素遮罩抗锯齿；不透明窗口退回系统区域裁剪。
                SetCornerPreference(DwmCornerDoNotRound);
                ClearRoundedRegion();
                if (!_transparent)
                {
                    _regionWidth = 0;
                    _regionHeight = 0;
                    _regionRadius = 0;
                    UpdateRoundedRegion();
                }
            }
            else
            {
                ClearRoundedRegion();
                SetCornerPreference(DwmCornerDefault);
            }
        }
        else
        {
            ClearRoundedRegion();
            UninstallSubclass();
            Sdl.SDL_SetWindowBordered(_sdlWindow, true);
            SetCornerPreference(DwmCornerDefault);
            ClearRegions();
        }

        _afterApply();
    }

    public void BeginFrame()
    {
        if (Options.TitleBar != TitleBarStyle.Native && Options.CornerRadius > 0f)
            UpdateRoundedRegion();

        // 命中测试可能发生在帧事件处理阶段，用的必须是上一帧画完的区域
        Swap(ref _captionRegions, ref _nextCaptionRegions);
        Swap(ref _interactiveRegions, ref _nextInteractiveRegions);
        Swap(ref _systemButtons, ref _nextSystemButtons);
    }

    private static void Swap<T>(ref List<T> active, ref List<T> next)
    {
        var scratch = active;
        active = next;
        next = scratch;
        next.Clear();
    }

    private void ClearRegions()
    {
        _captionRegions.Clear();
        _nextCaptionRegions.Clear();
        _interactiveRegions.Clear();
        _nextInteractiveRegions.Clear();
        _systemButtons.Clear();
        _nextSystemButtons.Clear();
    }

    public void AddCaptionRegion(in Rect r)
    {
        if (Options.TitleBar != TitleBarStyle.Native) _nextCaptionRegions.Add(r);
    }

    public void AddInteractiveRegion(in Rect r)
    {
        if (Options.TitleBar != TitleBarStyle.Native) _nextInteractiveRegions.Add(r);
    }

    public void AddSystemButtonRegion(CaptionButtonKind kind, in Rect r)
    {
        if (Options.TitleBar != TitleBarStyle.Native && kind != CaptionButtonKind.None)
            _nextSystemButtons.Add(new SystemButton(kind, r));
    }

    public void BeginDrag(float x, float y)
    {
        _ = x;
        _ = y;
        ReleaseCapture();
        SendMessageW(_hwnd, (uint)WmNcLButtonDown, HtCaption, 0);
    }

    public void ToggleMaximize()
    {
        if ((Sdl.SDL_GetWindowFlags(_sdlWindow) & Sdl.WindowMaximized) != 0)
            Sdl.SDL_RestoreWindow(_sdlWindow);
        else
            Sdl.SDL_MaximizeWindow(_sdlWindow);
    }

    public void Minimize() => Sdl.SDL_MinimizeWindow(_sdlWindow);

    public void Close() => PostMessageW(_hwnd, WmClose, 0, 0);

    private static nint WindowProcPointer =>
        (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&WindowProc;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (!Active.TryGetValue(hwnd, out var chrome))
            return DefWindowProcW(hwnd, msg, wParam, lParam);

        if (chrome.Options.TitleBar != TitleBarStyle.Native)
        {
            if (msg == WmNcHitTest) return chrome.HitTest(lParam);
            if (msg == WmNcLButtonDown && chrome.HandleNcButtonDown((int)wParam)) return 0;
            if (msg == WmNcLButtonUp && chrome.HandleButtonUp(lParam, nonClient: true)) return 0;
            if (msg == WmLButtonUp && chrome.HandleButtonUp(lParam, nonClient: false)) return 0;
            if (msg == WmCaptureChanged || msg == WmCancelMode) chrome._pressedButton = CaptionButtonKind.None;
            // 非客户区拿不到 SDL 的鼠标移动事件，进入/离开系统按钮时补一条给界面
            if (msg == WmNcMouseMove) chrome.UpdateNonClientHover(lParam);
            else if (msg == WmNcMouseLeave) chrome.ClearNonClientHover();
        }

        nint result = CallWindowProcW(chrome._originalWndProc, hwnd, msg, wParam, lParam);
        if (msg == WmSize) chrome.UpdateRoundedRegion();
        return result;
    }

    private bool TryGetClientPoint(nint lParam, out int px, out int py)
    {
        WinPoint pt;
        pt.X = (short)(lParam & 0xFFFF);
        pt.Y = (short)((lParam >> 16) & 0xFFFF);
        bool ok = ScreenToClient(_hwnd, &pt);
        px = pt.X;
        py = pt.Y;
        return ok;
    }

    private bool TryGetLogicalPoint(nint lParam, out float x, out float y)
    {
        x = y = 0f;
        if (!TryGetClientPoint(lParam, out int px, out int py)) return false;
        // Windows 的窗口坐标是物理像素，界面区域是逻辑坐标
        float scale = _getDpiScale();
        if (scale <= 0f) scale = 1f;
        x = px / scale;
        y = py / scale;
        return true;
    }

    private void UpdateNonClientHover(nint lParam)
    {
        if (!_ncTracked)
        {
            var track = new TrackMouseEventData
            {
                Size = (uint)sizeof(TrackMouseEventData),
                Flags = TmeLeave | TmeNonClient,
                HwndTrack = _hwnd,
            };
            _ncTracked = TrackMouseEvent(&track);
        }

        CaptionButtonKind kind = SystemButtonAtScreen(lParam);
        if (kind == _hoverButton) return;
        _hoverButton = kind;
        if (TryGetClientPoint(lParam, out int px, out int py)) ForwardMouse(px, py);
    }

    private void ClearNonClientHover()
    {
        _ncTracked = false;
        if (_hoverButton == CaptionButtonKind.None) return;
        _hoverButton = CaptionButtonKind.None;
        // 移出窗口时把鼠标放到按钮区域外，清掉 hover
        ForwardMouse(-1, -1);
    }

    private static void ForwardMouse(int x, int y)
    {
        Sdl.Event ev = default;
        ev.Type = (uint)Sdl.EventMouseMotion;
        ev.X = x;
        ev.Y = y;
        Sdl.SDL_PushEvent(&ev);
    }

    private void InstallSubclass()
    {
        if (_subclassed) return;
        nint hook = WindowProcPointer;
        nint current = GetWindowLongPtrW(_hwnd, GwlpWndProc);
        if (current == 0 || current == hook) return;
        if (SetWindowLongPtrW(_hwnd, GwlpWndProc, hook) == 0) return;
        _originalWndProc = current;
        _subclassed = true;
        Active[_hwnd] = this;
    }

    private void UninstallSubclass()
    {
        if (!_subclassed) return;
        if (_originalWndProc != 0)
            SetWindowLongPtrW(_hwnd, GwlpWndProc, _originalWndProc);
        _subclassed = false;
        Active.TryRemove(_hwnd, out _);
    }

    private int HitTest(nint lParam)
    {
        if (!TryGetLogicalPoint(lParam, out float x, out float y)) return HtClient;

        for (int i = 0; i < _systemButtons.Count; i++)
        {
            if (!_systemButtons[i].Rect.Contains(x, y)) continue;
            return HitFromKind(_systemButtons[i].Kind);
        }

        for (int i = 0; i < _interactiveRegions.Count; i++)
            if (_interactiveRegions[i].Contains(x, y)) return HtClient;

        if (!IsZoomed(_hwnd))
        {
            int direction = EdgeDirection(x, y, _getLogicalWidth(), _getLogicalHeight());
            if (direction >= 0) return ResizeHit(direction);
        }

        for (int i = 0; i < _captionRegions.Count; i++)
            if (_captionRegions[i].Contains(x, y)) return HtCaption;

        return HtClient;
    }

    private static int HitFromKind(CaptionButtonKind kind) => kind switch
    {
        CaptionButtonKind.Minimize => HtMinButton,
        CaptionButtonKind.Maximize => HtMaxButton,
        CaptionButtonKind.Close => HtClose,
        _ => HtClient,
    };

    private static CaptionButtonKind KindFromHit(int hitTest) => hitTest switch
    {
        HtMinButton => CaptionButtonKind.Minimize,
        HtMaxButton => CaptionButtonKind.Maximize,
        HtClose => CaptionButtonKind.Close,
        _ => CaptionButtonKind.None,
    };

    private CaptionButtonKind SystemButtonAtScreen(nint lParam)
    {
        if (!TryGetLogicalPoint(lParam, out float x, out float y)) return CaptionButtonKind.None;
        return SystemButtonAt(x, y);
    }

    private CaptionButtonKind SystemButtonAtClient(nint lParam)
    {
        int px = (short)(lParam & 0xFFFF);
        int py = (short)((lParam >> 16) & 0xFFFF);
        float scale = _getDpiScale();
        if (scale <= 0f) scale = 1f;
        return SystemButtonAt(px / scale, py / scale);
    }

    private CaptionButtonKind SystemButtonAt(float x, float y)
    {
        for (int i = 0; i < _systemButtons.Count; i++)
            if (_systemButtons[i].Rect.Contains(x, y)) return _systemButtons[i].Kind;
        return CaptionButtonKind.None;
    }

    private bool HandleNcButtonDown(int hitTest)
    {
        CaptionButtonKind kind = KindFromHit(hitTest);
        if (kind == CaptionButtonKind.None) return false;
        _pressedButton = kind;
        SetCapture(_hwnd);
        return true;
    }

    private bool HandleButtonUp(nint lParam, bool nonClient)
    {
        if (_pressedButton == CaptionButtonKind.None) return false;
        CaptionButtonKind pressed = _pressedButton;
        _pressedButton = CaptionButtonKind.None;
        ReleaseCapture();
        // 系统按钮在 NC 命中下先收到 WM_NCLBUTTONDOWN；SetCapture 后抬起可能以
        // 客户区 WM_LBUTTONUP 或 WM_NCLBUTTONUP 到达，两种坐标都要能判定落点。
        CaptionButtonKind at = nonClient ? SystemButtonAtScreen(lParam) : SystemButtonAtClient(lParam);
        if (at != pressed) return true;
        switch (pressed)
        {
            case CaptionButtonKind.Minimize: Minimize(); break;
            case CaptionButtonKind.Maximize: ToggleMaximize(); break;
            case CaptionButtonKind.Close: Close(); break;
        }
        return true;
    }

    private static int ResizeHit(int direction) => direction switch
    {
        0 => HtTopLeft,
        1 => HtTop,
        2 => HtTopRight,
        3 => HtRight,
        4 => HtBottomRight,
        5 => HtBottom,
        6 => HtBottomLeft,
        _ => HtLeft,
    };

    private static int EdgeDirection(float x, float y, int w, int h)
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

    private void SetCornerPreference(int preference)
    {
        if (!Windows11) return;
        try
        {
            int value = preference;
            DwmSetWindowAttribute(_hwnd, DwmWindowCornerPreference, &value, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private void UpdateRoundedRegion()
    {
        if (_disposed || _updatingRegion || _transparent) return;
        if (Options.TitleBar == TitleBarStyle.Native || Options.CornerRadius <= 0f)
        {
            ClearRoundedRegion();
            return;
        }

        WinRect rect;
        if (!GetClientRect(_hwnd, &rect)) return;
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return;

        float scale = _getDpiScale();
        if (scale <= 0f) scale = 1f;
        int radius = Math.Max(1, (int)MathF.Round(Options.CornerRadius * scale));
        int maxRadius = Math.Min(width, height) / 2;
        if (radius > maxRadius) radius = maxRadius;
        if (_regionActive && width == _regionWidth && height == _regionHeight && radius == _regionRadius)
            return;

        _updatingRegion = true;
        try
        {
            nint region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
            if (region == 0) return;
            if (SetWindowRgn(_hwnd, region, true) == 0)
            {
                DeleteObject(region);
                return;
            }
            _regionActive = true;
            _regionWidth = width;
            _regionHeight = height;
            _regionRadius = radius;
        }
        finally
        {
            _updatingRegion = false;
        }
    }

    private void ClearRoundedRegion()
    {
        if (!_regionActive) return;
        _regionActive = false;
        _regionWidth = 0;
        _regionHeight = 0;
        _regionRadius = 0;
        if (_hwnd != 0) SetWindowRgn(_hwnd, 0, true);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_pressedButton != CaptionButtonKind.None)
        {
            _pressedButton = CaptionButtonKind.None;
            ReleaseCapture();
        }
        ClearRoundedRegion();
        UninstallSubclass();
        ClearRegions();
    }
}
