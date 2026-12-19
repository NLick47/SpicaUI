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
// 左键走 Activated，没有 Activated 时左键与右键都弹出菜单（macOS 菜单栏应用习惯）。
internal sealed unsafe class MacTrayIcon : ITrayStatusBar
{
    private const ulong EventMaskLeftMouseUp = 1UL << 2;
    private const ulong EventMaskRightMouseUp = 1UL << 4;
    private const ulong ModifierControl = 1UL << 18;

    private const ulong EventTypeRightMouseDown = 3;
    private const ulong EventTypeRightMouseUp = 4;

    private const float IconLogicalSize = 22f;
    private const float StatusLogoSize = 17f;
    private const float StatusGlyphSize = 20f;
    // 悬停控制条与文字状态条保持同宽，避免菜单栏其它项目左右跳动/隐藏图标闪现
    private const float StatusSlotWidth = 40f;
    private const float StatusSlotCount = 5f;
    private const float StatusControlsHeight = 22f;
    private const float StatusControlsWidth = StatusSlotWidth * StatusSlotCount;
    private const float StatusControlsPadding = 0f;
    private const float StatusSlotOffset = -1f;
    private const float StatusTextWidth = 200f;
    private const float StatusTextTargetWidth = 156f;

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidDouble(nint self, nint sel, double arg);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidUlong(nint self, nint sel, ulong arg);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern void MsgVoidIdId(nint self, nint sel, nint arg1, nint arg2);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern nint MsgIdId(nint self, nint sel, nint arg1, nint arg2);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern nint MsgFont(nint self, nint sel, double size, double weight);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern nint MsgColor(nint self, nint sel, double r, double g, double b, double a);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern MacObjC.NSSize MsgSizeRet(nint self, nint sel);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern nint MsgIdArg(nint self, nint sel, nint arg);

    [DllImport(MacObjC.Lib, EntryPoint = "objc_msgSend")]
    private static extern void MsgAddAttribute(nint self, nint sel, nint name, nint value,
        nuint location, nuint length);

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
    private readonly TrayStatusBarOptions? _statusBar;
    private TrayStatusBarState _statusState;
    private bool _hasStatusState;
    private bool _hovered;
    private Rect _hoverBounds;
    private bool _hasHoverBounds;
    private long _lastHoverPoll;
    private nint _logoImage;
    private readonly Dictionary<long, nint> _controlImages = new();
    private int _hoveredSlot = 5;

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
        _statusBar = options.StatusBar;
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

            // 状态栏模式用可变长度（文字/悬停控制图标自适应）；普通托盘用 NSSquareStatusItemLength = -2
            double itemLength = _statusBar is not null ? -1.0 : -2.0;
            _statusItem = MacObjC.MsgDoubleArg(bar, MacObjC.Sel("statusItemWithLength:"), itemLength);
            if (_statusItem == 0) return false;
            MacObjC.Msg(_statusItem, MacObjC.Sel("retain"));

            _button = MacObjC.Msg(_statusItem, MacObjC.Sel("button"));
            if (_button == 0) return false;
            MacObjC.MsgVoid(_button, MacObjC.Sel("setTarget:"), _target);
            MacObjC.MsgVoid(_button, MacObjC.Sel("setAction:"), MacObjC.Sel("spicaTrayClicked:"));
            // 默认只响应左键抬起，显式加上右键抬起，右键才能走我们自己的菜单/回调
            MacObjC.MsgUlongArg(_button, MacObjC.Sel("sendActionOn:"), EventMaskLeftMouseUp | EventMaskRightMouseUp);

