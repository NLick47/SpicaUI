namespace Spica.Platform;

/// <summary>How a window is created. The defaults describe an ordinary resizable window.</summary>
public sealed record WindowOptions
{
    public string Title { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public int MinWidth { get; init; }
    public int MinHeight { get; init; }
    public bool Resizable { get; init; } = true;
    public bool Borderless { get; init; }
    public bool Transparent { get; init; }
    public bool AlwaysOnTop { get; init; }
    public bool Focusable { get; init; } = true;
    public bool Utility { get; init; }
    public bool Hidden { get; init; }
    public int? X { get; init; }
    public int? Y { get; init; }
}

/// <summary>What the system should do with a press at a window position.</summary>
public enum WindowHit
{
    Normal,
    Draggable,
}
