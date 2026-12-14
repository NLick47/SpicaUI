using System;

namespace Spica.Abstractions;

public enum TableAlign
{
    Left,
    Center,
    Right,
}

public readonly record struct TableColumn
{
    public string Header { get; init; }

    public float Width { get; init; }

    public float Flex { get; init; }

    public TableAlign Align { get; init; }

    public float Padding { get; init; }

    public float MinTableWidth { get; init; }

    public static TableColumn Fixed(string header, float width, TableAlign align = TableAlign.Left,
        float padding = 8f)
        => new() { Header = header, Width = width, Align = align, Padding = padding };

    public static TableColumn Flexible(string header, float flex = 1f,
        TableAlign align = TableAlign.Left, float padding = 8f)
        => new() { Header = header, Width = 0f, Flex = flex, Align = align, Padding = padding };
}

public readonly record struct TableRowInfo
{
    public int Index { get; init; }

    public Rect Row { get; init; }

    public bool Hovered { get; init; }

    public bool Selected { get; init; }

    public bool Active { get; init; }

    public bool DoubleClicked { get; init; }

    public float HoverT { get; init; }

    public float PressT { get; init; }

    public int VisibleIndex { get; init; }
}
