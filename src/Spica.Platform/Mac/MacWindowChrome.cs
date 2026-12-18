using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Native.Sdl;

namespace Spica.Platform;

internal sealed class MacWindowChrome : IWindowChrome
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    private const ulong StyleFullSizeContentView = 1u << 15;
    private const ulong StyleNonactivatingPanel = 1u << 7;

    private const ulong TitleVisible = 0;
    private const ulong TitleHidden = 1;

    private const ulong EventLeftMouseDown = 1;

    private const float SystemTitleBarHeight = 28f;

    private const float SystemButtonWidth = 72f;

    [StructLayout(LayoutKind.Sequential)]
    private struct NSPoint
    {
        public double X;
        public double Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NSRect
    {
        public double X;
        public double Y;
        public double W;
        public double H;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NSSize
    {
        public double W;
        public double H;
    }

    [DllImport(ObjC)]
    private static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC)]
    private static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Msg(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoid(nint self, nint sel, nint arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoid0(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidBool(nint self, nint sel, [MarshalAs(UnmanagedType.I1)] bool arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidUlong(nint self, nint sel, ulong arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidDouble(nint self, nint sel, double arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidPoint(nint self, nint sel, NSPoint arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidSize(nint self, nint sel, NSSize arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern ulong MsgUlong(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool MsgBool(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool MsgBoolSel(nint self, nint sel, nint arg);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern NSPoint MsgPoint(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern NSRect MsgRectArm(nint self, nint sel);

    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")]
    private static extern NSRect MsgRectStret(nint self, nint sel);

    // NSRect 是 32 字节结构体：x86_64 返回结构体必须走 objc_msgSend_stret，arm64 仍用 objc_msgSend。
    private static NSRect MsgRect(nint self, nint sel)
        => RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? MsgRectStret(self, sel)
            : MsgRectArm(self, sel);

    private static readonly nint NSEventClass = objc_getClass("NSEvent");

    private static readonly nint SelSharedApplication = Sel("sharedApplication");
    private static readonly nint SelCurrentEvent = Sel("currentEvent");
    private static readonly nint SelType = Sel("type");
    private static readonly nint SelMouseLocation = Sel("mouseLocation");
    private static readonly nint SelPressedMouseButtons = Sel("pressedMouseButtons");
    private static readonly nint SelStyleMask = Sel("styleMask");
    private static readonly nint SelSetStyleMask = Sel("setStyleMask:");
    private static readonly nint SelSetTitlebarAppearsTransparent = Sel("setTitlebarAppearsTransparent:");
    private static readonly nint SelSetTitleVisibility = Sel("setTitleVisibility:");
    private static readonly nint SelPerformWindowDragWithEvent = Sel("performWindowDragWithEvent:");
    private static readonly nint SelZoom = Sel("zoom:");
    private static readonly nint SelIsZoomed = Sel("isZoomed");
    private static readonly nint SelMiniaturize = Sel("miniaturize:");
    private static readonly nint SelPerformClose = Sel("performClose:");
    private static readonly nint SelFrame = Sel("frame");
    private static readonly nint SelSetFrameOrigin = Sel("setFrameOrigin:");
    private static readonly nint SelSetContentSize = Sel("setContentSize:");
    private static readonly nint SelRespondsToSelector = Sel("respondsToSelector:");
    private static readonly nint SelSetIgnoresMouseEvents = Sel("setIgnoresMouseEvents:");
    private static readonly nint SelSetPreventsActivation = Sel("_setPreventsActivation:");
    private static readonly nint SelSetCornerRadius = Sel("_setCornerRadius:");
    private static readonly nint SelInvalidateShadow = Sel("invalidateShadow");
    private static readonly nint SelSetOpaque = Sel("setOpaque:");
    private static readonly nint SelSetBackgroundColor = Sel("setBackgroundColor:");
    private static readonly nint ClearColor = Msg(objc_getClass("NSColor"), Sel("clearColor"));

    private static nint Sel(string name) => sel_registerName(name);

    private readonly nint _window;
    private readonly nint _app;
    private readonly Action _afterApply;
    private readonly bool _canSetCornerRadius;

    private bool _manualDrag;
    private double _dragMouseX;
    private double _dragMouseY;
    private double _dragOriginX;
    private double _dragOriginY;

    private MacWindowChrome(nint window, nint app, Action afterApply)
    {
        _window = window;
        _app = app;
        _afterApply = afterApply;
        // 窗口圆角只有私有接口，系统更新后可能失效：先探测再调用，不支持就保持系统默认
        _canSetCornerRadius = MsgBoolSel(window, SelRespondsToSelector, SelSetCornerRadius);
    }

    public static IWindowChrome? TryCreate(nint sdlWindow, Action afterApply)
    {
        nint nsWindow = NsWindowOf(sdlWindow);
        if (nsWindow == 0) return null;

        nint app = Msg(objc_getClass("NSApplication"), SelSharedApplication);
        return app == 0 ? null : new MacWindowChrome(nsWindow, app, afterApply);
    }

    internal static bool TryMakeKeyAndOrderFront(nint sdlWindow)
    {
        nint nsWindow = NsWindowOf(sdlWindow);
        if (nsWindow == 0) return false;
        MacObjC.MsgVoid(nsWindow, MacObjC.Sel("makeKeyAndOrderFront:"), 0);
        return true;
    }

    // 整窗鼠标穿透。SDL_SetWindowShape 的形状会把内容一起遮掉，macOS 上用 NSWindow 自己的开关。
    internal static bool TrySetIgnoresMouseEvents(nint sdlWindow, bool ignores)
    {
        nint nsWindow = NsWindowOf(sdlWindow);
        if (nsWindow == 0) return false;
        MsgVoidBool(nsWindow, SelSetIgnoresMouseEvents, ignores);
        return true;
    }

    // 控制窗口被点击时是否激活整个应用。公开的 nonactivatingPanel 样式位只对
    // 创建时就是 NSPanel 的窗口生效，SDL 建的是普通 NSWindow，因此通过 AppKit 的
    // 私有开关同步窗口服务标签；选择子缺失时退回样式位。
    internal static bool TrySetPreventsActivation(nint sdlWindow, bool prevents)
    {
        nint nsWindow = NsWindowOf(sdlWindow);
        if (nsWindow == 0) return false;
        if (MsgBoolSel(nsWindow, SelRespondsToSelector, SelSetPreventsActivation))
        {
            MsgVoidBool(nsWindow, SelSetPreventsActivation, prevents);
            return true;
        }
        ulong mask = MsgUlong(nsWindow, SelStyleMask);
        mask = prevents ? mask | StyleNonactivatingPanel : mask & ~StyleNonactivatingPanel;
        MsgVoidUlong(nsWindow, SelSetStyleMask, mask);
        return true;
    }

    private static nint NsWindowOf(nint sdlWindow)
    {
        uint props = Sdl.SDL_GetWindowProperties(sdlWindow);
        if (props == 0) return 0;

        // 属性表归窗口所有，只读不销毁
        return Sdl.SDL_GetPointerProperty(props, "SDL.window.cocoa.window", 0);
    }

    public WindowChromeCapabilities Caps => new()
    {
        SupportsTransparentTitleBar = true,
        SupportsSystemButtons = true,
        SupportsOverlayContent = true,
        SupportsCornerRadius = _canSetCornerRadius,
        HasServerSideDecorations = true,
    };

    public WindowChromeOptions Options { get; private set; } = WindowChromeOptions.Default;

    public bool IsMaximized => _window != 0 && MsgBool(_window, SelIsZoomed);

    public float TitleBarHeight
        => Options.TitleBar == TitleBarStyle.Overlay ? 0f : SystemTitleBarHeight;

    public Rect SystemButtonRegion => Options.TitleBar == TitleBarStyle.Overlay
        ? new Rect(0f, 0f, SystemButtonWidth, SystemTitleBarHeight)
        : default;

    public void Apply(in WindowChromeOptions options)
    {
        // 已经是覆盖式标题栏时再套一遍（例如退出全屏后 SDL 把 styleMask 重置了），
        // 要保住当前外框：setStyleMask 会保持内容区高度不变而把外框缩掉一个标题栏
        bool keepFrame = Options.TitleBar == TitleBarStyle.Overlay
            && options.TitleBar == TitleBarStyle.Overlay;
        NSRect frame = keepFrame ? MsgRect(_window, SelFrame) : default;

        ApplyStyle(options);

        if (keepFrame)
        {
            NSRect current = MsgRect(_window, SelFrame);
            if (current.X != frame.X || current.Y != frame.Y || current.W != frame.W || current.H != frame.H)
            {
                MsgVoidSize(_window, SelSetContentSize, new NSSize { W = frame.W, H = frame.H });
                MsgVoidPoint(_window, SelSetFrameOrigin, new NSPoint { X = frame.X, Y = frame.Y });
            }
        }

        _afterApply();
    }

    private void ApplyStyle(in WindowChromeOptions options)
    {
        bool overlay = options.TitleBar == TitleBarStyle.Overlay;
        bool transparent = options.TitleBar != TitleBarStyle.Native;

        // 红绿灯没有公开隐藏接口，KeepSystemButtons 在 macOS 上恒为真
        ulong mask = MsgUlong(_window, SelStyleMask);
        mask = overlay ? mask | StyleFullSizeContentView : mask & ~StyleFullSizeContentView;
        MsgVoidUlong(_window, SelSetStyleMask, mask);
        MsgVoidBool(_window, SelSetTitlebarAppearsTransparent, transparent);
        MsgVoidUlong(_window, SelSetTitleVisibility, transparent ? TitleHidden : TitleVisible);
        // 透明标题栏下系统会在窗口顶边多画一条高光，比四边的阴影描边亮一倍；
        // 窗口改成非不透明、底色全透明后这条线就不画了，顶边和其余三边一样只剩阴影描边。
        if (transparent)
        {
            MsgVoidBool(_window, SelSetOpaque, false);
            MsgVoid(_window, SelSetBackgroundColor, ClearColor);
        }

        Options = options;
        // 改完 styleMask 再设圆角，否则会被系统重置回默认
        if (options.CornerRadius > 0f && _canSetCornerRadius)
        {
            MsgVoidDouble(_window, SelSetCornerRadius, options.CornerRadius);
            MsgVoid0(_window, SelInvalidateShadow);
        }
    }

    public void BeginFrame()
    {
        if (!_manualDrag) return;

        if ((MsgUlong(NSEventClass, SelPressedMouseButtons) & 1u) == 0)
        {
            _manualDrag = false;
            return;
        }

        NSPoint mouse = MsgPoint(NSEventClass, SelMouseLocation);
        MsgVoidPoint(_window, SelSetFrameOrigin, new NSPoint
        {
            X = _dragOriginX + mouse.X - _dragMouseX,
            Y = _dragOriginY + mouse.Y - _dragMouseY,
        });
    }

    public void AddCaptionRegion(in Rect r) { }
    public void AddInteractiveRegion(in Rect r) { }

    public void BeginDrag(float x, float y)
    {
        _manualDrag = false;

        // 取 NSApp 缓存的最后一个 NSEvent，类型不对就退化成手动拖动
        nint ev = Msg(_app, SelCurrentEvent);
        if (ev != 0 && MsgUlong(ev, SelType) == EventLeftMouseDown)
        {
            MsgVoid(_window, SelPerformWindowDragWithEvent, ev);
            return;
        }

        NSPoint mouse = MsgPoint(NSEventClass, SelMouseLocation);
        NSRect frame = MsgRect(_window, SelFrame);
        _dragMouseX = mouse.X;
        _dragMouseY = mouse.Y;
        _dragOriginX = frame.X;
        _dragOriginY = frame.Y;
        _manualDrag = true;
    }

    public void ToggleMaximize() => MsgVoid(_window, SelZoom, 0);

    public void Minimize() => MsgVoid(_window, SelMiniaturize, 0);

    public void Close() => MsgVoid(_window, SelPerformClose, 0);
}
