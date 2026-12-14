using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public delegate void TableRowRenderer(ref Ui ui, TableView view, in TableRowInfo row);

public sealed class TableView
{
    public TableColumn[] Columns { get; set; } = Array.Empty<TableColumn>();

    public float RowHeight { get; set; } = 44f;

    public float BottomInset { get; set; }

    public float HeaderHeight { get; set; } = 30f;

    public int RowCount { get; set; }

    public TableRowRenderer? RowRenderer { get; set; }

    public int SelectedRow { get; set; } = -1;

    public int ActiveRow { get; set; } = -1;

    public ScrollState Scroll;

    public bool RowSeparators { get; set; } = true;

    public bool StickyHeader { get; set; } = true;

    public bool ShowScrollBar { get; set; } = true;

    // 滚动条向右探出表格区域的距离，让滚动条落在页面右侧留白里
    public float ScrollBarOutset { get; set; }

    public TextStyle? HeaderTextStyle { get; set; }

    public Color? HoverBackground { get; set; }

    public Color? SelectedBackground { get; set; }

    public Color? DividerColor { get; set; }

    public Action<int>? OnRowClicked { get; set; }

    public int InteractionId { get; set; } = unchecked((int)0x5441424C);

    private TableLayout _layout;

    public TableLayout Layout => _layout;

    public Rect ColumnRect(int index) => _layout.ColumnRect(index);

    public float ContentHeight => RowCount * RowHeight;

    public void EnsureVisible(int rowIndex, float viewportHeight)
    {
        if (RowHeight <= 0f) return;
        float top = rowIndex * RowHeight;
        Scroll.EnsureVisible(top, RowHeight, viewportHeight, MathF.Max(0f, ContentHeight - viewportHeight));
    }

    internal void LayoutColumns(in Rect area, float originY)
    {
        var cols = Columns;
        int n = cols.Length;

        Span<ColumnSpec> specs = stackalloc ColumnSpec[Math.Min(n, 16)];
        for (int i = 0; i < specs.Length; i++)
        {
            var c = cols[i];
            bool visible = c.MinTableWidth <= 0f || area.W >= c.MinTableWidth;
            specs[i] = !visible ? ColumnSpec.Fixed(0f)
                : c.Width > 0f ? ColumnSpec.Fixed(c.Width) : ColumnSpec.Fill(c.Flex);
        }

        float rowH = RowHeight > 0f ? RowHeight : 44f;
        _layout = new TableLayout(new Rect(area.X, originY, area.W, 0f), specs, rowH);
    }
}
