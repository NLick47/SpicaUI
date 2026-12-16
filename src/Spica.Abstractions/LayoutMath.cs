using System;
using System.Runtime.CompilerServices;

namespace Spica.Abstractions;

public readonly record struct ColumnSpec(float Width, float Flex)
{
    public static ColumnSpec Fixed(float width) => new(width, 0f);
    public static ColumnSpec Fill(float flex = 1f) => new(0f, flex);
}

[InlineArray(16)]
internal struct ColumnWidthBuffer
{
    private float _element;
}

public readonly struct TableLayout
{
    private readonly Rect _area;
    private readonly float _rowHeight;
    private readonly int _columnCount;
    private readonly ColumnWidthBuffer _widths;

    public TableLayout(in Rect area, ReadOnlySpan<ColumnSpec> columns, float rowHeight)
    {
        _area = area;
        _rowHeight = rowHeight;
        int n = Math.Min(columns.Length, 16);
        float fixedTotal = 0f;
        float flexTotal = 0f;
        for (int i = 0; i < n; i++)
        {
            var c = columns[i];
            if (c.Width > 0f) fixedTotal += c.Width;
            else flexTotal += MathF.Max(0f, c.Flex);
        }

        float remaining = MathF.Max(0f, area.W - fixedTotal);
        float x = area.X;
        for (int i = 0; i < n; i++)
        {
            var c = columns[i];
            float w = c.Width > 0f
                ? c.Width
                : flexTotal > 0f ? remaining * (MathF.Max(0f, c.Flex) / flexTotal) : 0f;
            _widths[i] = w;
            x += w;
        }
        _columnCount = n;
    }

    public int ColumnCount => _columnCount;

    public bool IsVisible(int index)
        => (uint)index < (uint)_columnCount && _widths[index] > 0.5f;

    public Rect ColumnRect(int index)
    {
        if ((uint)index >= (uint)_columnCount) return default;
        float x = _area.X;
        for (int i = 0; i < index; i++) x += _widths[i];
        return new Rect(x, _area.Y, _widths[index], 0f);
    }

    public Rect RowRect(int index)
        => new(_area.X, _area.Y + index * _rowHeight, _area.W, _rowHeight);

    public Rect CellRect(int row, int column)
    {
        if ((uint)column >= (uint)_columnCount) return default;
        float x = _area.X;
        for (int i = 0; i < column; i++) x += _widths[i];
        return new Rect(x, _area.Y + row * _rowHeight, _widths[column], _rowHeight);
    }

    public float ContentHeight(int rows) => rows * _rowHeight;
}

public readonly struct GridLayout
{
    private readonly Rect _area;
    private readonly int _columns;
    private readonly float _gap;
    private readonly float _cellHeight;
    private readonly float _cellWidth;

    public GridLayout(in Rect area, int columns, float gap, float cellHeight)
    {
        _area = area;
        _columns = Math.Max(1, columns);
        _gap = gap;
        _cellHeight = cellHeight;
        _cellWidth = MathF.Max(0f, (area.W - gap * (_columns - 1)) / _columns);
    }

    public int Columns => _columns;

    public float CellWidth => _cellWidth;

    public float CellHeight => _cellHeight;

    public Rect Cell(int index)
    {
        int col = index % _columns;
        int row = index / _columns;
        return new Rect(_area.X + col * (_cellWidth + _gap), _area.Y + row * (_cellHeight + _gap),
            _cellWidth, _cellHeight);
    }

    public int Rows(int count) => count <= 0 ? 0 : (count + _columns - 1) / _columns;

    public float ContentHeight(int count)
    {
        int rows = Rows(count);
        return rows * _cellHeight + Math.Max(0, rows - 1) * _gap;
    }

    public Rect Cell(int index, ReadOnlySpan<float> rowHeights)
    {
        int col = index % _columns;
        int row = index / _columns;
        float y = _area.Y;
        for (int r = 0; r < row; r++)
        {
            float rh = r < rowHeights.Length ? rowHeights[r] : _cellHeight;
            y += rh + _gap;
        }
        float h = row < rowHeights.Length ? rowHeights[row] : _cellHeight;
        return new Rect(_area.X + col * (_cellWidth + _gap), y, _cellWidth, h);
    }

    public float ContentHeight(ReadOnlySpan<float> rowHeights)
    {
        float total = 0f;
        for (int r = 0; r < rowHeights.Length; r++)
        {
            if (r > 0) total += _gap;
            total += rowHeights[r];
        }
        return total;
    }

    public static int FitColumns(float width, float minCell, float gap, int maxColumns)
        => Math.Clamp((int)((width + gap) / (minCell + gap)), 1, maxColumns);
}
