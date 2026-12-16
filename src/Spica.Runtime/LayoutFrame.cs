using Spica.Abstractions;

namespace Spica.Runtime;

public struct LayoutFrame
{
    public Rect Content;
    public float CursorX;
    public float CursorY;
    public float Gap;
    public bool IsRow;
    public float MaxChildW;
    public float MaxChildH;

    public float MinW;
    public float MaxW;
    public float MinH;
    public float MaxH;

    public float FixedMain;
    public float GrowTotal;
    public int GrowCount;

    public bool Wrap;
    public float WrapGapY;
    public float RowHeight;
}