            ApplyToolTip();
            if (_statusBar is not null)
            {
                // 文字 + 右侧 Logo：NSImageRight = 3
                MsgVoidUlong(_button, MacObjC.Sel("setImagePosition:"), 3);
            }
            else
            {
                ApplyIcon();
            }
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
        if (_statusBar is null) ApplyIcon();
        else ApplyStatusDisplay();
    }

    public void SetStatusBar(in TrayStatusBarState state)
    {
        if (_disposed || _statusBar is null) return;
        PollStatusHover();
        if (_hasStatusState && _statusState.Equals(state)) return;
        _statusState = state;
        _hasStatusState = true;
        ApplyStatusDisplay();
    }

    private void PollStatusHover(bool force = false)
    {
        if (_statusBar is null || _disposed || _statusItem == 0 || _button == 0) return;
        long now = Environment.TickCount64;
        if (!force && now - _lastHoverPoll < 25) return;
        _lastHoverPoll = now;

        bool over = false;
        if (_visible && TryGetIconBounds(out Rect bounds) && bounds.W >= 20f && bounds.Y < 80f)
        {
            // 悬停态宽度会比文字态窄：记住文字态的命中区，避免鼠标在左侧文字区时来回抖动
            if (!_hovered)
            {
                _hoverBounds = bounds;
                _hasHoverBounds = true;
            }
            Rect hit = _hovered && _hasHoverBounds ? _hoverBounds : bounds;
            GetMouseLocation(out int mx, out int my);
            over = hit.Contains(mx, my);
        }
        int slot = over ? StatusSlotAtCursor() : 5;
        if (over == _hovered && slot == _hoveredSlot) return;
        _hovered = over;
        _hoveredSlot = slot;
        ApplyStatusDisplay();
    }

    private void ApplyStatusDisplay()
    {
        if (_disposed || _button == 0 || _statusBar is null) return;
        nint pool = MacObjC.PushPool();
        try
        {
            if (_hovered)
            {
                SetStatusTitle("", new Color(255, 255, 255));
                nint controls = EnsureStatusControls();
                MsgVoidUlong(_button, MacObjC.Sel("setImagePosition:"), 1); // NSImageOnly
                if (controls != 0) MacObjC.MsgVoid(_button, MacObjC.Sel("setImage:"), controls);
                MsgVoidDouble(_statusItem, MacObjC.Sel("setLength:"), StatusTextWidth);
            }
            else
            {
                string text = _hasStatusState ? _statusState.Text ?? "" : "Spica-Kg";
                Color color = _hasStatusState ? _statusState.TextColor : new Color(95, 212, 255);
                SetStatusTitle(text, color, StatusTextTargetWidth,
                    _hasStatusState ? _statusState.Spans : default);
                nint logo = EnsureStatusLogo();
                // 歌词长度变化时状态项宽度保持固定，文字补到固定宽度，避免整条菜单栏左右跳动
                MsgVoidUlong(_button, MacObjC.Sel("setAlignment:"), 0); // NSTextAlignmentLeft
                MsgVoidUlong(_button, MacObjC.Sel("setImagePosition:"), 3); // NSImageRight
                if (logo != 0) MacObjC.MsgVoid(_button, MacObjC.Sel("setImage:"), logo);
                MsgVoidDouble(_statusItem, MacObjC.Sel("setLength:"), StatusTextWidth);
            }
        }
        finally
        {
            MacObjC.PopPool(pool);
        }
    }

    private void SetStatusTitle(string text, in Color color, float targetWidth = 0f,
        ReadOnlyMemory<TrayTextSpan> spans = default)
    {
        nint dict = 0, attr = 0;
        nint pool = MacObjC.PushPool();
        try
        {
            nint font = MsgFont(MacObjC.objc_getClass("NSFont"),
                MacObjC.Sel("systemFontOfSize:weight:"), 13.0, 0.3);
            nint nsColor = MsgColor(MacObjC.objc_getClass("NSColor"),
                MacObjC.Sel("colorWithSRGBRed:green:blue:alpha:"),
                color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);
            dict = MacObjC.Msg(MacObjC.Msg(MacObjC.objc_getClass("NSMutableDictionary"),
                MacObjC.Sel("alloc")), MacObjC.Sel("init"));
            if (font != 0)
                MsgVoidIdId(dict, MacObjC.Sel("setObject:forKey:"), font, MacObjC.StringFrom("NSFont"));
            if (nsColor != 0)
                MsgVoidIdId(dict, MacObjC.Sel("setObject:forKey:"), nsColor, MacObjC.StringFrom("NSColor"));

            string drawText = text;
            float kern = 0f;
            if (targetWidth > 0f && text.Length > 0)
            {
                nint measured = MsgIdId(MacObjC.Msg(MacObjC.objc_getClass("NSAttributedString"),
                        MacObjC.Sel("alloc")), MacObjC.Sel("initWithString:attributes:"),
                    MacObjC.StringFrom(text), dict);
                float textWidth = measured != 0 ? (float)MsgSizeRet(measured, MacObjC.Sel("size")).W : 0f;
                if (measured != 0) MacObjC.Release(measured);
                float extra = targetWidth - textWidth;
                if (extra > 0.05f)
                {
                    nint space = MsgIdId(MacObjC.Msg(MacObjC.objc_getClass("NSAttributedString"),
                            MacObjC.Sel("alloc")), MacObjC.Sel("initWithString:attributes:"),
                        MacObjC.StringFrom(" "), dict);
                    float spaceWidth = space != 0 ? (float)MsgSizeRet(space, MacObjC.Sel("size")).W : 0f;
                    if (space != 0) MacObjC.Release(space);
                    if (spaceWidth > 0.1f)
                    {
                        int spaces = Math.Max(1, (int)MathF.Floor(extra / spaceWidth));
                        kern = extra - spaces * spaceWidth;
                        drawText = text + new string(' ', spaces);
                    }
                }
            }

            nint mutableCls = MacObjC.objc_getClass("NSMutableAttributedString");
            attr = MsgIdId(MacObjC.Msg(mutableCls, MacObjC.Sel("alloc")),
                MacObjC.Sel("initWithString:attributes:"), MacObjC.StringFrom(drawText), dict);
            int attrLength = attr != 0 ? (int)MacObjC.MsgUlong(attr, MacObjC.Sel("length")) : 0;
            if (attr != 0 && attrLength > 0 && MathF.Abs(kern) > 0.01f && drawText[^1] == ' ')
            {
                nint number = MacObjC.MsgDoubleArg(MacObjC.objc_getClass("NSNumber"),
                    MacObjC.Sel("numberWithDouble:"), kern);
                if (number != 0)
                {
                    MsgAddAttribute(attr, MacObjC.Sel("addAttribute:value:range:"),
                        MacObjC.StringFrom("NSKern"), number, (nuint)(attrLength - 1), 1);
                }
            }
            if (attr != 0 && attrLength > 0 && !spans.IsEmpty)
            {
                // 通用分段着色：只按范围覆盖颜色，不关心分段语义
                ReadOnlySpan<TrayTextSpan> runs = spans.Span;
                for (int i = 0; i < runs.Length; i++)
                {
                    int start = Math.Clamp(runs[i].Start, 0, attrLength);
                    int length = Math.Clamp(runs[i].Length, 0, attrLength - start);
                    if (length == 0) continue;
                    nint runColor = MakeNSColor(runs[i].Color);
                    MsgAddAttribute(attr, MacObjC.Sel("addAttribute:value:range:"),
                        MacObjC.StringFrom("NSColor"), runColor, (nuint)start, (nuint)length);
                }
            }
            if (attr != 0) MacObjC.MsgVoid(_button, MacObjC.Sel("setAttributedTitle:"), attr);
        }
        finally
        {
            if (attr != 0) MacObjC.Release(attr);
            if (dict != 0) MacObjC.Release(dict);
            MacObjC.PopPool(pool);
        }
    }

    private static nint MakeNSColor(in Color color)
        => MsgColor(MacObjC.objc_getClass("NSColor"),
            MacObjC.Sel("colorWithSRGBRed:green:blue:alpha:"),
            color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);

    private nint EnsureStatusLogo()
    {
        if (_logoImage != 0) return _logoImage;
        var painter = _statusBar?.IconPainter ?? _iconPainter;
        if (painter is null) return 0;
        _logoImage = BuildImage(painter, null, StatusLogoSize, template: true);
        return _logoImage;
    }

    private long StatusControlKey(int slot)
    {
        long key = 0;
        var buttons = _hasStatusState ? _statusState.Buttons : null;
        int count = Math.Min(buttons?.Length ?? 0, 4);
        for (int i = 0; i < count; i++)
            key |= ((long)((int)buttons![i].Icon + 1) & 0xFFFF) << (i * 16);
        return (key << 3) | (long)(uint)slot;
    }

    private nint EnsureStatusControls()
    {
        int slot = _hoveredSlot is >= 0 and < 5 ? _hoveredSlot : 5;
        long key = StatusControlKey(slot);
        if (_controlImages.TryGetValue(key, out nint existing) && existing != 0) return existing;
        nint image = BuildStatusControlsImage(slot);
        if (image != 0) _controlImages[key] = image;
        return image;
    }

    private nint BuildStatusControlsImage(int hoverSlot)
    {
        nint nsImage = MacObjC.MsgSizeArg(
            MacObjC.Msg(MacObjC.objc_getClass("NSImage"), MacObjC.Sel("alloc")),
            MacObjC.Sel("initWithSize:"),
            new MacObjC.NSSize { W = StatusControlsWidth, H = StatusControlsHeight });
        if (nsImage == 0) return 0;

        var buttons = _hasStatusState ? _statusState.Buttons : null;
        int buttonCount = Math.Min(buttons?.Length ?? 0, 4);
        bool any = false;
        for (int scale = 1; scale <= 3; scale++)
        {
            int pw = (int)MathF.Round(StatusControlsWidth * scale);
            int ph = (int)MathF.Round(StatusControlsHeight * scale);
            var pixels = new Color[pw * ph];
            if (hoverSlot >= 0 && hoverSlot < 5) DrawStatusSlotHighlight(pixels, pw, ph, scale, hoverSlot);
            for (int i = 0; i < buttonCount; i++)
                DrawStatusGlyph(pixels, pw, ph, scale, buttons![i].Icon, i, StatusGlyphSize);
            DrawStatusLogo(pixels, pw, ph, scale, 4);
            if (AddPngRepresentation(nsImage, new TrayIconImage(pw, ph, pixels),
                    StatusControlsWidth, StatusControlsHeight))
                any = true;
        }
        if (!any)
        {
            MacObjC.Release(nsImage);
            return 0;
        }
        MacObjC.MsgVoidBool(nsImage, MacObjC.Sel("setTemplate:"), true);
        return nsImage;
    }

    private static void DrawStatusSlotHighlight(Color[] dst, int width, int height, int scale, int slot)
    {
        float cx = (StatusSlotOffset + (slot + 0.5f) * StatusSlotWidth) * scale;
        float cy = StatusControlsHeight * 0.5f * scale;
        float halfW = 15f * scale;
        float halfH = 10f * scale;
        float radius = 5f * scale;
        int x0 = Math.Max(0, (int)MathF.Floor(cx - halfW - 1));
        int x1 = Math.Min(width - 1, (int)MathF.Ceiling(cx + halfW + 1));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - halfH - 1));
        int y1 = Math.Min(height - 1, (int)MathF.Ceiling(cy + halfH + 1));
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float px = MathF.Abs(x + 0.5f - cx) - (halfW - radius);
                float py = MathF.Abs(y + 0.5f - cy) - (halfH - radius);
                float ox = MathF.Max(px, 0f), oy = MathF.Max(py, 0f);
                float dist = MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(px, py), 0f) - radius;
                float a = Math.Clamp(0.5f - dist, 0f, 1f) * (44f / 255f);
                if (a <= 0f) continue;
                byte alpha = (byte)Math.Clamp(a * 255f + 0.5f, 0, 255);
                var old = dst[y * width + x];
                dst[y * width + x] = new Color(0, 0, 0, Math.Max(old.A, alpha));
            }
        }
    }

    private static void DrawStatusGlyph(Color[] dst, int width, int height, int scale, IconId icon,
        int slot, float logicalSize)
    {
        int px = Math.Max(2, (int)MathF.Round(logicalSize * scale));
        if (px > 128) return;
        int x0 = (int)MathF.Round((StatusSlotOffset + (slot + 0.5f) * StatusSlotWidth) * scale - px * 0.5f);
        int y0 = (int)MathF.Round(StatusControlsHeight * 0.5f * scale - px * 0.5f);
        if (icon is IconId.Previous or IconId.Next or IconId.Play or IconId.Pause)
        {
            float unit = IconGeometry.Grid / px;
            for (int py = 0; py < px; py++)
            {
                int dy = y0 + py;
                if ((uint)dy >= (uint)height) continue;
                float gy = (py + 0.5f) * unit;
                for (int pxi = 0; pxi < px; pxi++)
                {
                    int dx = x0 + pxi;
                    if ((uint)dx >= (uint)width) continue;
                    float gx = (pxi + 0.5f) * unit;
                    float a = StatusOutlineAlpha(icon, gx, gy, unit);
                    if (a <= 0f) continue;
                    byte alpha = (byte)Math.Clamp(a * 255f + 0.5f, 0f, 255f);
                    if (alpha == 0) continue;
                    var old = dst[dy * width + dx];
                    dst[dy * width + dx] = new Color(0, 0, 0, Math.Max(old.A, alpha));
                }
            }
            return;
        }
        Span<byte> mask = stackalloc byte[px * px];
        IconGeometry.Rasterize(icon, px, mask);
        BlendAlpha(dst, width, height, x0, y0, px, px, mask);
    }

    // QQ 音乐状态栏式线性图标：上一首/播放/下一首为空心三角，暂停为两条圆角竖条。
    private static float StatusOutlineAlpha(IconId icon, float x, float y, float unit)
    {
        const float HalfStroke = 1.05f;
        float d;
        switch (icon)
        {
            case IconId.Play:
                d = MathF.Min(SegmentDistance(x, y, 8.2f, 4.8f, 8.2f, 19.2f),
                    MathF.Min(SegmentDistance(x, y, 8.2f, 19.2f, 19.0f, 12f),
                        SegmentDistance(x, y, 19.0f, 12f, 8.2f, 4.8f)));
                break;
            case IconId.Previous:
                d = MathF.Min(SegmentDistance(x, y, 5.4f, 5.2f, 5.4f, 18.8f),
                    MathF.Min(SegmentDistance(x, y, 17.6f, 5.2f, 17.6f, 18.8f),
                        MathF.Min(SegmentDistance(x, y, 17.6f, 18.8f, 8.2f, 12f),
                            SegmentDistance(x, y, 8.2f, 12f, 17.6f, 5.2f))));
                break;
            case IconId.Next:
                d = MathF.Min(SegmentDistance(x, y, 18.6f, 5.2f, 18.6f, 18.8f),
                    MathF.Min(SegmentDistance(x, y, 6.4f, 5.2f, 6.4f, 18.8f),
                        MathF.Min(SegmentDistance(x, y, 6.4f, 18.8f, 15.8f, 12f),
                            SegmentDistance(x, y, 15.8f, 12f, 6.4f, 5.2f))));
                break;
            case IconId.Pause:
                float bars = MathF.Min(
                    SegmentDistance(x, y, 8.6f, 5.8f, 8.6f, 18.2f),
                    SegmentDistance(x, y, 15.4f, 5.8f, 15.4f, 18.2f));
                return Math.Clamp(0.5f + (1.55f - bars) / unit, 0f, 1f);
            default:
                return 0f;
        }
        return Math.Clamp(0.5f + (HalfStroke - d) / unit, 0f, 1f);
    }

    private static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float lenSq = dx * dx + dy * dy;
        float t = lenSq > 0.000001f ? Math.Clamp(((px - ax) * dx + (py - ay) * dy) / lenSq, 0f, 1f) : 0f;
        float ex = px - (ax + dx * t), ey = py - (ay + dy * t);
        return MathF.Sqrt(ex * ex + ey * ey);
    }

    private void DrawStatusLogo(Color[] dst, int width, int height, int scale, int slot)
    {
        var painter = _statusBar?.IconPainter ?? _iconPainter;
        if (painter is null) return;
        int px = Math.Max(2, (int)MathF.Round(StatusLogoSize * scale));
        TrayIconImage? logo;
        try { logo = painter(px); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[tray] logo painter: " + ex.Message);
            return;
        }
        if (logo is not { } image || image.Width <= 0 || image.Height <= 0) return;
        var src = image.Pixels.Span;
        int x0 = (int)MathF.Round((StatusSlotOffset + (slot + 0.5f) * StatusSlotWidth) * scale - image.Width * 0.5f);
        int y0 = (int)MathF.Round(StatusControlsHeight * 0.5f * scale - image.Height * 0.5f);
        for (int y = 0; y < image.Height; y++)
        {
            int dy = y0 + y;
            if ((uint)dy >= (uint)height) continue;
            for (int x = 0; x < image.Width; x++)
            {
                int dx = x0 + x;
                if ((uint)dx >= (uint)width) continue;
                byte a = src[y * image.Width + x].A;
                if (a == 0) continue;
                var old = dst[dy * width + dx];
                byte max = Math.Max(old.A, a);
                dst[dy * width + dx] = new Color(0, 0, 0, max);
            }
        }
    }

    private static void BlendAlpha(Color[] dst, int width, int height, int x0, int y0, int sw, int sh,
        ReadOnlySpan<byte> alpha)
    {
        for (int y = 0; y < sh; y++)
        {
            int dy = y0 + y;
            if ((uint)dy >= (uint)height) continue;
            for (int x = 0; x < sw; x++)
            {
                byte a = alpha[y * sw + x];
                if (a == 0) continue;
                int dx = x0 + x;
                if ((uint)dx >= (uint)width) continue;
                var old = dst[dy * width + dx];
                byte max = Math.Max(old.A, a);
                dst[dy * width + dx] = new Color(0, 0, 0, max);
            }
        }
    }

    private int StatusSlotAtCursor()
    {
        if (!TryGetIconBounds(out var bounds)) return 4;
        GetMouseLocation(out int mx, out int my);
        // 状态项与悬停控制图同宽，图像左起点就是状态项左边缘
        float imageLeft = bounds.Left + StatusControlsPadding;
        float imageX = mx - imageLeft - StatusSlotOffset;
        if (imageX < 0f || imageX >= StatusControlsWidth) return 4;
        int slot = (int)(imageX / StatusSlotWidth);
        return Math.Clamp(slot, 0, (int)StatusSlotCount - 1);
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
        if (_logoImage != 0)
        {
            MacObjC.Release(_logoImage);
            _logoImage = 0;
        }
        foreach (nint controlImage in _controlImages.Values)
        {
            if (controlImage != 0) MacObjC.Release(controlImage);
        }
        _controlImages.Clear();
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
        if (_disposed || _button == 0 || _statusBar is not null) return;
        nint image = BuildImage(_iconPainter, _fixedIcon, IconLogicalSize, _iconPainter is not null);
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
        if (_statusBar is { } bar)
        {
            PollStatusHover(force: true);
            int slot = StatusSlotAtCursor();
            var buttons = _hasStatusState ? _statusState.Buttons : null;
            Action? action = buttons is not null && (uint)slot < (uint)buttons.Length
                ? buttons[slot].Action
                : bar.Activated;
            Invoke(action);
            return;
        }
        if (_activated is not null)
        {
            Invoke(_activated);
            return;
        }
        // 没有左键动作时按 macOS 菜单栏应用的习惯，左键直接弹出面板
        ShowContextMenu();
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

            nint title = MacObjC.StringFrom(entry.Label);
            nint key = MacObjC.StringFrom(entry.Default ? "\r" : "");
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

    private static nint BuildImage(TrayIconPainter? painter, TrayIconImage? fixedIcon, float logicalSize,
        bool template = false)
    {
        nint pool = MacObjC.PushPool();
        try
        {
            nint nsImageClass = MacObjC.objc_getClass("NSImage");
            if (painter is not null)
            {
                nint image = MacObjC.MsgSizeArg(MacObjC.Msg(nsImageClass, MacObjC.Sel("alloc")),
                    MacObjC.Sel("initWithSize:"), new MacObjC.NSSize { W = logicalSize, H = logicalSize });
                if (image == 0) return 0;
                bool any = false;
                for (int scale = 1; scale <= 3; scale++)
                {
                    int px = (int)MathF.Round(logicalSize * scale);
                    TrayIconImage rendered;
                    try { rendered = painter(px); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("[tray] icon painter: " + ex.Message);
                        continue;
                    }
                    if (AddPngRepresentation(image, rendered, logicalSize, logicalSize)) any = true;
                }
                if (any)
                {
                    if (template) MacObjC.MsgVoidBool(image, MacObjC.Sel("setTemplate:"), true);
                    return image;
                }
                MacObjC.Release(image);
            }
            if (fixedIcon is { } icon)
            {
                float size = Math.Clamp(icon.Width, 12f, logicalSize);
                nint image = MacObjC.MsgSizeArg(MacObjC.Msg(nsImageClass, MacObjC.Sel("alloc")),
                    MacObjC.Sel("initWithSize:"), new MacObjC.NSSize { W = size, H = size });
                if (image == 0) return 0;
                if (AddPngRepresentation(image, icon, size, size)) return image;
                MacObjC.Release(image);
            }
            return 0;
        }
        finally
        {
            MacObjC.PopPool(pool);
        }
    }

    private static bool AddPngRepresentation(nint image, TrayIconImage source, float logicalWidth,
        float logicalHeight)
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
            MacObjC.MsgVoidSize(rep, MacObjC.Sel("setSize:"), new MacObjC.NSSize { W = logicalWidth, H = logicalHeight });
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
