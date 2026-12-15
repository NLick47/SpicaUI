using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public struct TextRun
{
    public string Text;
    public Rect Bounds;
    public int Start;
    public int Length;
    public float LineHeight;
}

public sealed class TextLayer
{
    private TextRun[] _runs = new TextRun[256];
    private int _count;

    public int Count => _count;
    public int Capacity => _runs.Length;
    public ReadOnlySpan<TextRun> Runs => _runs.AsSpan(0, _count);

    public void Clear()
    {
        if (_count > 0) Array.Clear(_runs, 0, _count);
        _count = 0;
    }

    public void Add(string text, in Rect bounds, int start, int length, float lineHeight)
    {
        if (length <= 0) return;
        if (_count >= _runs.Length)
        {
            Array.Resize(ref _runs, _runs.Length * 2);
        }
        _runs[_count++] = new TextRun
        {
            Text = text,
            Bounds = bounds,
            Start = start,
            Length = length,
            LineHeight = lineHeight,
        };
    }

    public bool HitTest(float x, float y, out int runIndex, out int charOffset)
    {
        runIndex = -1;
        charOffset = 0;

        for (int i = _count - 1; i >= 0; i--)
        {
            ref readonly var run = ref _runs[i];
            if (!run.Bounds.Contains(x, y)) continue;

            runIndex = i;
            int line = (int)((y - run.Bounds.Y) / Math.Max(1f, run.LineHeight));
            charOffset = line >= 0 ? line : 0;
            return true;
        }
        return false;
    }
}

public sealed class TextSelectionState
{
    public bool Active;
    public int AnchorRun, AnchorChar;
    public int FocusRun, FocusChar;

    public void Clear()
    {
        Active = false;
        AnchorRun = AnchorChar = FocusRun = FocusChar = 0;
    }

    public void Begin(int run, int ch)
    {
        Active = true;
        AnchorRun = FocusRun = run;
        AnchorChar = FocusChar = ch;
    }

    public void Extend(int run, int ch)
    {
        FocusRun = run;
        FocusChar = ch;
    }

    public bool IsSelected(int runIndex, int charIndex)
    {
        if (!Active) return false;
        int a = AnchorRun, b = FocusRun;
        int ac = AnchorChar, bc = FocusChar;
        if (a > b || (a == b && ac > bc))
        {
            (a, b) = (b, a);
            (ac, bc) = (bc, ac);
        }
        if (runIndex < a || runIndex > b) return false;
        if (runIndex == a && charIndex < ac) return false;
        if (runIndex == b && charIndex >= bc) return false;
        return true;
    }
}
