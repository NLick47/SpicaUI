using System;

namespace Spica.Abstractions;

public struct Glyph
{
    public AtlasRect Atlas;
    public float Advance;
    public float BearingX;
    public float BearingY;
    public int Width;
    public int Height;

    public bool Missing;

    public readonly bool IsBaked => Width > 0 && Atlas.IsValid && !Missing;
}

public sealed class FontSet
{
    private GlyphTable[] _tables;
    private int _count;
    private System.Func<float, GlyphTable?>? _factory;

    private GlyphTable[] _boldTables = new GlyphTable[4];
    private int _boldCount;
    private System.Func<float, GlyphTable?>? _boldFactory;

    public int MaxBakedSizes { get; set; } = 12;

    public FontSet(params GlyphTable[] tables)
    {
        _tables = new GlyphTable[System.Math.Max(4, tables.Length)];
        for (int i = 0; i < tables.Length; i++) Add(tables[i]);
    }

    public int Count => _count;

    public GlyphTable Get(int index) => _tables[System.Math.Clamp(index, 0, _count - 1)];

    public void SetFactory(System.Func<float, GlyphTable?> factory) => _factory = factory;

    public void SetBoldFactory(System.Func<float, GlyphTable?> factory) => _boldFactory = factory;

    public GlyphTable? ResolveBold(float size, out float residualScale)
    {
        if (_boldCount == 0 && _boldFactory is null) { residualScale = 1f; return null; }

        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < _boldCount; i++)
        {
            float d = MathF.Abs(_boldTables[i].Size - size);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }

        GlyphTable? chosen = _boldCount > 0 ? _boldTables[best] : null;
        float tolerance = size * 0.02f;
        if (chosen is not null && (bestDiff <= tolerance || _boldFactory is null || _boldCount >= MaxBakedSizes))
        {
            residualScale = chosen.Size > 0 ? size / chosen.Size : 1f;
            return chosen;
        }

        if (_boldFactory is not null && _boldCount < MaxBakedSizes)
        {
            var baked = _boldFactory(size);
            if (baked is not null && baked.IsBold)
            {
                for (int i = 0; i < _boldCount; i++)
                    if (ReferenceEquals(_boldTables[i], baked)) { residualScale = baked.Size > 0 ? size / baked.Size : 1f; return baked; }
                if (_boldCount >= _boldTables.Length) Array.Resize(ref _boldTables, _boldTables.Length * 2);
                _boldTables[_boldCount++] = baked;
                residualScale = baked.Size > 0 ? size / baked.Size : 1f;
                return baked;
            }
        }

        residualScale = chosen is { Size: > 0f } c ? size / c.Size : 1f;
        return chosen;
    }

    public GlyphTable Nearest(float size, out float residualScale)
    {
        if (_count == 0) throw new System.InvalidOperationException("FontSet is empty");

        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < _count; i++)
        {
            float d = System.Math.Abs(_tables[i].Size - size);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }

        float tolerance = size * 0.02f;
        if (bestDiff <= tolerance || _factory is null || _count >= MaxBakedSizes)
        {
            residualScale = _tables[best].Size > 0 ? size / _tables[best].Size : 1f;
            return _tables[best];
        }

        var baked = _factory(size);
        if (baked is null)
        {
            residualScale = _tables[best].Size > 0 ? size / _tables[best].Size : 1f;
            return _tables[best];
        }

        bool known = false;
        for (int i = 0; i < _count; i++)
            if (object.ReferenceEquals(_tables[i], baked)) { known = true; break; }

        if (!known) Add(baked);
        residualScale = baked.Size > 0f ? size / baked.Size : 1f;
        return baked;
    }

    private void Add(GlyphTable table)
    {
        if (_count >= _tables.Length) System.Array.Resize(ref _tables, _tables.Length * 2);

        int at = _count;
        while (at > 0 && _tables[at - 1].Size > table.Size) { _tables[at] = _tables[at - 1]; at--; }
        _tables[at] = table;
        _count++;
    }
}

public sealed class GlyphTable
{
    private readonly Glyph[] _glyphs;
    private static Glyph _missing;

    public const int PhaseCount = 4;

    public const int PhasedCapacity = 128;

    public int BakePhaseCount { get; }

    private Glyph[]? _phased;
    private bool[]? _phasedBaked;

    public readonly int LineHeight;
    public readonly int Ascent;

    public readonly float Size;

    public bool IsBold { get; }

    public int Descent => LineHeight - Ascent;

