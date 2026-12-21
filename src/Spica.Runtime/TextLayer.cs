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
    private struct HitLayout
    {
        public GlyphTable? Glyphs;
        public float Scale;
        public float Zoom;
        public float LetterSpacing;
        public float LineStep;
        public float TextY;
        public float AlignX;
        public float WrapWidth;
    }

    private TextRun[] _runs = new TextRun[256];
    private HitLayout[] _layouts = new HitLayout[256];
    private readonly TextLayout.Line[] _hitLines = new TextLayout.Line[256];
    private int _count;

    public int Count => _count;
    public int Capacity => _runs.Length;
    public ReadOnlySpan<TextRun> Runs => _runs.AsSpan(0, _count);

    public void Clear()
    {
        if (_count > 0)
        {
            Array.Clear(_runs, 0, _count);
            Array.Clear(_layouts, 0, _count);
        }
        _count = 0;
    }

    public void Add(string text, in Rect bounds, int start, int length, float lineHeight)
    {
        if (length <= 0) return;
        if (_count >= _runs.Length)
        {
            Array.Resize(ref _runs, _runs.Length * 2);
            Array.Resize(ref _layouts, _layouts.Length * 2);
        }
        _runs[_count] = new TextRun
        {
            Text = text,
            Bounds = bounds,
            Start = start,
            Length = length,
            LineHeight = lineHeight,
        };
        _layouts[_count] = default;
        _count++;
    }

    internal void SetHitLayout(int index, GlyphTable glyphs, float scale, float zoom,
        float letterSpacing, float lineStep, float textY, float alignX, float wrapWidth)
    {
        if ((uint)index >= (uint)_count) return;
        _layouts[index] = new HitLayout
        {
            Glyphs = glyphs,
            Scale = scale,
            Zoom = zoom,
            LetterSpacing = letterSpacing,
            LineStep = lineStep,
            TextY = textY,
            AlignX = alignX,
            WrapWidth = wrapWidth,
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
            charOffset = HitOffset(in run, in _layouts[i], x, y);
            return true;
        }
        return false;
    }

    private int HitOffset(in TextRun run, in HitLayout layout, float x, float y)
    {
        if (layout.Glyphs is null)
        {
            float t = Math.Clamp((x - run.Bounds.X) / Math.Max(1f, run.Bounds.W), 0f, 1f);
            return Math.Clamp((int)MathF.Round(t * run.Length), 0, run.Length);
        }

        int lineCount = TextLayout.Wrap(layout.Glyphs, run.Text, layout.WrapWidth,
            layout.Scale, layout.LetterSpacing, _hitLines);
        if (lineCount <= 0) return 0;

        int lineIndex = (int)MathF.Floor((y - layout.TextY) / Math.Max(1f, layout.LineStep));
        lineIndex = Math.Clamp(lineIndex, 0, lineCount - 1);
        ref readonly var line = ref _hitLines[lineIndex];
        int lineStart = Math.Clamp(line.Start, 0, run.Text.Length);
        int lineEnd = Math.Clamp(line.Start + line.Length, lineStart, run.Text.Length);

        float lineX = run.Bounds.X;
        if (layout.AlignX > 0f)
            lineX += (run.Bounds.W - line.Width * layout.Zoom) * layout.AlignX;

        var span = run.Text.AsSpan(lineStart, lineEnd - lineStart);
        float gs = layout.Scale * layout.Zoom;
        float penX = lineX;
        int i = 0;
        while (i < span.Length)
        {
            int cpStart = i;
            int cp = TextLayout.NextCodepoint(span, i, out int step);
            i += step;
            if (cp == '\r') continue;

            var font = layout.Glyphs.ResolveFor(cp);
            float glyphW = font.ResolveAdvance(cp) * gs;
            if (x <= penX + glyphW * 0.5f)
                return Math.Clamp(lineStart + cpStart, 0, run.Length);
            penX += glyphW;
            if (i < span.Length)
            {
                int next = TextLayout.PeekCodepoint(span, i);
                penX += layout.LetterSpacing + font.GetKern(cp, next) * gs;
            }
        }
        return Math.Clamp(lineEnd, 0, run.Length);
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
