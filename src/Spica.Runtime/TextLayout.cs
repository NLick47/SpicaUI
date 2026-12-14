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

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (c == '\n')
            {
                if (lineCount < lines.Length)
                    lines[lineCount++] = new Line { Start = lineStart, Length = i - lineStart, Width = penX };
                lineStart = i + 1;
                penX = 0f;
                lastBreak = -1;
                prevChar = 0;
                continue;
            }

            var font = glyphs.ResolveFor(c);
            float adv = font.ResolveAdvance(c) * scale;
            // 字距加在字形之间，加在末尾会让行宽虚胖、对齐偏左
            if (i > lineStart) adv += letterSpacing;
            if (prevChar != 0) adv += font.GetKern(prevChar, c) * scale;

            if (c == ' ' || c == '-' || c == '/')
            {
                lastBreak = i + 1;
                widthAtBreak = penX + adv;
            }
            else if (IsCjk(c))
            {
                lastBreak = i;
                widthAtBreak = penX;
            }

            if (penX + adv > maxWidth && i > lineStart)
            {
                int breakAt = lastBreak > lineStart ? lastBreak : i;
                if (lineCount < lines.Length)
                    lines[lineCount++] = new Line
                    {
                        Start = lineStart,
                        Length = breakAt - lineStart,
                        Width = lastBreak > lineStart ? widthAtBreak : penX,
                    };

                lineStart = breakAt;
                while (lineStart < text.Length && text[lineStart] == ' ') lineStart++;
                i = lineStart - 1;
                penX = 0f;
                lastBreak = -1;
                prevChar = 0;
                continue;
            }

            penX += adv;
            prevChar = c;
        }

        if (lineStart < text.Length || lineCount == 0)
        {
            if (lineCount < lines.Length)
                lines[lineCount++] = new Line { Start = lineStart, Length = text.Length - lineStart, Width = penX };
        }

        return lineCount;
    }

    public static bool IsCjk(char c)
        => (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3000 && c <= 0x30FF) || (c >= 0xFF00 && c <= 0xFFEF);
}