    public GlyphTable(int codepointCapacity, int lineHeight, int ascent, float size,
        int bakePhaseCount = PhaseCount, bool isBold = false)
    {
        if (codepointCapacity <= 0) throw new System.ArgumentOutOfRangeException(nameof(codepointCapacity));
        _glyphs = new Glyph[codepointCapacity];
        LineHeight = lineHeight;
        Ascent = ascent;
        Size = size;
        IsBold = isBold;
        BakePhaseCount = System.Math.Clamp(bakePhaseCount, 1, PhaseCount);
    }

    public int Capacity => _glyphs.Length;

    public ref readonly Glyph Get(int codepoint)
    {
        if ((uint)codepoint < (uint)_glyphs.Length) return ref _glyphs[codepoint];
        return ref _missing;
    }

    public System.Func<int, bool>? OnDemandBaker;

    private GlyphTable[]? _fallbacks;
    private int _fallbackCount;

    public int FallbackCount => _fallbackCount;

    public GlyphTable GetFallback(int index) => _fallbacks![index];

    public void AddFallback(GlyphTable table)
    {
        if (table is null || ReferenceEquals(table, this)) return;
        _fallbacks ??= new GlyphTable[4];
        if (_fallbackCount >= _fallbacks.Length)
            System.Array.Resize(ref _fallbacks, _fallbacks.Length * 2);
        for (int i = 0; i < _fallbackCount; i++)
            if (ReferenceEquals(_fallbacks[i], table)) return;
        _fallbacks[_fallbackCount++] = table;
    }

    public bool TryGetBaked(int codepoint)
    {
        GlyphRecorder.Record(codepoint);
        if ((uint)codepoint < (uint)_glyphs.Length && _glyphs[codepoint].IsBaked) return true;
        var baker = OnDemandBaker;
        if (baker is not null && baker(codepoint)) return true;

        for (int i = 0; i < _fallbackCount; i++)
        {
            if (_fallbacks![i].TryGetBaked(codepoint)) return true;
        }
        return false;
    }

    public GlyphTable ResolveFor(int codepoint)
    {
        GlyphRecorder.Record(codepoint);
        if ((uint)codepoint < (uint)_glyphs.Length && _glyphs[codepoint].IsBaked) return this;
        for (int i = 0; i < _fallbackCount; i++)
        {
            var f = _fallbacks![i];
            if ((uint)codepoint < (uint)f._glyphs.Length && f._glyphs[codepoint].IsBaked) return f;
        }
        return this;
    }

    public float ResolveAdvance(int codepoint)
    {
        if ((uint)codepoint < (uint)_glyphs.Length)
        {
            ref readonly var g = ref _glyphs[codepoint];
            if (g.IsBaked || (g.Advance > 0f && !g.Missing)) return g.Advance;
            // 量前先烘，否则按需字号量出 0 导致布局错位
            if (!g.Missing) TryGetBaked(codepoint);
            if (_glyphs[codepoint].IsBaked) return _glyphs[codepoint].Advance;
        }
        for (int i = 0; i < _fallbackCount; i++)
        {
            var f = _fallbacks![i];
            if ((uint)codepoint < (uint)f._glyphs.Length)
            {
                ref readonly var g = ref f._glyphs[codepoint];
                if (g.IsBaked || (g.Advance > 0f && !g.Missing)) return g.Advance;
                if (!g.Missing) f.TryGetBaked(codepoint);
                if (f._glyphs[codepoint].IsBaked) return f._glyphs[codepoint].Advance;
            }
        }
        return 0f;
    }

    public void Set(int codepoint, in Glyph glyph)
    {
        if ((uint)codepoint < (uint)_glyphs.Length) _glyphs[codepoint] = glyph;
    }

    // 清掉字形，下次重新烘
    public void Clear(int codepoint)
    {
        if ((uint)codepoint >= (uint)_glyphs.Length) return;
        _glyphs[codepoint] = default;
        if (_phased is null || (uint)codepoint >= PhasedCapacity) return;
        for (int phase = 0; phase < PhaseCount; phase++)
        {
            _phased[codepoint * PhaseCount + phase] = default;
            _phasedBaked![codepoint * PhaseCount + phase] = false;
        }
    }


    private void EnsurePhased()
    {
        if (_phased is not null) return;
        int capacity = System.Math.Min(_glyphs.Length, PhasedCapacity);
        int n = capacity * PhaseCount;
        _phased = new Glyph[n];
        _phasedBaked = new bool[n];
        for (int cp = 0; cp < capacity; cp++)
            if (_glyphs[cp].IsBaked) { _phased[cp * PhaseCount] = _glyphs[cp]; _phasedBaked[cp * PhaseCount] = true; }
    }

