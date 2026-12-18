using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Platform;

// Windows 托盘图标：隐藏的顶层窗口接收 Shell_NotifyIcon 回调消息，
// 右键菜单用系统原生弹出菜单，图标位图由应用按系统小图标尺寸提供。
internal sealed unsafe class WindowsTrayIcon : ITrayIcon
{
    private const uint CallbackMessage = 0x8000 + 0x52;
    private const uint TrayIconId = 1;
    private const uint NotifyIconVersion = 4;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NimSetVersion = 0x00000004;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;
    private const uint NifShowTip = 0x00000080;

    private const uint NinSelect = 0x0400;
    private const uint NinKeySelect = 0x0401;
    private const uint NinBalloonUserClick = 0x0405;
    private const uint WmContextMenu = 0x007B;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmLeftButtonDblClk = 0x0203;
    private const uint WmRightButtonUp = 0x0205;

    private const uint NinfNone = 0x00000000;
    private const uint NinfInfo = 0x00000001;
    private const uint NinfWarning = 0x00000002;
    private const uint NinfError = 0x00000003;
    private const uint NinfUser = 0x00000004;

    private const uint MfString = 0x00000000;
    private const uint MfPopup = 0x00000010;
    private const uint MfGrayed = 0x00000001;
    private const uint MfChecked = 0x00000008;
    private const uint MfSeparator = 0x00000800;

    private const uint TpmRightButton = 0x0002;
    private const uint TpmNonNotify = 0x0080;
    private const uint TpmReturnCmd = 0x0100;

    private const uint WsPopup = 0x80000000;
    private const uint WsExToolWindow = 0x00000080;

    private const uint WmNull = 0x0000;
    private const uint WmTimer = 0x0113;
    private const uint WmSettingChange = 0x001A;
    private const uint WmDpiChanged = 0x02E0;

    private const uint TrayRetryTimerId = 1;
    private const uint TrayRetryIntervalMs = 1000;

