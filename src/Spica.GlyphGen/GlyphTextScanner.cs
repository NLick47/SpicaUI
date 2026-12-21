using System;
using System.Collections.Generic;
using System.Globalization;

namespace Spica.GlyphGen;

internal static class GlyphTextScanner
{
    // 记录器输出是「字 次数」每行一条；其他文件按纯文本逐字计数
    internal static void ScanText(Dictionary<int, long> weights, SortedSet<int> chars, string text)
    {
        int start = 0;
        while (start < text.Length)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0) end = text.Length;
            int length = end - start;
            if (length > 0 && text[end - 1] == '\r') length--;

            if (length > 0 && text[start] != '#')
            {
                if (TryCountedLine(text, start, length, out int codepoint, out long hits))
                {
                    chars.Add(codepoint);
                    AddWeight(weights, codepoint, hits);
                }
                else
                {
                    CountRawChars(weights, chars, text, start, start + length);
                }
            }
            start = end + 1;
        }
    }

    internal static void CollectChars(SortedSet<int> chars, string text)
    {
        var weights = new Dictionary<int, long>();
        ScanText(weights, chars, text);
    }

    internal static void AddWeight(Dictionary<int, long> weights, int codepoint, long hits)
    {
        weights.TryGetValue(codepoint, out long current);
        long next = current + hits;
        weights[codepoint] = next < 0 ? long.MaxValue : next;
    }

    private static bool TryCountedLine(string text, int start, int length, out int codepoint, out long hits)
    {
        codepoint = 0;
        hits = 0;
        if (length < 3) return false;

        char c = text[start];
        if (c < 0x80 || char.IsSurrogate(c)) return false;
        if (text[start + 1] != ' ') return false;

        long value = 0;
        for (int i = start + 2; i < start + length; i++)
        {
            char d = text[i];
            if (d < '0' || d > '9') return false;
            if (value < 100_000_000) value = value * 10 + (d - '0');
        }
        if (value <= 0) return false;

        codepoint = c;
        hits = value;
        return true;
    }

    // JSON 里的中文可能写成 \uXXXX
    private static void CountRawChars(Dictionary<int, long> weights, SortedSet<int> chars,
        string text, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 5 < end && text[i + 1] == 'u'
                && int.TryParse(text.Substring(i + 2, 4), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out int code))
            {
                if (code >= 0x80 && (code < 0xD800 || code > 0xDFFF))
                {
                    chars.Add(code);
                    AddWeight(weights, code, 1);
                }
                i += 5;
                continue;
            }
            if (c < 0x80 || char.IsSurrogate(c)) continue;
            chars.Add(c);
            AddWeight(weights, c, 1);
        }
    }
}
