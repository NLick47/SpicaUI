using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class TextLayoutCache
{
    private const int EntryCapacity = 1024;
    private const int TextCapacity = 32768;
    private const int LineCapacity = 4096;

    private readonly struct Entry
    {
        public readonly ulong Hash;
        public readonly int Glyph;
        public readonly float MaxWidth;
        public readonly float Scale;
        public readonly float Spacing;
        public readonly int TextStart;
        public readonly int TextLength;
        public readonly int LineStart;
        public readonly int LineCount;

        public Entry(ulong hash, int glyph, float maxWidth, float scale, float spacing,
            int textStart, int textLength, int lineStart, int lineCount)
        {
            Hash = hash;
            Glyph = glyph;
            MaxWidth = maxWidth;
            Scale = scale;
            Spacing = spacing;
            TextStart = textStart;
            TextLength = textLength;
            LineStart = lineStart;
            LineCount = lineCount;
        }
    }

    private readonly Entry[] _entries = new Entry[EntryCapacity];
    private readonly int[] _slots = new int[EntryCapacity];
    private readonly char[] _text = new char[TextCapacity];
    private readonly TextLayout.Line[] _lines = new TextLayout.Line[LineCapacity];
    private int _entryCount;
    private int _textCursor;
    private int _lineCursor;

    public int Hits { get; private set; }
    public int Misses { get; private set; }

    public void Clear()
    {
        Array.Clear(_slots);
        _entryCount = 0;
        _textCursor = 0;
        _lineCursor = 0;
    }

    public int Wrap(GlyphTable glyphs, ReadOnlySpan<char> text, float maxWidth,
        float scale, float letterSpacing, Span<TextLayout.Line> lines)
    {
        if (lines.IsEmpty) return 0;
        if (text.IsEmpty) return 0;

        ulong hash = Hash(glyphs, text, maxWidth, scale, letterSpacing);
        int slot = (int)(hash & (uint)(EntryCapacity - 1));
        for (int probe = 0; probe < EntryCapacity; probe++)
        {
            int stored = _slots[slot];
            if (stored == 0) break;
            ref readonly var e = ref _entries[stored - 1];
            if (e.Hash == hash && SameKey(in e, glyphs, text, maxWidth, scale, letterSpacing))
            {
                Hits++;
                int count = Math.Min(e.LineCount, lines.Length);
                for (int i = 0; i < count; i++) lines[i] = _lines[e.LineStart + i];
                return count;
            }
            slot = (slot + 1) & (EntryCapacity - 1);
        }

        Misses++;
        int lineCount = TextLayout.Wrap(glyphs, text, maxWidth, scale, letterSpacing, lines);
        Store(hash, glyphs, text, maxWidth, scale, letterSpacing, lines, lineCount);
        return lineCount;
    }

    private bool SameKey(in Entry e, GlyphTable glyphs, ReadOnlySpan<char> text,
        float maxWidth, float scale, float spacing)
    {
        if (e.Glyph != RuntimeHelpers.GetHashCode(glyphs)) return false;
        if (e.TextLength != text.Length) return false;
        if (e.MaxWidth != maxWidth || e.Scale != scale || e.Spacing != spacing) return false;
        var stored = _text.AsSpan(e.TextStart, e.TextLength);
        return stored.SequenceEqual(text);
    }

    private void Store(ulong hash, GlyphTable glyphs, ReadOnlySpan<char> text,
        float maxWidth, float scale, float spacing, ReadOnlySpan<TextLayout.Line> lines, int lineCount)
    {
        if (lineCount <= 0) return;
        if (_textCursor + text.Length > TextCapacity || _lineCursor + lineCount > LineCapacity || _entryCount >= EntryCapacity * 3 / 4)
        {
            Clear();
            if (_textCursor + text.Length > TextCapacity || _lineCursor + lineCount > LineCapacity) return;
        }

        int textStart = _textCursor;
        text.CopyTo(_text.AsSpan(_textCursor));
        _textCursor += text.Length;

        int lineStart = _lineCursor;
        for (int i = 0; i < lineCount; i++) _lines[_lineCursor++] = lines[i];

        int index = _entryCount++;
        _entries[index] = new Entry(hash, RuntimeHelpers.GetHashCode(glyphs), maxWidth, scale, spacing,
            textStart, text.Length, lineStart, lineCount);

        int slot = (int)(hash & (uint)(EntryCapacity - 1));
        while (_slots[slot] != 0) slot = (slot + 1) & (EntryCapacity - 1);
        _slots[slot] = index + 1;
    }

    private static ulong Hash(GlyphTable glyphs, ReadOnlySpan<char> text, float maxWidth, float scale, float spacing)
    {
        ulong h = 1469598103934665603UL;
        h = (h ^ (uint)RuntimeHelpers.GetHashCode(glyphs)) * 1099511628211UL;
        h = (h ^ BitConverter.SingleToUInt32Bits(maxWidth)) * 1099511628211UL;
        h = (h ^ BitConverter.SingleToUInt32Bits(scale)) * 1099511628211UL;
        h = (h ^ BitConverter.SingleToUInt32Bits(spacing)) * 1099511628211UL;
        for (int i = 0; i < text.Length; i++) h = (h ^ text[i]) * 1099511628211UL;
        h ^= h >> 33;
        h *= 0xff51afd7ed558ccdUL;
        h ^= h >> 33;
        return h;
    }
}
