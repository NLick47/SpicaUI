using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Spica.Native.Sdl;

internal static unsafe class Sdl
{
    internal const string Lib = "SDL3";

    internal const uint InitVideo = 0x00000020u;

    // SDL_WindowFlags 是 64 位；创建窗口时按 64 位传，不能截成 32 位
    internal const ulong WindowHighPixelDensity = 0x00002000ul;
    internal const ulong WindowResizable = 0x00000020ul;
    internal const ulong WindowHidden = 0x00000008ul;
    internal const ulong WindowBorderless = 0x00000010ul;
    internal const ulong WindowAlwaysOnTop = 0x00010000ul;
    internal const ulong WindowUtility = 0x00020000ul;
    internal const ulong WindowTransparent = 0x40000000ul;
    internal const ulong WindowNotFocusable = 0x80000000ul;

    internal const uint PixelFormatRGBA8888 = 0x16462004u;
    internal const int TextureAccessTarget = 2;

    // SDL3 窗口事件从 0x202 起
    // SDL2 子事件号匹配不到 resize/关闭/像素尺寸变化
    internal const int EventQuit = 0x100;
    // SDL3 用户事件从 0x8000 起；宿主用它在后台线程打断 WaitEventTimeout
    internal const uint EventUser = 0x8000;
    // SDL3 内部事件哨兵：SDL 事件队列用来唤醒轮询，不属于应用事件，见到直接忽略
    internal const uint EventPollSentinel = 0x7F00;

    internal const int EventWindowShown = 0x202;
    internal const int EventWindowHidden = 0x203;
    internal const int EventWindowExposed = 0x204;
    internal const int EventWindowMoved = 0x205;
    internal const int EventWindowResized = 0x206;
    internal const int EventWindowPixelSizeChanged = 0x207;
    internal const int EventWindowMinimized = 0x209;
    internal const int EventWindowMaximized = 0x20A;
    internal const int EventWindowRestored = 0x20B;
    internal const int EventWindowFocusGained = 0x20E;
    internal const int EventWindowFocusLost = 0x20F;
    internal const int EventWindowCloseRequested = 0x210;
    internal const int EventWindowDisplayChanged = 0x213;
    internal const int EventWindowDisplayScaleChanged = 0x214;
    internal const int EventWindowLeaveFullscreen = 0x218;

    internal const int EventKeyDown = 0x300;
    internal const int EventKeyUp = 0x301;
    internal const int EventTextEditing = 0x302;
    internal const int EventTextInput = 0x303;
    internal const int EventTextEditingCandidates = 0x304;
    internal const int EventMouseMotion = 0x400;
    internal const int EventMouseButtonDown = 0x401;
    internal const int EventMouseButtonUp = 0x402;
    internal const int EventMouseWheel = 0x403;

    internal const int MouseWheelNormal = 0;
    internal const int MouseWheelFlipped = 1;

    internal const int ScancodeEscape = 41;
    internal const int ScancodeReturn = 40;
    internal const int ScancodeTab = 43;
    internal const int ScancodeBackspace = 42;
    internal const int ScancodeDelete = 76;
    internal const int ScancodeLeft = 80;
    internal const int ScancodeRight = 79;
    internal const int ScancodeHome = 74;
    internal const int ScancodeEnd = 77;
    internal const int ScancodeSpace = 44;
    internal const int ScancodePageUp = 75;
    internal const int ScancodePageDown = 78;
    internal const int ScancodeUp = 82;
    internal const int ScancodeDown = 81;
    internal const int ScancodeA = 4;
    internal const int ScancodeC = 6;
    internal const int ScancodeV = 25;
    internal const int ScancodeX = 27;
    internal const int ScancodeY = 28;
    internal const int ScancodeZ = 29;

    internal const ushort KeymodShift = 0x0003;
    internal const ushort KeymodCtrl = 0x00C0;
    internal const ushort KeymodAlt = 0x0300;
    internal const ushort KeymodGui = 0x0C00;

    internal const int ButtonLeft = 1;
    internal const int ButtonMiddle = 2;
    internal const int ButtonRight = 3;

    // SDL_Event 是 128 字节 union，声明小了会越界写栈 SIGSEGV
    // 字段偏移按 SDL_events.h 展开，改动前核对头文件
    // 公共前缀 type(0) reserved(4) timestamp(8) windowID(16)
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    internal struct Event
    {
        [FieldOffset(0)] public uint Type;

        // 公共前缀里的 windowID：多窗口时按它把事件分发给对应窗口
        [FieldOffset(16)] public uint WindowId;

        [FieldOffset(20)] public int Data1;
        [FieldOffset(24)] public int Data2;

        [FieldOffset(28)] public float X;
        [FieldOffset(32)] public float Y;

        [FieldOffset(24)] public byte Button;
        [FieldOffset(25)] public byte ButtonDown;
        [FieldOffset(26)] public byte Clicks;

        [FieldOffset(24)] public float WheelX;
        [FieldOffset(28)] public float WheelY;
        [FieldOffset(32)] public int WheelDirection;
        [FieldOffset(48)] public int WheelIntegerY;

        [FieldOffset(24)] public int Scancode;
        [FieldOffset(28)] public int Keycode;
        [FieldOffset(32)] public ushort Keymod;
        [FieldOffset(36)] public byte KeyDown;
        [FieldOffset(37)] public byte KeyRepeat;

        [FieldOffset(24)] public nint Text;

        // TextEditing 的 start 在 32，text 指针占 24..31
        [FieldOffset(32)] public int EditStart;
        [FieldOffset(36)] public int EditLength;

        [FieldOffset(0)] public fixed byte Padding[128];
    }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SDL_GetVersion();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_Init(uint flags);

