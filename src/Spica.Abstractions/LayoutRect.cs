namespace Spica.Abstractions;

public static class RectLayout
{
    public static Rect RightPart(in Rect outer, float width)
        => new(outer.Right - width, outer.Y, width, outer.H);

    public static Rect LeftPart(in Rect outer, float width)
        => new(outer.X, outer.Y, width, outer.H);

    public static Rect TopPart(in Rect outer, float height)
        => new(outer.X, outer.Y, outer.W, height);

    public static Rect BottomPart(in Rect outer, float height)
        => new(outer.X, outer.Bottom - height, outer.W, height);

    public static Rect Around(float cx, float cy, float width, float height)
        => new(cx - width * 0.5f, cy - height * 0.5f, width, height);

    public static Rect OnRow(float left, float centerY, float width, float height)
        => new(left, centerY - height * 0.5f, width, height);

    public static Rect RowText(in Rect row, float lead, float width)
        => new(row.X + lead, row.Y, width, row.H);
}
