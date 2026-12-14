using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Tests;

// 测试替身：固定度量的假字形 + 超长格式化值（验证缓冲区增长路径）。
internal static class FakeGlyphs
{
    public static GlyphTable Create()
    {
        var t = new GlyphTable(128, lineHeight: 16, ascent: 12, size: 16f);
        for (int c = 32; c < 127; c++)
        {
            t.Set(c, new Glyph
            {
                Advance = 8f,
                Width = 6,
                Height = 10,
                BearingX = 1f,
                BearingY = 10f,
                Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
            });
        }
        return t;
    }
}

internal readonly struct LongValue : ISpanFormattable
{
    public const int Length = 200;

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (destination.Length < Length)
        {
            charsWritten = 0;
            return false;
        }
        destination[..Length].Fill('L');
        charsWritten = Length;
        return true;
    }

    public string ToString(string? format, IFormatProvider? provider) => new string('L', Length);

    public override string ToString() => new string('L', Length);
}
