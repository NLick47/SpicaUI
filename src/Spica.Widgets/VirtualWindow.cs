using System;

using Spica.Runtime;
namespace Spica.Widgets;

public struct VirtualWindow
{
    private int _lastFirst;
    private int _lastLast;
    private int _lastCount;
    private ulong _lastVersion;

    public int RowHeight { get; }
    public int Overscan { get; }

    public VirtualWindow(int rowHeight, int overscan = 4)
    {
        RowHeight = Math.Max(1, rowHeight);
        Overscan = Math.Max(0, overscan);
        _lastFirst = -1;
        _lastLast = -1;
        _lastCount = -1;
        _lastVersion = ulong.MaxValue;
    }

    public readonly (int First, int Last) Range(float scrollY, float viewportHeight, int count)
    {
        if (count <= 0) return (0, 0);

        float maxScroll = MathF.Max(0f, count * (float)RowHeight - viewportHeight);
        float y = Math.Clamp(scrollY, 0f, maxScroll);

        int first = (int)(y / RowHeight) - Overscan;
        first = Math.Clamp(first, 0, count);

        int span = (int)MathF.Ceiling(MathF.Max(0f, viewportHeight) / RowHeight) + 1;
        int last = first + span + Overscan * 2;
        last = Math.Clamp(last, first, count);
        return (first, last);
    }

    public bool Poll(float scrollY, float viewportHeight, int count, ulong version, out int first, out int last)
    {
        (first, last) = Range(scrollY, viewportHeight, count);
        if (_lastFirst == first && _lastLast == last && _lastCount == count && _lastVersion == version)
            return false;

        _lastFirst = first;
        _lastLast = last;
        _lastCount = count;
        _lastVersion = version;
        return true;
    }

    public void Invalidate()
    {
        _lastFirst = -1;
        _lastLast = -1;
        _lastCount = -1;
        _lastVersion = ulong.MaxValue;
    }
}
