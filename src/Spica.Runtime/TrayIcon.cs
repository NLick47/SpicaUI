using System;
using System.Collections.Generic;
using Spica.Abstractions;

namespace Spica.Runtime;

/// <summary>按系统请求的像素尺寸绘制托盘图标；返回的像素按行主序排列。</summary>
public delegate TrayIconImage TrayIconPainter(int pixelSize);

public enum TrayNotificationKind
{
    None = 0,
    Info = 1,
    Warning = 2,
    Error = 3,
}

/// <summary>托盘图标位图：每像素一个 RGBA 颜色，数组长度至少为 Width * Height。</summary>
public readonly struct TrayIconImage
{
    public int Width { get; }
    public int Height { get; }
    public ReadOnlyMemory<Color> Pixels { get; }

    public TrayIconImage(int width, int height, ReadOnlyMemory<Color> pixels)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (pixels.Length < width * height)
            throw new ArgumentException("像素数量少于宽高乘积", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels;
    }
}

/// <summary>托盘右键菜单项。平台实现负责把它翻译成系统菜单，Label 里的下划线等字符按字面显示。</summary>
public readonly struct TrayMenuEntry
{
    public readonly string Label;
    public readonly Action? Action;
    public readonly bool Enabled;
    public readonly bool Checked;
    public readonly bool IsSeparator;
    public readonly bool Default;
    public readonly ReadOnlyMemory<TrayMenuEntry> Submenu;

    private TrayMenuEntry(string label, Action? action, bool enabled, bool isChecked,
        bool separator, bool isDefault, ReadOnlyMemory<TrayMenuEntry> submenu)
    {
        Label = label;
        Action = action;
        Enabled = enabled;
        Checked = isChecked;
        IsSeparator = separator;
        Default = isDefault;
        Submenu = submenu;
    }

    public static TrayMenuEntry Item(string label, Action? action = null, bool enabled = true,
        ReadOnlyMemory<TrayMenuEntry> submenu = default, bool isDefault = false)
        => new(label ?? "", action, enabled, false, false, isDefault, submenu);

    public static TrayMenuEntry Check(string label, bool isChecked, Action? action = null, bool enabled = true)
        => new(label ?? "", action, enabled, isChecked, false, false, default);

    public static TrayMenuEntry Separator() => new("", null, false, false, true, false, default);
}

public sealed class TrayIconOptions
{
    /// <summary>鼠标悬停时显示的提示文字。</summary>
    public string ToolTip { get; init; } = "";

    /// <summary>固定图标；系统需要其他尺寸时会缩放。</summary>
    public TrayIconImage? Icon { get; init; }

    /// <summary>自定义图标绘制器；优先于 Icon，按系统小图标尺寸调用。</summary>
    public TrayIconPainter? IconPainter { get; init; }

    /// <summary>右键菜单构建器；打开菜单前调用，返回当次要显示的菜单项（使用平台原生菜单）。</summary>
    public Func<IReadOnlyList<TrayMenuEntry>>? MenuProvider { get; init; }

    /// <summary>自定义右键菜单回调，参数为屏幕像素坐标。设置后由应用自行绘制菜单，优先于 MenuProvider。</summary>
    public Action<int, int>? ContextMenuRequested { get; init; }

    /// <summary>左键单击（或激活托盘通知）时调用。</summary>
    public Action? Activated { get; init; }
}

/// <summary>系统托盘图标。回调在主线程、窗口事件抽取期间触发，回调里只应登记动作，不要直接重入窗口操作。</summary>
public interface ITrayIcon : IDisposable
{
    bool Visible { get; set; }

    void SetToolTip(string text);

    void SetIcon(TrayIconImage image);

    void SetIconPainter(TrayIconPainter? painter);

    void SetMenuProvider(Func<IReadOnlyList<TrayMenuEntry>>? provider);

    void SetContextMenuRequested(Action<int, int>? handler);

    void ShowNotification(string title, string message, TrayNotificationKind kind = TrayNotificationKind.Info);

    /// <summary>收起当前托盘气泡通知（系统通知中心里的历史记录由系统管理）。</summary>
    void HideNotification() { }
}
