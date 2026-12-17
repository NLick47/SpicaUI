using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Platform;

// macOS 托盘实现：NSStatusBar + NSStatusItem。
// 图标由应用提供的 IconPainter 按 1x/2x/3x 栅格化后编码成 PNG 交给 AppKit；
// 左键走 Activated，右键优先走应用自定义菜单回调，否则用 MenuProvider 构建原生 NSMenu。
internal sealed unsafe class MacTrayIcon : ITrayIcon
{
    private const ulong EventMaskLeftMouseUp = 1UL << 2;
    private const ulong EventMaskRightMouseUp = 1UL << 4;
    private const ulong ModifierControl = 1UL << 18;

    private const ulong EventTypeRightMouseDown = 3;
    private const ulong EventTypeRightMouseUp = 4;

    private const float IconLogicalSize = 22f;

    private static nint _targetClass;
    private static readonly object TargetClassGate = new();
    private static readonly Dictionary<nint, MacTrayIcon> IconsByTarget = new();

    private static readonly uint[] CrcTable = BuildCrcTable();

    private nint _target;
    private nint _statusItem;
    private nint _button;
    private nint _image;
    private bool _visible = true;
    private bool _disposed;
    private string _toolTip = "";
    private TrayIconPainter? _iconPainter;
    private TrayIconImage? _fixedIcon;
    private Func<IReadOnlyList<TrayMenuEntry>>? _menuProvider;
    private Action<int, int>? _contextMenuRequested;
    private Action? _activated;
    private List<Action?>? _activeMenuActions;

    private MacTrayIcon(TrayIconOptions options)
    {
        _toolTip = options.ToolTip ?? "";
        _iconPainter = options.IconPainter;
        _fixedIcon = options.Icon is { } icon
            ? new TrayIconImage(icon.Width, icon.Height, icon.Pixels.ToArray())
            : null;
        _menuProvider = options.MenuProvider;
        _contextMenuRequested = options.ContextMenuRequested;
        _activated = options.Activated;
    }