    public ref readonly Glyph GetPhase(int codepoint, int phase)
    {
        if (_phased is null || (uint)codepoint >= (uint)PhasedCapacity || (uint)phase >= PhaseCount)
            return ref Get(codepoint);
        return ref _phased[codepoint * PhaseCount + phase];
    }

    public bool IsPhaseBaked(int codepoint, int phase)
    {
        if ((uint)codepoint >= (uint)_glyphs.Length || (uint)phase >= PhaseCount) return false;
        if (codepoint >= PhasedCapacity || _phasedBaked is null)
            return phase == 0 && _glyphs[codepoint].IsBaked;
        return _phasedBaked[codepoint * PhaseCount + phase];
    }

    public void SetPhase(int codepoint, int phase, in Glyph glyph)
    {
        if ((uint)codepoint >= (uint)_glyphs.Length || (uint)phase >= PhaseCount) return;

        if (BakePhaseCount <= 1 || codepoint >= PhasedCapacity)
        {
            if (phase == 0) _glyphs[codepoint] = glyph;
            return;
        }

        EnsurePhased();
        int idx = codepoint * PhaseCount + phase;
        _phased![idx] = glyph;
        _phasedBaked![idx] = true;
        if (phase == 0) _glyphs[codepoint] = glyph;
    }

    public static int PhaseOf(float penX)
    {
        float frac = penX - MathF.Floor(penX);
        return Math.Min(PhaseCount - 1, (int)(frac * PhaseCount + 0.5f)) & (PhaseCount - 1);
    }

    private int[]? _kernKeys;
    private sbyte[]? _kernValues;
    private int _kernCount;

    public int KernPairCount => _kernCount;

    public void AddKern(int prev, int cur, int value)
    {
        if (value == 0) return;
        if (value < -128) value = -128;
        else if (value > 127) value = 127;

        if (_kernKeys is null)
        {
            _kernKeys = new int[256];
            _kernValues = new sbyte[256];
        }

        int key = (prev << 16) | (cur & 0xFFFF);
        if (key == 0) return;

        if (_kernCount * 2 >= _kernKeys.Length) GrowKern();

        int mask = _kernKeys.Length - 1;
        int idx = (int)((uint)(key * 2654435761) >> 16) & mask;
        for (int probe = 0; probe < _kernKeys.Length; probe++)
        {
            int at = (idx + probe) & mask;
            if (_kernKeys[at] == 0) { _kernKeys[at] = key; _kernValues![at] = (sbyte)value; _kernCount++; return; }
            if (_kernKeys[at] == key) { _kernValues![at] = (sbyte)value; return; }
        }
    }

    private void GrowKern()
    {
        var oldKeys = _kernKeys!;
        var oldVals = _kernValues!;
        _kernKeys = new int[oldKeys.Length * 2];
        _kernValues = new sbyte[oldKeys.Length * 2];
        _kernCount = 0;
        for (int i = 0; i < oldKeys.Length; i++)
        {
            if (oldKeys[i] == 0) continue;
            AddKern(oldKeys[i] >> 16, oldKeys[i] & 0xFFFF, oldVals[i]);
        }
    }

    public int GetKern(int prev, int cur)
    {
        if (_kernKeys is null || _kernCount == 0) return 0;
        int key = (prev << 16) | (cur & 0xFFFF);
        int mask = _kernKeys.Length - 1;
        int idx = (int)((uint)(key * 2654435761) >> 16) & mask;
        for (int probe = 0; probe < _kernKeys.Length; probe++)
        {
            int at = (idx + probe) & mask;
            if (_kernKeys[at] == 0) return 0;
            if (_kernKeys[at] == key) return _kernValues![at];
        }
        return 0;
    }

    public float Measure(System.ReadOnlySpan<char> text) => Measure(text, 0f);

    // 字距只加在字形之间，加在末尾会让测量偏宽、对齐偏左
    public float Measure(System.ReadOnlySpan<char> text, float letterSpacing)
    {
        float w = 0f;
        int prev = 0;
        bool any = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n')
            {
                prev = 0;
                any = false;
                continue;
            }
            if (prev != 0) w += GetKern(prev, c);
            if (any) w += letterSpacing;
            w += ResolveAdvance(c);
            prev = c;
            any = true;
        }
        return w;
    }

    public float MeasureMaxLine(System.ReadOnlySpan<char> text)
    {
        float best = 0f, cur = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n')
            {
                if (cur > best) best = cur;
                cur = 0f;
                continue;
            }
            if (c == '\r') continue;
            cur += ResolveAdvance(c);
        }
        return cur > best ? cur : best;
    }
}