    // 视频子系统由 SDL 自己引用计数；这里只数窗口，最后一个窗口销毁时才 SDL_Quit，
    // 否则先销毁的附属窗口会把主窗口的视频一起关掉
    private static int _videoWindows;

    internal static void AcquireVideo()
    {
        if (!SDL_Init(InitVideo))
            throw new InvalidOperationException("SDL_Init failed");
        _videoWindows++;
    }

    internal static void ReleaseVideo()
    {
        SDL_QuitSubSystem(InitVideo);
        if (--_videoWindows == 0) SDL_Quit();
    }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetHint(byte* name, byte* value);

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayMode
    {
        public uint DisplayId;
        public uint Format;
        public int W;
        public int H;
        public float PixelDensity;
        public float RefreshRate;
        public int RefreshRateNumerator;
        public int RefreshRateDenominator;
        public nint Internal;
    }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetPrimaryDisplay();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern float SDL_GetDisplayContentScale(uint displayId);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetDisplayForWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetDisplayForPoint(Point* point);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern DisplayMode* SDL_GetCurrentDisplayMode(uint displayId);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_Quit();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_QuitSubSystem(uint flags);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateWindow(byte* title, int w, int h, ulong flags);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetDisplayUsableBounds(uint displayId, Rect* rect);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetWindowID(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_ShowWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_HideWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowPosition(nint window, int x, int y);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetWindowPosition(nint window, int* x, int* y);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowAlwaysOnTop(nint window,
        [MarshalAs(UnmanagedType.I1)] bool onTop);

    // callback 是 SDL_HitTest：返回 SDL_HitTestResult，area 指向 SDL_Point
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowHitTest(nint window,
        delegate* unmanaged[Cdecl]<nint, nint, nint, int> callback, nint data);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowShape(nint window, nint shape);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateSurface(int width, int height, uint format);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_ClearSurface(nint surface, float r, float g, float b, float a);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroySurface(nint surface);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowMinimumSize(nint window, int minW, int minH);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateRenderer(nint window, byte* name);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyRenderer(nint renderer);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderClipRect(nint renderer, Rect* rect);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_RenderGeometry(nint renderer, nint texture, void* vertices, int numVertices, void* indices, int numIndices);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_PollEvent(Event* ev);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_WaitEventTimeout(Event* ev, int timeoutMs);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_Delay(uint ms);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_DelayPrecise(ulong ns);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong SDL_GetPerformanceCounter();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong SDL_GetPerformanceFrequency();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_StartTextInput(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_StopTextInput(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetTextInputArea(nint window, Rect* rect, int cursor);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_GetKeyboardState(int* numkeys);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetWindowSize(nint window, int* w, int* h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowSize(nint window, int w, int h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetWindowSizeInPixels(nint window, int* w, int* h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderLogicalPresentation(nint renderer, int w, int h, int mode);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateTexture(nint renderer, uint format, int access, int w, int h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderTarget(nint renderer, nint texture);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyTexture(nint texture);

    internal const int LogicalPresentationLetterbox = 2;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern float SDL_GetWindowDisplayScale(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowTitle(nint window, byte* title);

    // 窗口属性表归窗口所有，取用后不能销毁
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetWindowProperties(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_GetPointerProperty(uint props,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nint defaultValue);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern long SDL_GetNumberProperty(uint props,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, long defaultValue);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* SDL_GetCurrentVideoDriver();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetWindowBordered(nint window,
        [MarshalAs(UnmanagedType.I1)] bool bordered);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_MaximizeWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_MinimizeWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_RestoreWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_RaiseWindow(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_PushEvent(Event* ev);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong SDL_GetWindowFlags(nint window);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetMouseState(float* x, float* y);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_GetGlobalMouseState(float* x, float* y);

    internal const ulong WindowMaximized = 0x80;
    internal const uint ButtonLeftMask = 1;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SDL_GetSystemTheme();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SDL_GetNumRenderDrivers();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_GetRenderDriver(int index);


    internal const int SystemCursorDefault = 0;
    internal const int SystemCursorText = 1;
    internal const int SystemCursorCrosshair = 3;
    internal const int SystemCursorEwResize = 7;
    internal const int SystemCursorNsResize = 8;
    internal const int SystemCursorPointer = 11;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateSystemCursor(int id);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetCursor(nint cursor);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyCursor(nint cursor);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetClipboardText(byte* text);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_GetClipboardText();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_free(nint mem);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int X, Y, W, H;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X, Y;
    }
}