    public static ITrayIcon? TryCreate(TrayIconOptions options)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var tray = new MacTrayIcon(options);
        if (tray.Initialize()) return tray;
        tray.Dispose();
        return null;
    }

    private bool Initialize()
    {
        nint pool = MacObjC.PushPool();
        try
        {
            nint cls = EnsureTargetClass();
            if (cls == 0) return false;

            _target = MacObjC.Msg(MacObjC.Msg(cls, MacObjC.Sel("alloc")), MacObjC.Sel("init"));
            if (_target == 0) return false;
            IconsByTarget[_target] = this;

            nint bar = MacObjC.Msg(MacObjC.objc_getClass("NSStatusBar"), MacObjC.Sel("systemStatusBar"));
            if (bar == 0) return false;

            // NSSquareStatusItemLength = -2：图标按正方形占位，与系统菜单栏图标一致
            _statusItem = MacObjC.MsgDoubleArg(bar, MacObjC.Sel("statusItemWithLength:"), -2.0);
            if (_statusItem == 0) return false;
            MacObjC.Msg(_statusItem, MacObjC.Sel("retain"));

            _button = MacObjC.Msg(_statusItem, MacObjC.Sel("button"));
            if (_button == 0) return false;
            MacObjC.MsgVoid(_button, MacObjC.Sel("setTarget:"), _target);
            MacObjC.MsgVoid(_button, MacObjC.Sel("setAction:"), MacObjC.Sel("spicaTrayClicked:"));
            // 默认只响应左键抬起，显式加上右键抬起，右键才能走我们自己的菜单/回调
            MacObjC.MsgUlongArg(_button, MacObjC.Sel("sendActionOn:"), EventMaskLeftMouseUp | EventMaskRightMouseUp);

            ApplyToolTip();
            ApplyIcon();
            MacObjC.MsgVoidBool(_statusItem, MacObjC.Sel("setVisible:"), _visible);
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] 初始化失败：" + ex.Message);
            return false;
        }
        finally
        {
            MacObjC.PopPool(pool);
        }
    }

    public bool Visible
    {
        get => _visible && !_disposed;
        set
        {
            if (_disposed) return;
            _visible = value;
            if (_statusItem != 0)
                MacObjC.MsgVoidBool(_statusItem, MacObjC.Sel("setVisible:"), value);
        }
    }

    public void SetToolTip(string text)
    {
        if (_disposed) return;
        text ??= "";
        if (string.Equals(text, _toolTip, StringComparison.Ordinal)) return;
        _toolTip = text;
        ApplyToolTip();
    }

    public void SetIcon(TrayIconImage image)
    {
        if (_disposed) return;
        _iconPainter = null;
        _fixedIcon = new TrayIconImage(image.Width, image.Height, image.Pixels.ToArray());
        ApplyIcon();
    }

    public void SetIconPainter(TrayIconPainter? painter)
    {
        if (_disposed) return;
        _iconPainter = painter;
        ApplyIcon();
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
        // macOS 菜单栏应用没有系统托盘气泡；通知中心需要签名 Bundle，这里保持静默
    }

    public void HideNotification()
    {
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_target != 0) IconsByTarget.Remove(_target);
        if (_statusItem != 0)
        {
            nint bar = MacObjC.Msg(MacObjC.objc_getClass("NSStatusBar"), MacObjC.Sel("systemStatusBar"));
            if (bar != 0) MacObjC.MsgVoid(bar, MacObjC.Sel("removeStatusItem:"), _statusItem);
            MacObjC.Release(_statusItem);
            _statusItem = 0;
        }
        if (_image != 0)
        {
            MacObjC.Release(_image);
            _image = 0;
        }
        if (_target != 0)
        {
            MacObjC.Release(_target);
            _target = 0;
        }
        _button = 0;
    }

    private void ApplyToolTip()
    {
        if (_button == 0) return;
        nint text = string.IsNullOrEmpty(_toolTip) ? 0 : MacObjC.NewNSString(_toolTip);
        try
        {
            MacObjC.MsgVoid(_button, MacObjC.Sel("setToolTip:"), text);
        }
        finally
        {
            if (text != 0) MacObjC.Release(text);
        }
    }

    private void ApplyIcon()
    {
        if (_disposed || _button == 0) return;
        nint image = BuildImage(_iconPainter, _fixedIcon);
        if (image == 0)
        {
            // 没有绘制器也没有固定图标：清除旧图，避免 SetIconPainter(null) 后残留上一次的图标
            if (_iconPainter is null && _fixedIcon is null)
            {
                MacObjC.MsgVoid(_button, MacObjC.Sel("setImage:"), 0);
                if (_image != 0)
                {
                    MacObjC.Release(_image);
                    _image = 0;
                }
            }
            return;
        }
        MacObjC.MsgVoid(_button, MacObjC.Sel("setImage:"), image);
        if (_image != 0) MacObjC.Release(_image);
        _image = image;
    }

    private void HandleClick()
    {
        bool secondary = false;
        nint app = MacObjC.SharedApplication();
        nint ev = app != 0 ? MacObjC.Msg(app, MacObjC.Sel("currentEvent")) : 0;
        if (ev != 0)
        {
            ulong type = MacObjC.MsgUlong(ev, MacObjC.Sel("type"));
            secondary = type == EventTypeRightMouseDown || type == EventTypeRightMouseUp;
            if (!secondary)
            {
                ulong flags = MacObjC.MsgUlong(ev, MacObjC.Sel("modifierFlags"));
                if ((flags & ModifierControl) != 0) secondary = true;
            }
        }

        if (secondary)
        {
            ShowContextMenu();
            return;
        }
        Invoke(_activated);
    }

    private void ShowContextMenu()
    {
        if (_contextMenuRequested is { } handler)
        {
            int x, y;
            if (TryGetIconBounds(out var bounds))
            {
                x = (int)MathF.Round(bounds.CenterX);
                y = (int)MathF.Round(bounds.Bottom);
            }
            else
            {
                GetMouseLocation(out x, out y);
            }
            try { handler(x, y); }
            catch (Exception ex) { Console.Error.WriteLine("[tray] 自定义菜单回调失败：" + ex.Message); }
            return;
        }
        if (_menuProvider is { } provider) ShowNativeMenu(provider);
    }

    private void ShowNativeMenu(Func<IReadOnlyList<TrayMenuEntry>> provider)
    {
        TrayMenuEntry[] entries;
        try
        {
            var list = provider();
            if (list is null || list.Count == 0) return;
            entries = new TrayMenuEntry[list.Count];
            for (int i = 0; i < entries.Length; i++) entries[i] = list[i];
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] 菜单构建失败：" + ex.Message);
            return;
        }

        nint pool = MacObjC.PushPool();
        nint menu = 0;
        try
        {
            menu = BuildMenu(entries);
            if (menu != 0)
                MacObjC.MsgVoid(_statusItem, MacObjC.Sel("popUpStatusItemMenu:"), menu);
        }
        finally
        {
            _activeMenuActions = null;
            if (menu != 0) MacObjC.Release(menu);
            MacObjC.PopPool(pool);
        }
    }

    private nint BuildMenu(ReadOnlySpan<TrayMenuEntry> entries)
    {
        nint menu = MacObjC.Msg(MacObjC.Msg(MacObjC.objc_getClass("NSMenu"), MacObjC.Sel("alloc")),
            MacObjC.Sel("init"));
        if (menu == 0) return 0;
        MacObjC.MsgVoidBool(menu, MacObjC.Sel("setAutoenablesItems:"), false);

        var actions = new List<Action?>(entries.Length);
        AddMenuItems(menu, entries, actions);
        _activeMenuActions = actions;
        return menu;
    }

    private void AddMenuItems(nint menu, ReadOnlySpan<TrayMenuEntry> entries, List<Action?> actions)
    {
        nint nsMenuItemClass = MacObjC.objc_getClass("NSMenuItem");
        nint nsMenuClass = MacObjC.objc_getClass("NSMenu");
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.IsSeparator)
            {
                nint sep = MacObjC.Msg(nsMenuItemClass, MacObjC.Sel("separatorItem"));
                if (sep != 0) MacObjC.MsgVoid(menu, MacObjC.Sel("addItem:"), sep);
                continue;
            }

            nint title = MacObjC.Utf8String(entry.Label);
            nint key = MacObjC.Utf8String(entry.Default ? "\r" : "");
            nint item = MacObjC.MsgMenuTitle(MacObjC.Msg(nsMenuItemClass, MacObjC.Sel("alloc")),
                MacObjC.Sel("initWithTitle:action:keyEquivalent:"), title, MacObjC.Sel("spicaTrayMenuItem:"), key);
            if (item == 0) continue;

            MacObjC.MsgVoid(item, MacObjC.Sel("setTarget:"), _target);
            int index = actions.Count;
            actions.Add(entry.Action);
            MacObjC.MsgVoid(item, MacObjC.Sel("setTag:"), (nint)index);
            MacObjC.MsgVoidBool(item, MacObjC.Sel("setEnabled:"), entry.Enabled);
            if (entry.Checked) MacObjC.MsgVoid(item, MacObjC.Sel("setState:"), (nint)1);

            if (!entry.Submenu.IsEmpty)
            {
                nint submenu = MacObjC.Msg(MacObjC.Msg(nsMenuClass, MacObjC.Sel("alloc")), MacObjC.Sel("init"));
                if (submenu != 0)
                {
                    MacObjC.MsgVoidBool(submenu, MacObjC.Sel("setAutoenablesItems:"), false);
                    AddMenuItems(submenu, entry.Submenu.Span, actions);
                    MacObjC.MsgVoid(item, MacObjC.Sel("setSubmenu:"), submenu);
                    MacObjC.Release(submenu);
                }
            }

            MacObjC.MsgVoid(menu, MacObjC.Sel("addItem:"), item);
            MacObjC.Release(item);
        }
    }

    private bool TryGetIconBounds(out Rect bounds)
    {
        bounds = default;
        if (_statusItem == 0 || _button == 0) return false;
        nint window = MacObjC.Msg(_button, MacObjC.Sel("window"));
        if (window == 0) return false;

        var winFrame = MacObjC.MsgRect(window, MacObjC.Sel("frame"));
        var buttonBounds = MacObjC.MsgRect(_button, MacObjC.Sel("bounds"));
        var inWindow = MacObjC.MsgRectRectView(_button, MacObjC.Sel("convertRect:toView:"), buttonBounds, 0);
        double nsX = winFrame.X + inWindow.X;
        double nsY = winFrame.Y + inWindow.Y;
        double nsW = inWindow.W > 0.5 ? inWindow.W : winFrame.W;
        double nsH = inWindow.H > 0.5 ? inWindow.H : winFrame.H;
        if (nsW <= 0.5 || nsH <= 0.5) return false;

        // NSScreen 原点在主屏左下角，SDL 桌面坐标原点在主屏左上角
        double primaryHeight = PrimaryScreenHeight();
        bounds = new Rect((float)nsX, (float)(primaryHeight - (nsY + nsH)), (float)nsW, (float)nsH);
        return true;
    }

    private static void GetMouseLocation(out int x, out int y)
    {
        var point = MacObjC.MsgPoint(MacObjC.objc_getClass("NSEvent"), MacObjC.Sel("mouseLocation"));
        double primaryHeight = PrimaryScreenHeight();
        x = (int)Math.Round(point.X);
        y = (int)Math.Round(primaryHeight - point.Y);
    }

    private static double PrimaryScreenHeight()
    {
        nint screens = MacObjC.Msg(MacObjC.objc_getClass("NSScreen"), MacObjC.Sel("screens"));
        if (screens == 0) return 0.0;
        nint first = MacObjC.Msg(screens, MacObjC.Sel("firstObject"));
        if (first == 0) return 0.0;
        return MacObjC.MsgRect(first, MacObjC.Sel("frame")).H;
    }

    private static void Invoke(Action? action)
    {
        if (action is null) return;
        try { action(); }
        catch (Exception ex) { Console.Error.WriteLine("[tray] " + ex.Message); }
    }

    private static nint BuildImage(TrayIconPainter? painter, TrayIconImage? fixedIcon)
    {
        nint pool = MacObjC.PushPool();
        try
        {
            nint nsImageClass = MacObjC.objc_getClass("NSImage");
            if (painter is not null)
            {
                nint image = MacObjC.MsgSizeArg(MacObjC.Msg(nsImageClass, MacObjC.Sel("alloc")),
                    MacObjC.Sel("initWithSize:"), new MacObjC.NSSize { W = IconLogicalSize, H = IconLogicalSize });
                if (image == 0) return 0;
                bool any = false;
                for (int scale = 1; scale <= 3; scale++)
                {
                    int px = (int)MathF.Round(IconLogicalSize * scale);
                    TrayIconImage rendered;
                    try { rendered = painter(px); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("[tray] icon painter: " + ex.Message);
                        continue;
                    }
                    if (AddPngRepresentation(image, rendered, IconLogicalSize)) any = true;
                }
                if (any) return image;
                MacObjC.Release(image);
            }
            if (fixedIcon is { } icon)
            {
                float size = Math.Clamp(icon.Width, 12f, IconLogicalSize);
                nint image = MacObjC.MsgSizeArg(MacObjC.Msg(nsImageClass, MacObjC.Sel("alloc")),
                    MacObjC.Sel("initWithSize:"), new MacObjC.NSSize { W = size, H = size });
                if (image == 0) return 0;
                if (AddPngRepresentation(image, icon, size)) return image;
                MacObjC.Release(image);
            }
            return 0;
        }
        finally
        {
            MacObjC.PopPool(pool);
        }
    }

    private static bool AddPngRepresentation(nint image, TrayIconImage source, float logicalSize)
    {
        byte[] png = EncodePng(source);
        fixed (byte* p = png)
        {
            nint data = MacObjC.MsgDataBytes(MacObjC.objc_getClass("NSData"),
                MacObjC.Sel("dataWithBytes:length:"), p, (nuint)png.Length);
            if (data == 0) return false;
            nint rep = MacObjC.MsgNintArg(MacObjC.Msg(MacObjC.objc_getClass("NSBitmapImageRep"), MacObjC.Sel("alloc")),
                MacObjC.Sel("initWithData:"), data);
            if (rep == 0) return false;
            // 像素尺寸保留原样，逻辑尺寸统一成 pt，AppKit 按比例选 1x / 2x / 3x 表示
            MacObjC.MsgVoidSize(rep, MacObjC.Sel("setSize:"), new MacObjC.NSSize { W = logicalSize, H = logicalSize });
            MacObjC.MsgVoid(image, MacObjC.Sel("addRepresentation:"), rep);
            MacObjC.Release(rep);
            return true;
        }
    }

    private static byte[] EncodePng(TrayIconImage image)
    {
        int w = image.Width, h = image.Height;
        var pixels = image.Pixels.Span;
        int stride = 1 + w * 4;
        var raw = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int dst = y * stride;
            raw[dst++] = 0; // filter: None
            int src = y * w;
            for (int x = 0; x < w; x++)
            {
                var c = pixels[src + x];
                raw[dst++] = c.R;
                raw[dst++] = c.G;
                raw[dst++] = c.B;
                raw[dst++] = c.A;
            }
        }

        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                z.Write(raw, 0, raw.Length);
            compressed = ms.ToArray();
        }

        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header[..4], w);
        BinaryPrimitives.WriteInt32BigEndian(header.Slice(4, 4), h);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(output, "IHDR", header);
        WriteChunk(output, "IDAT", compressed);
        WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);

        Span<byte> typeBytes = stackalloc byte[4];
        for (int i = 0; i < 4; i++) typeBytes[i] = (byte)type[i];
        output.Write(typeBytes);
        if (!data.IsEmpty) output.Write(data);

        uint crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, typeBytes);
        crc = UpdateCrc(crc, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc ^ 0xFFFFFFFFu);
        output.Write(crcBytes);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
            crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    private static nint EnsureTargetClass()
    {
        if (_targetClass != 0) return _targetClass;
        lock (TargetClassGate)
        {
            if (_targetClass != 0) return _targetClass;
            nint cls = MacObjC.objc_allocateClassPair(MacObjC.objc_getClass("NSObject"), "SpicaTrayTarget", 0);
            if (cls == 0)
            {
                // 同进程里已有另一个服务实例注册过这个类
                _targetClass = MacObjC.objc_getClass("SpicaTrayTarget");
                return _targetClass;
            }
            MacObjC.class_addMethod(cls, MacObjC.Sel("spicaTrayClicked:"),
                (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&OnTrayClicked, "v@:@");
            MacObjC.class_addMethod(cls, MacObjC.Sel("spicaTrayMenuItem:"),
                (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&OnTrayMenuItem, "v@:@");
            MacObjC.objc_registerClassPair(cls);
            _targetClass = cls;
            return cls;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTrayClicked(nint self, nint sel, nint sender)
    {
        try
        {
            if (IconsByTarget.TryGetValue(self, out var icon)) icon.HandleClick();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] 点击处理失败：" + ex);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTrayMenuItem(nint self, nint sel, nint sender)
    {
        try
        {
            if (!IconsByTarget.TryGetValue(self, out var icon)) return;
            var actions = icon._activeMenuActions;
            if (actions is null || sender == 0) return;
            long tag = (long)MacObjC.MsgNintRet(sender, MacObjC.Sel("tag"));
            if ((ulong)tag < (ulong)actions.Count) actions[(int)tag]?.Invoke();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] 菜单动作失败：" + ex);
        }
    }
}
