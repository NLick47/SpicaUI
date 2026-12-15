using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class TextLayout
{
    public struct Line
    {
        public int Start;
        public int Length;
        public float Width;
    }

    public static int Wrap(GlyphTable glyphs, ReadOnlySpan<char> text, float maxWidth,
        float scale, float letterSpacing, Span<Line> lines)
    {
        if (lines.IsEmpty) return 0;

        int lineCount = 0;
        int lineStart = 0;
        float penX = 0f;
        int lastBreak = -1;
        float widthAtBreak = 0f;
        int prevChar = 0;
        int i = 0;

        while (i < text.Length)
        {
            int start = i;
            int cp = NextCodepoint(text, i, out int step);
            int next = i + step;

            if (cp == '\n')
            {
                if (lineCount < lines.Length)
                    lines[lineCount++] = new Line { Start = lineStart, Length = start - lineStart, Width = penX };
                lineStart = next;
                i = next;
                penX = 0f;
                lastBreak = -1;
                prevChar = 0;
                continue;
            }

            var font = glyphs.ResolveFor(cp);
            float adv = font.ResolveAdvance(cp) * scale;
            // 字距加在字形之间，加在末尾会让行宽虚胖、对齐偏左
            if (start > lineStart) adv += letterSpacing;
            if (prevChar != 0) adv += font.GetKern(prevChar, cp) * scale;

            if (cp == ' ' || cp == '-' || cp == '/')
            {
                lastBreak = next;
                widthAtBreak = penX + adv;
            }
            else if (IsCjk(cp))
            {
                lastBreak = start;
                widthAtBreak = penX;
            }

            if (penX + adv > maxWidth && start > lineStart)
            {
                int breakAt = lastBreak > lineStart ? lastBreak : start;
                if (lineCount < lines.Length)
                    lines[lineCount++] = new Line
                    {
                        Start = lineStart,
                        Length = breakAt - lineStart,
                        Width = lastBreak > lineStart ? widthAtBreak : penX,
                    };

                lineStart = breakAt;
                while (lineStart < text.Length && text[lineStart] == ' ') lineStart++;
                i = lineStart;
                penX = 0f;
                lastBreak = -1;
                prevChar = 0;
                continue;
            }

            penX += adv;
            prevChar = cp;
            i = next;
        }

        if (lineStart < text.Length || lineCount == 0)
        {
            if (lineCount < lines.Length)
                lines[lineCount++] = new Line { Start = lineStart, Length = text.Length - lineStart, Width = penX };
        }

        return lineCount;
    }

    public static bool IsCjk(int cp)
        => (cp >= 0x4E00 && cp <= 0x9FFF)
        || (cp >= 0x3400 && cp <= 0x4DBF)
        || (cp >= 0xF900 && cp <= 0xFAFF)
        || (cp >= 0x20000 && cp <= 0x2A6DF)
        || (cp >= 0x2A700 && cp <= 0x2EBEF)
        || (cp >= 0x2F800 && cp <= 0x2FA1F)
        || (cp >= 0x30000 && cp <= 0x323AF)
        || (cp >= 0x2E80 && cp <= 0x2EFF)
        || (cp >= 0x3000 && cp <= 0x30FF)
        || (cp >= 0x31F0 && cp <= 0x31FF)
        || (cp >= 0xFF00 && cp <= 0xFFEF);

    internal static int NextCodepoint(ReadOnlySpan<char> text, int index, out int step)
    {
        char c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            step = 2;
            return char.ConvertToUtf32(c, text[index + 1]);
        }
        step = 1;
        return c;
    }

    internal static int PeekCodepoint(ReadOnlySpan<char> text, int index)
    {
        char c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            return char.ConvertToUtf32(c, text[index + 1]);
        return c;
    }
}
