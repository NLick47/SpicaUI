using System;
using System.Runtime.InteropServices;
using System.Text;

using Spica.Abstractions;
using Spica.Runtime;
using Spica.Native.Sdl;
namespace Spica.Platform;

public sealed unsafe class PlatformServices : IPlatformServices, IDisposable
{
    private readonly nint[] _cursors = new nint[6];
    private CursorShape _current = (CursorShape)(-1);
    // 本帧控件登记的期望光标；帧末由 ResetCursor 统一落定，没登记才回到箭头。
    private CursorShape _requested = (CursorShape)(-1);

    public PlatformServices()
    {
        _cursors[(int)CursorShape.Arrow] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorDefault);
        _cursors[(int)CursorShape.IBeam] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorText);
        _cursors[(int)CursorShape.Hand] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorPointer);
        _cursors[(int)CursorShape.ResizeH] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorEwResize);
        _cursors[(int)CursorShape.ResizeV] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorNsResize);
        _cursors[(int)CursorShape.Crosshair] = Sdl.SDL_CreateSystemCursor(Sdl.SystemCursorCrosshair);
    }

    public void SetCursor(CursorShape shape)
    {
        _requested = shape;
        Apply(shape);
    }

    // 帧末调用：本帧有控件登记过就保持登记的形状，否则回到箭头。
    // 不能在帧首重置：悬停期间每帧都会先变箭头、绘制时再变回手型，光标会一闪一闪。
    public void ResetCursor()
    {
        CursorShape shape = _requested;
        _requested = (CursorShape)(-1);
        Apply(shape >= CursorShape.Arrow ? shape : CursorShape.Arrow);
    }

    private void Apply(CursorShape shape)
    {
        if (shape == _current) return;
        _current = shape;
        nint handle = _cursors[(int)shape];
        if (handle != 0) Sdl.SDL_SetCursor(handle);
    }

    public ColorScheme ColorScheme => Sdl.SDL_GetSystemTheme() switch
    {
        1 => ColorScheme.Light,
        2 => ColorScheme.Dark,
        _ => ColorScheme.Unknown,
    };

    public bool ReduceMotion => PlatformBackends.Current.ReduceMotion;

    public ITrayIcon? CreateTrayIcon(TrayIconOptions options)
        => PlatformBackends.Current.CreateTray(options);

    /// <summary>设置系统重新激活应用（如 macOS 点击 Dock 图标）时的回调。</summary>
    public void SetReopenHandler(Action? handler)
        => PlatformBackends.Current.SetReopenHandler(handler);

    /// <summary>设置运行时应用图标（PNG 字节）。</summary>
    public void SetApplicationIcon(ReadOnlySpan<byte> png)
    {
        if (png.IsEmpty) return;
        PlatformBackends.Current.SetApplicationIcon(png);
    }

    /// <summary>包含指定屏幕点的显示器可用区域（去掉任务栏/程序坞），与窗口坐标同一坐标系。</summary>
    public Rect GetDisplayUsableBounds(int screenX, int screenY)
    {
        var point = new Sdl.Point { X = screenX, Y = screenY };
        uint display = Sdl.SDL_GetDisplayForPoint(&point);
        var rect = new Sdl.Rect();
        if (display == 0 || !Sdl.SDL_GetDisplayUsableBounds(display, &rect)) return default;
        return new Rect(rect.X, rect.Y, rect.W, rect.H);
    }

    /// <summary>包含指定屏幕点的显示器的内容缩放；查询失败返回 0。</summary>
    public float GetDisplayContentScale(int screenX, int screenY)
    {
        var point = new Sdl.Point { X = screenX, Y = screenY };
        uint display = Sdl.SDL_GetDisplayForPoint(&point);
        if (display == 0) return 0f;
        float scale = Sdl.SDL_GetDisplayContentScale(display);
        return scale > 0f ? scale : 1f;
    }

    public bool TryGetClipboardText(out string text)
    {
        text = string.Empty;
        nint p = Sdl.SDL_GetClipboardText();
        if (p == 0) return false;
        try
        {
            int len = 0;
            while (((byte*)p)[len] != 0) len++;
            if (len == 0) return false;
            text = Encoding.UTF8.GetString((byte*)p, len);
            return true;
        }
        finally
        {
            Sdl.SDL_free(p);
        }
    }

    public void SetClipboardText(string text)
    {
        int n = Encoding.UTF8.GetByteCount(text);
        byte* p = (byte*)Marshal.AllocHGlobal(n + 1);
        try
        {
            fixed (char* src = text) Encoding.UTF8.GetBytes(src, text.Length, p, n);
            p[n] = 0;
            Sdl.SDL_SetClipboardText(p);
        }
        finally
        {
            Marshal.FreeHGlobal((nint)p);
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < _cursors.Length; i++)
        {
            if (_cursors[i] != 0) { Sdl.SDL_DestroyCursor(_cursors[i]); _cursors[i] = 0; }
        }
    }
}
