using System;

namespace Spica.Runtime;

public enum CursorShape
{
    Arrow,
    IBeam,
    Hand,
    ResizeH,
    ResizeV,
    Crosshair,
}

public enum ColorScheme
{
    Unknown = 0,
    Light = 1,
    Dark = 2,
}

public interface ICursorService
{
    void SetCursor(CursorShape shape);
}

public interface IClipboardService
{
    bool TryGetClipboardText(out string text);
    void SetClipboardText(string text);
}

public interface ISystemAppearanceService
{
    ColorScheme ColorScheme { get; }
    bool ReduceMotion { get; }
}

public interface IPlatformServices : ICursorService, IClipboardService, ISystemAppearanceService
{
}

public sealed class NullPlatformServices : IPlatformServices
{
    public static NullPlatformServices Instance { get; } = new();

    public void SetCursor(CursorShape shape) { }
    public bool TryGetClipboardText(out string text) { text = string.Empty; return false; }
    public void SetClipboardText(string text) { }
    public ColorScheme ColorScheme => ColorScheme.Unknown;
    public bool ReduceMotion => false;
}
