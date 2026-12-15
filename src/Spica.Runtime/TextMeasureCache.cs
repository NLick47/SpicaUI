using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

internal sealed class TextMeasureCache
{
    private const int EntryCapacity = 1024;
    private const int TextCapacity = 32768;

    private struct Entry
    {
        public ulong Hash;
        public int Glyph;
        public int TextStart;
        public int TextLength;
        public float Spacing;
        public float Width;
    }

    private readonly Entry[] _entries = new Entry[EntryCapacity];
    private readonly int[] _slots = new int[EntryCapacity];
    private readonly char[] _text = new char[TextCapacity];
    private int _entryCount;
    private int _textCursor;

    public int Hits { get; private set; }
    public int Misses { get; private set; }

    public void Clear()
    {
        Array.Clear(_slots);
        _entryCount = 0;
        _textCursor = 0;
    }

    public bool TryGet(GlyphTable glyphs, ReadOnlySpan<char> text, float spacing, out float width)
    {
        width = 0f;
        if (text.IsEmpty || text.Length > TextCapacity) return false;

        int glyph = RuntimeHelpers.GetHashCode(glyphs);
        ulong hash = Hash(glyph, text, spacing);
        int mask = EntryCapacity - 1;
        int slot = (int)(hash & (uint)mask);
        for (int probe = 0; probe < EntryCapacity; probe++)
        {
            int stored = _slots[slot];
            if (stored == 0) break;
            ref readonly var e = ref _entries[stored - 1];
            if (e.Hash == hash && e.Glyph == glyph && e.TextLength == text.Length
                && e.Spacing == spacing && _text.AsSpan(e.TextStart, e.TextLength).SequenceEqual(text))
            {
                Hits++;
                width = e.Width;
                return true;
            }
            slot = (slot + 1) & mask;
        }
        Misses++;
        return false;
    }

    public void Store(GlyphTable glyphs, ReadOnlySpan<char> text, float spacing, float width)
    {
        if (text.IsEmpty || text.Length > TextCapacity) return;
        if (_textCursor + text.Length > TextCapacity || _entryCount >= EntryCapacity * 3 / 4)
        {
            Clear();
            if (text.Length > TextCapacity) return;
        }

        int glyph = RuntimeHelpers.GetHashCode(glyphs);
        ulong hash = Hash(glyph, text, spacing);
        int textStart = _textCursor;
        text.CopyTo(_text.AsSpan(_textCursor));
        _textCursor += text.Length;

        int index = _entryCount++;
        _entries[index] = new Entry
        {
            Hash = hash,
            Glyph = glyph,
            TextStart = textStart,
            TextLength = text.Length,
            Spacing = spacing,
            Width = width,
        };

        int mask = EntryCapacity - 1;
        int slot = (int)(hash & (uint)mask);
        while (_slots[slot] != 0) slot = (slot + 1) & mask;
        _slots[slot] = index + 1;
    }

    private static ulong Hash(int glyph, ReadOnlySpan<char> text, float spacing)
    {
        ulong h = 1469598103934665603UL;
        h = (h ^ (uint)glyph) * 1099511628211UL;
        h = (h ^ BitConverter.SingleToUInt32Bits(spacing)) * 1099511628211UL;
        for (int i = 0; i < text.Length; i++) h = (h ^ text[i]) * 1099511628211UL;
        h ^= h >> 33;
        h *= 0xff51afd7ed558ccdUL;
        h ^= h >> 33;
        return h;
    }
}