    private const int SmCxSmIcon = 49;
    private const int SmCySmIcon = 50;
    private const int IdiApplication = 32512;
    private const int ErrorClassAlreadyExists = 1410;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint Size;
        public uint Style;
        public nint WndProcPtr;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;
        public nint ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public nint Icon;
        public fixed char Tip[128];
        public uint State;
        public uint StateMask;
        public fixed char Info[256];
        public uint TimeoutOrVersion;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid GuidItem;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public uint HotspotX;
        public uint HotspotY;
        public nint MaskBitmap;
        public nint ColorBitmap;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(WndClassEx* wndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, char* className, char* windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string message);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(char* moduleName);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIconW(uint message, NotifyIconData* data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nuint SetTimer(nint hwnd, nuint idEvent, uint elapse, nint timerProc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool KillTimer(nint hwnd, nuint idEvent);

    [DllImport("user32.dll")]
    private static extern nint LoadIconW(nint instance, char* name);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern nint CreateIconIndirect(IconInfo* info);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(WinPoint* point);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, BitmapInfo* info, uint usage, out nint bits,
        nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint CreateBitmap(int width, int height, uint planes, uint bitCount, void* bits);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint menu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(nint menu, uint flags, nint item, char* text);

    [DllImport("user32.dll")]
    private static extern bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    private static readonly ConcurrentDictionary<nint, WindowsTrayIcon> Active = new();
    private static readonly object ClassLock = new();
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
    private static nint _className;
    private static bool _classRegistered;

    private readonly Action? _activated;
    private Action<int, int>? _contextMenuRequested;
    private Func<IReadOnlyList<TrayMenuEntry>>? _menuProvider;
    private TrayIconPainter? _iconPainter;
    private TrayIconImage? _fixedIcon;
    private readonly TrayIconPainter? _notificationIconPainter;

    private nint _window;
    private nint _icon;
    private bool _ownsIcon;
    private nint _notificationIcon;
    private bool _ownsNotificationIcon;
    private bool _added;
    private bool _visible;
    private bool _version4;
    private bool _disposed;
    private bool _retryTimerActive;
    private int _lastAddError;
    private string _toolTip;

    private WindowsTrayIcon(TrayIconOptions options)
    {
        _toolTip = options.ToolTip ?? "";
        _iconPainter = options.IconPainter;
        _fixedIcon = options.Icon is { } icon ? CloneImage(icon) : null;
        _notificationIconPainter = options.NotificationIconPainter;
        _menuProvider = options.MenuProvider;
        _contextMenuRequested = options.ContextMenuRequested;
        _activated = options.Activated;
        _visible = true;
    }

    public static ITrayIcon? TryCreate(TrayIconOptions options)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var tray = new WindowsTrayIcon(options);
        if (tray.Initialize()) return tray;
        tray.Dispose();
        return null;
    }

    private bool Initialize()
    {
        if (!EnsureWindowClass()) return false;
        nint instance = GetModuleHandleW(null);
        _window = CreateWindowExW(WsExToolWindow, (char*)_className, null, WsPopup,
            0, 0, 0, 0, 0, 0, instance, 0);
        if (_window == 0) return false;
        Active[_window] = this;
        ApplyIconImage();
        // 首次登记失败就不算托盘可用，避免应用关窗后藏进一个没有图标的托盘里
        return AddToShell();
    }

    private static bool EnsureWindowClass()
    {
        if (_classRegistered) return true;
        lock (ClassLock)
        {
            if (_classRegistered) return true;
            _className = Marshal.StringToHGlobalUni("Spica.UI.TrayHost");
            var wndClass = new WndClassEx
            {
                Size = (uint)sizeof(WndClassEx),
                WndProcPtr = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&WndProc,
                Instance = GetModuleHandleW(null),
                ClassName = _className,
            };
            ushort atom = RegisterClassExW(&wndClass);
            if (atom == 0 && Marshal.GetLastWin32Error() != ErrorClassAlreadyExists)
            {
                Marshal.FreeHGlobal(_className);
                _className = 0;
                return false;
            }
            _classRegistered = true;
            return true;
        }
    }

    public bool Visible
    {
        get => _visible && !_disposed;
        set
        {
            if (_disposed) return;
            if (value == _visible && (!value || _added)) return;
            _visible = value;
            if (value) AddToShell();
            else RemoveFromShell();
        }
    }

    public void SetToolTip(string text)
    {
        if (_disposed) return;
        text ??= "";
        if (string.Equals(text, _toolTip, StringComparison.Ordinal)) return;
        _toolTip = text;
        if (_added) ModifyTip();
    }

    public void SetIcon(TrayIconImage image)
    {
        if (_disposed) return;
        _iconPainter = null;
        _fixedIcon = CloneImage(image);
        ApplyIconImage();
    }

    public void SetIconPainter(TrayIconPainter? painter)
    {
        if (_disposed) return;
        _iconPainter = painter;
        ApplyIconImage();
    }

    public void SetMenuProvider(Func<IReadOnlyList<TrayMenuEntry>>? provider)
    {
        if (_disposed) return;
        _menuProvider = provider;
    }

    public void SetContextMenuRequested(Action<int, int>? handler)
    {
        if (_disposed) return;
        _contextMenuRequested = handler;
    }

    public void ShowNotification(string title, string message, TrayNotificationKind kind = TrayNotificationKind.Info)
    {
        if (_disposed) return;
        if (!_added && _visible) AddToShell();
        if (!_added) return;

        var data = CreateData(NifInfo);
        SetText(data.Info, 256, message);
        SetText(data.InfoTitle, 64, title);
        data.InfoFlags = kind switch
        {
            TrayNotificationKind.Warning => NinfWarning,
            TrayNotificationKind.Error => NinfError,
            TrayNotificationKind.None => NinfNone,
            _ => NinfInfo,
        };
        nint balloon = EnsureNotificationIcon();
        if (balloon != 0)
        {
            data.InfoFlags |= NinfUser;
            data.BalloonIcon = balloon;
        }
        data.TimeoutOrVersion = 0;
        Shell_NotifyIconW(NimModify, &data);
    }

    private nint EnsureNotificationIcon()
    {
        if (_notificationIcon != 0) return _notificationIcon;
        var painter = _notificationIconPainter ?? _iconPainter;
        if (painter is null) return 0;
        TrayIconImage? image = null;
        try { image = painter(48); }
        catch (Exception ex) { Console.Error.WriteLine("[tray] notification icon painter: " + ex.Message); }
        if (image is not { } bitmap) return 0;
        nint icon = CreateIconBitmap(bitmap);
        if (icon == 0) return 0;
        _notificationIcon = icon;
        _ownsNotificationIcon = true;
        return icon;
    }

    public void HideNotification()
    {
        if (_disposed || !_added) return;
        var data = CreateData(NifInfo);
        data.InfoFlags = NinfNone;
        Shell_NotifyIconW(NimModify, &data);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RemoveFromShell();
        StopRetryTimer();
        if (_window != 0)
        {
            Active.TryRemove(_window, out _);
            DestroyWindow(_window);
            _window = 0;
        }
        if (_icon != 0 && _ownsIcon) DestroyIcon(_icon);
        _icon = 0;
        _ownsIcon = false;
        if (_notificationIcon != 0 && _ownsNotificationIcon) DestroyIcon(_notificationIcon);
        _notificationIcon = 0;
        _ownsNotificationIcon = false;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (Active.TryGetValue(hwnd, out var tray))
                return tray.HandleMessage(hwnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] " + ex.Message);
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private nint HandleMessage(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (TaskbarCreatedMessage != 0 && msg == TaskbarCreatedMessage)
        {
            // explorer 重启后旧图标句柄失效，收到广播后补登记；失败时由定时器持续重试
            _added = false;
            if (_visible) AddToShell();
            else StopRetryTimer();
            return 0;
        }
        if (msg == WmTimer)
        {
            if (wParam == (nint)TrayRetryTimerId)
            {
                if (_disposed || !_visible || _added) StopRetryTimer();
                else if (AddToShell()) StopRetryTimer();
                return 0;
            }
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
        if (msg == CallbackMessage)
        {
            HandleCallback(wParam, lParam);
            return 0;
        }
        if (msg == WmDpiChanged || msg == WmSettingChange)
        {
            if (_visible) ApplyIconImage();
            return 0;
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void HandleCallback(nint wParam, nint lParam)
    {
        uint notification = (uint)(lParam & 0xFFFF);
        switch (notification)
        {
            case NinSelect:
            case NinKeySelect:
            case NinBalloonUserClick:
                Invoke(_activated);
                break;

            // 版本 4 的鼠标消息和 NIN_SELECT/WM_CONTEXTMENU 会重复触发，只在老版本回退到鼠标消息
            case WmLeftButtonUp:
            case WmLeftButtonDblClk:
                if (!_version4) Invoke(_activated);
                break;

            case WmContextMenu:
            {
                int x = (short)(wParam & 0xFFFF);
                int y = (short)((wParam >> 16) & 0xFFFF);
                if (x == 0 && y == 0) GetCursorPosition(out x, out y);
                ShowContextMenu(x, y);
                break;
            }

            case WmRightButtonUp:
            {
                if (_version4) break;
                GetCursorPosition(out int x, out int y);
                ShowContextMenu(x, y);
                break;
            }
        }
    }

    private static void GetCursorPosition(out int x, out int y)
    {
        x = y = 0;
        WinPoint point;
        if (GetCursorPos(&point))
        {
            x = point.X;
            y = point.Y;
        }
    }

    private static void Invoke(Action? action)
    {
        if (action is null) return;
        try { action(); }
        catch (Exception ex) { Console.Error.WriteLine("[tray] " + ex.Message); }
    }

    private NotifyIconData CreateData(uint flags)
    {
        var data = new NotifyIconData
        {
            Size = (uint)sizeof(NotifyIconData),
            Window = _window,
            Id = TrayIconId,
            Flags = flags,
        };
        if ((flags & NifMessage) != 0) data.CallbackMessage = CallbackMessage;
        if ((flags & NifIcon) != 0) data.Icon = _icon;
        if ((flags & NifTip) != 0)
        {
            SetText(data.Tip, 128, _toolTip);
        }
        return data;
    }

    private static void SetText(char* destination, int capacity, string? text)
    {
        if (string.IsNullOrEmpty(text) || capacity <= 0)
        {
            if (capacity > 0) destination[0] = '\0';
            return;
        }
        int length = Math.Min(text.Length, capacity - 1);
        if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
        for (int i = 0; i < length; i++) destination[i] = text[i];
        destination[length] = '\0';
    }

    private bool AddToShell()
    {
        if (_disposed || _window == 0) return false;
        if (_added)
        {
            StopRetryTimer();
            return true;
        }
        if (_icon == 0) ApplyIconImage();
        var data = CreateData(NifMessage | NifIcon | NifTip);
        data.TimeoutOrVersion = NotifyIconVersion;
        if (!Shell_NotifyIconW(NimAdd, &data))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != _lastAddError)
            {
                _lastAddError = error;
                Console.Error.WriteLine($"[tray] Shell_NotifyIcon(NIM_ADD) failed (win32={error}); will retry");
            }
            StartRetryTimer();
            return false;
        }
        _added = true;
        _lastAddError = 0;
        StopRetryTimer();
        var version = CreateData(0);
        version.TimeoutOrVersion = NotifyIconVersion;
        _version4 = Shell_NotifyIconW(NimSetVersion, &version);
        ModifyTip();
        return true;
    }

    private void StartRetryTimer()
    {
        if (_retryTimerActive || _disposed || _window == 0) return;
        _retryTimerActive = SetTimer(_window, TrayRetryTimerId, TrayRetryIntervalMs, 0) != 0;
        if (!_retryTimerActive)
            Console.Error.WriteLine($"[tray] SetTimer failed (win32={Marshal.GetLastWin32Error()})");
    }

    private void StopRetryTimer()
    {
        if (!_retryTimerActive) return;
        _retryTimerActive = false;
        if (_window != 0) KillTimer(_window, TrayRetryTimerId);
    }

    private void RemoveFromShell()
    {
        StopRetryTimer();
        if (!_added) return;
        _added = false;
        if (_window == 0) return;
        var data = CreateData(0);
        Shell_NotifyIconW(NimDelete, &data);
    }

    private void ModifyTip()
    {
        if (!_added) return;
        var data = CreateData(NifTip | NifShowTip);
        Shell_NotifyIconW(NimModify, &data);
    }

    private void ApplyIconImage()
    {
        if (_disposed) return;
        int size = CurrentIconSize();
        TrayIconImage? image = null;
        if (_iconPainter is { } painter)
        {
            try { image = painter(size); }
            catch (Exception ex) { Console.Error.WriteLine("[tray] icon painter: " + ex.Message); }
        }
        if (image is null && _fixedIcon is { } fixedIcon) image = ScaleImage(fixedIcon, size);

        nint fresh = 0;
        bool ownsFresh = false;
        if (image is { } bitmap)
        {
            fresh = CreateIconBitmap(bitmap);
            ownsFresh = fresh != 0;
        }
        if (fresh == 0)
        {
            fresh = LoadIconW(0, (char*)(nint)IdiApplication);
            ownsFresh = false;
        }
        if (fresh == 0) return;

        nint previous = _icon;
        bool ownedPrevious = _ownsIcon;
        _icon = fresh;
        _ownsIcon = ownsFresh;
        if (_added)
        {
            var data = CreateData(NifIcon);
            if (!Shell_NotifyIconW(NimModify, &data))
            {
                _icon = previous;
                _ownsIcon = ownedPrevious;
                if (ownsFresh) DestroyIcon(fresh);
                return;
            }
        }
        if (previous != 0 && ownedPrevious) DestroyIcon(previous);
    }

    private static int CurrentIconSize()
    {
        int width = GetSystemMetrics(SmCxSmIcon);
        int height = GetSystemMetrics(SmCySmIcon);
        int size = Math.Max(width, height);
        if (size < 12 || size > 128) size = 16;
        return size;
    }

    private static TrayIconImage CloneImage(in TrayIconImage image)
    {
        int count = image.Width * image.Height;
        return new TrayIconImage(image.Width, image.Height, image.Pixels.Slice(0, count).ToArray());
    }

    private static TrayIconImage ScaleImage(in TrayIconImage source, int size)
    {
        if (source.Width == size && source.Height == size) return source;
        int sw = source.Width, sh = source.Height;
        var src = source.Pixels.Span;
        var dst = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float fx = (x + 0.5f) * sw / size - 0.5f;
                float fy = (y + 0.5f) * sh / size - 0.5f;
                int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
                float tx = fx - x0, ty = fy - y0;
                Sample(src, sw, sh, x0, y0, out float r0, out float g0, out float b0, out float a0);
                Sample(src, sw, sh, x0 + 1, y0, out float r1, out float g1, out float b1, out float a1);
                Sample(src, sw, sh, x0, y0 + 1, out float r2, out float g2, out float b2, out float a2);
                Sample(src, sw, sh, x0 + 1, y0 + 1, out float r3, out float g3, out float b3, out float a3);
                float w00 = (1f - tx) * (1f - ty), w10 = tx * (1f - ty);
                float w01 = (1f - tx) * ty, w11 = tx * ty;
                float a = a0 * w00 + a1 * w10 + a2 * w01 + a3 * w11;
                if (a <= 0.0001f)
                {
                    dst[y * size + x] = Color.Transparent;
                    continue;
                }
                float r = r0 * w00 + r1 * w10 + r2 * w01 + r3 * w11;
                float g = g0 * w00 + g1 * w10 + g2 * w01 + g3 * w11;
                float b = b0 * w00 + b1 * w10 + b2 * w01 + b3 * w11;
                dst[y * size + x] = new Color(
                    (byte)Math.Clamp(r / a + 0.5f, 0f, 255f),
                    (byte)Math.Clamp(g / a + 0.5f, 0f, 255f),
                    (byte)Math.Clamp(b / a + 0.5f, 0f, 255f),
                    (byte)Math.Clamp(a + 0.5f, 0f, 255f));
            }
        }
        return new TrayIconImage(size, size, dst);
    }

    private static void Sample(ReadOnlySpan<Color> pixels, int width, int height, int x, int y,
        out float r, out float g, out float b, out float a)
    {
        x = Math.Clamp(x, 0, width - 1);
        y = Math.Clamp(y, 0, height - 1);
        Color c = pixels[y * width + x];
        a = c.A / 255f;
        r = c.R * a;
        g = c.G * a;
        b = c.B * a;
    }

    private static nint CreateIconBitmap(in TrayIconImage image)
    {
        int width = image.Width, height = image.Height;
        if (width <= 0 || height <= 0) return 0;
        var pixels = image.Pixels.Span;
        if (pixels.Length < width * height) return 0;

        var bitmapInfo = new BitmapInfo
        {
            Header = new BitmapInfoHeader
            {
                Size = (uint)sizeof(BitmapInfoHeader),
                Width = width,
                Height = height,
                Planes = 1,
                BitCount = 32,
                Compression = 0,
            },
        };
        nint color = CreateDIBSection(0, &bitmapInfo, 0, out nint bits, 0, 0);
        if (color == 0 || bits == 0)
        {
            if (color != 0) DeleteObject(color);
            return 0;
        }

        // DIB 是自下而上排列，颜色通道顺序 BGRA，alpha 直通
        var destination = (uint*)bits;
        for (int y = 0; y < height; y++)
        {
            int sourceRow = (height - 1 - y) * width;
            int destinationRow = y * width;
            for (int x = 0; x < width; x++)
            {
                Color c = pixels[sourceRow + x];
                destination[destinationRow + x] =
                    ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
            }
        }

        int maskStride = ((width + 15) / 16) * 2;
        var maskBits = new byte[maskStride * height];
        nint mask;
        fixed (byte* maskPtr = maskBits) mask = CreateBitmap(width, height, 1, 1, maskPtr);
        if (mask == 0)
        {
            DeleteObject(color);
            return 0;
        }

        var info = new IconInfo
        {
            IsIcon = 1,
            MaskBitmap = mask,
            ColorBitmap = color,
        };
        nint icon = CreateIconIndirect(&info);
        DeleteObject(color);
        DeleteObject(mask);
        return icon;
    }

    private void ShowContextMenu(int x, int y)
    {
        if (_contextMenuRequested is { } custom)
        {
            Invoke(() => custom(x, y));
            return;
        }
        var provider = _menuProvider;
        if (provider is null) return;
        IReadOnlyList<TrayMenuEntry> entries;
        try { entries = provider(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] menu provider: " + ex.Message);
            return;
        }
        if (entries is null || entries.Count == 0) return;

        nint menu = CreatePopupMenu();
        if (menu == 0) return;
        var actions = new List<Action?>(16);
        var items = new TrayMenuEntry[entries.Count];
        for (int i = 0; i < items.Length; i++) items[i] = entries[i];
        try
        {
            BuildMenu(menu, items, actions);
            SetForegroundWindow(_window);
            uint command = TrackPopupMenuEx(menu, TpmRightButton | TpmReturnCmd | TpmNonNotify, x, y, _window, 0);
            PostMessageW(_window, WmNull, 0, 0);
            if (command > 0 && command <= (uint)actions.Count)
                Invoke(actions[(int)command - 1]);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private static void BuildMenu(nint menu, ReadOnlySpan<TrayMenuEntry> entries, List<Action?> actions)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.IsSeparator)
            {
                AppendMenuW(menu, MfSeparator, 0, null);
                continue;
            }

            nint label = Marshal.StringToHGlobalUni(entry.Label);
            try
            {
                uint flags = MfString;
                if (!entry.Enabled) flags |= MfGrayed;
                if (entry.Checked) flags |= MfChecked;

                if (!entry.Submenu.IsEmpty)
                {
                    nint submenu = CreatePopupMenu();
                    if (submenu == 0) continue;
                    BuildMenu(submenu, entry.Submenu.Span, actions);
                    AppendMenuW(menu, flags | MfPopup, submenu, (char*)label);
                }
                else
                {
                    int command = actions.Count + 1;
                    actions.Add(entry.Action);
                    AppendMenuW(menu, flags, (nint)command, (char*)label);
                    if (entry.Default) SetMenuDefaultItem(menu, (uint)command, 0);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(label);
            }
        }
    }
}
