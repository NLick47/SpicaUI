using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Spica.Abstractions;

// 统计实际用到的非 ASCII 码位和次数，供 SPICA_GLYPH_RECORD 生成启动白名单。
// ASCII 由 BakeRange 覆盖，不进白名单
public static class GlyphRecorder
{
    private const int Limit = 0x10000;

    private static bool _enabled;
    private static int[]? _counts;
    private static int _count;

    public static bool Enabled
    {
        get => _enabled;
        set
        {
            if (value) _counts ??= new int[Limit];
            _enabled = value;
        }
    }

    public static int Count => _count;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Record(int codepoint)
    {
        if (!_enabled) return;
        if (codepoint < 0x80 || codepoint >= Limit) return;
        if (codepoint >= 0xD800 && codepoint <= 0xDFFF) return;

        int[]? counts = _counts;
        if (counts is null) return;

        int n = counts[codepoint];
        if (n == 0) _count++;
        if (n < int.MaxValue) counts[codepoint] = n + 1;
    }

    // 按码位排序、每行 64 字：只想知道有哪些字时用它
    public static string Charset()
    {
        int[]? counts = _counts;
        if (counts is null || _count == 0) return "";

        var sb = new StringBuilder(_count + _count / 64 + 1);
        int column = 0;
        for (int cp = 0x80; cp < Limit; cp++)
        {
            if (counts[cp] == 0) continue;
            if (column == 64)
            {
                sb.Append('\n');
                column = 0;
            }
            sb.Append((char)cp);
            column++;
        }
        sb.Append('\n');
        return sb.ToString();
    }

    // 带次数的记录：高频字才能进标题档，排序固定（次数降序、码位升序），两次运行逐字节可比
    public static string Dump()
    {
        int[]? counts = _counts;
        if (counts is null || _count == 0) return "";

        var entries = new List<Entry>(_count);
        for (int cp = 0x80; cp < Limit; cp++)
            if (counts[cp] != 0) entries.Add(new Entry(cp, counts[cp]));

        entries.Sort(static (a, b) => a.Hits != b.Hits ? b.Hits.CompareTo(a.Hits) : a.Codepoint.CompareTo(b.Codepoint));

        var sb = new StringBuilder(entries.Count * 10);
        sb.Append("# spica glyphs v2\n");
        for (int i = 0; i < entries.Count; i++)
            sb.Append((char)entries[i].Codepoint).Append(' ').Append(entries[i].Hits).Append('\n');
        return sb.ToString();
    }

    public static void Reset()
    {
        _counts = null;
        _count = 0;
        _enabled = false;
    }

    private readonly struct Entry
    {
        public Entry(int codepoint, int hits)
        {
            Codepoint = codepoint;
            Hits = hits;
        }

        public int Codepoint { get; }

        public int Hits { get; }
    }
}
