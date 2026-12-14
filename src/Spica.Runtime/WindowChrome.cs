using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public enum TitleBarStyle
{
    Native = 0,
    Transparent = 1,
    Overlay = 2,
}

public readonly record struct WindowChromeOptions
{
    public TitleBarStyle TitleBar { get; init; }

    public bool KeepSystemButtons { get; init; }

    public float CornerRadius { get; init; }

    public static WindowChromeOptions Default => new()
    {
        TitleBar = TitleBarStyle.Native,
        KeepSystemButtons = true,
    };

    public static WindowChromeOptions Overlay => new()
    {
        TitleBar = TitleBarStyle.Overlay,
        KeepSystemButtons = true,
    };
}

public readonly record struct WindowChromeCapabilities
{
    public bool SupportsTransparentTitleBar { get; init; }
    public bool SupportsSystemButtons { get; init; }
    public bool SupportsOverlayContent { get; init; }
    public bool SupportsCornerRadius { get; init; }
    public bool SupportsSnapLayout { get; init; }
    public bool HasServerSideDecorations { get; init; }

    public static WindowChromeCapabilities None => default;
}

public interface IWindowChrome
{
    WindowChromeCapabilities Caps { get; }
    WindowChromeOptions Options { get; }

    float TitleBarHeight { get; }

    Rect SystemButtonRegion { get; }

    void Apply(in WindowChromeOptions options);

    void BeginFrame();

    void AddCaptionRegion(in Rect r);

    void AddInteractiveRegion(in Rect r);

    void BeginDrag(float x, float y);

    void ToggleMaximize();
}

public sealed class NullWindowChrome : IWindowChrome
{
    public static NullWindowChrome Instance { get; } = new();

    public WindowChromeCapabilities Caps => WindowChromeCapabilities.None;
    public WindowChromeOptions Options => WindowChromeOptions.Default;
    public float TitleBarHeight => 0f;
    public Rect SystemButtonRegion => default;

    public void Apply(in WindowChromeOptions options) { }
    public void BeginFrame() { }
    public void AddCaptionRegion(in Rect r) { }
    public void AddInteractiveRegion(in Rect r) { }
    public void BeginDrag(float x, float y) { }
    public void ToggleMaximize() { }
}
