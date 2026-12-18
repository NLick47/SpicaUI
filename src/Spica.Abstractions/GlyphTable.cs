using System;

namespace Spica.Abstractions;

// 位图驻留状态。度量（Advance / Missing）与这些位图字段分开管理：
// 图集回收只清位图，不改变测量结果。
public enum GlyphState : byte
{
    // 度量尚未解析
    Unresolved = 0,
    // 度量已知，位图尚未驻留或已被回收
    Ready = 1,
    // 度量已知，光栅化为空（空格等），不需要位图
    Blank = 2,
    // 度量已知，图集已满，等待回收后重新烘焙
    Pending = 3,
}

public struct Glyph
{
    // 位图字段（可回收）
    public AtlasRect Atlas;
    public float BearingX;
    public float BearingY;
    public int Width;
    public int Height;

    // 度量字段（与图集驻留状态无关，回收位图时保留）
    public float Advance;
    public bool Missing;
    public GlyphState State;

    public readonly bool IsBaked => Width > 0 && Atlas.IsValid && !Missing;
    public readonly bool IsPending => State == GlyphState.Pending;
    public readonly bool IsBlank => State == GlyphState.Blank;

    // 兼容手工 Set 的旧字表：几何/Advance 存在也视为度量已知
    public readonly bool HasMetric => State != GlyphState.Unresolved || Missing || IsBaked
        || Width > 0 || Height > 0 || Advance > 0f;
    public readonly bool HasGlyph => HasMetric && !Missing;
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

    // 工厂实际烘出新字号的次数：诊断页用它判断是否被零散字号撑爆
    public int CreatedTables { get; private set; }

    public GlyphTable Get(int index) => _tables[System.Math.Clamp(index, 0, _count - 1)];

    public void SetFactory(System.Func<float, GlyphTable?> factory) => _factory = factory;

    public void SetBoldFactory(System.Func<float, GlyphTable?> factory) => _boldFactory = factory;

    public GlyphTable? ResolveBoldExisting(float size, out float residualScale)
    {
        if (_boldCount == 0) { residualScale = 1f; return null; }
        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < _boldCount; i++)
        {
            float d = MathF.Abs(_boldTables[i].Size - size);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }
        var chosen = _boldTables[best];
        residualScale = chosen.Size > 0f ? size / chosen.Size : 1f;
        return chosen;
    }

    public GlyphTable NearestExisting(float size, out float residualScale)
    {
        if (_count == 0) throw new System.InvalidOperationException("FontSet is empty");
        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < _count; i++)
        {
            float d = System.Math.Abs(_tables[i].Size - size);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }
        var chosen = _tables[best];
        residualScale = chosen.Size > 0f ? size / chosen.Size : 1f;
        return chosen;
    }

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
                CreatedTables++;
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

        if (!known)
        {
            Add(baked);
            CreatedTables++;
        }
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
    // Unicode 标量值上限（0..0x10FFFF），字形存成 256 大小的稀疏页，非 BMP 不占稠密空间
    public const int UnicodeCapacity = 0x110000;
    private const int PageShift = 8;
    private const int PageSize = 1 << PageShift;
    private const int PageMask = PageSize - 1;

    private readonly Glyph[][] _pages;
    private readonly int _capacity;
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
        if (codepointCapacity > UnicodeCapacity)
            throw new System.ArgumentOutOfRangeException(nameof(codepointCapacity));
        _capacity = codepointCapacity;
        _pages = new Glyph[(codepointCapacity + PageSize - 1) >> PageShift][];
        LineHeight = lineHeight;
        Ascent = ascent;
        Size = size;
        IsBold = isBold;
        BakePhaseCount = System.Math.Clamp(bakePhaseCount, 1, PhaseCount);
    }

    public int Capacity => _capacity;

    public ref readonly Glyph Get(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return ref _missing;
        var page = _pages[codepoint >> PageShift];
        if (page is null) return ref _missing;
        return ref page[codepoint & PageMask];
    }

    public System.Func<int, bool>? OnDemandBaker;

    public delegate bool GlyphMetricResolver(int codepoint, out float advance);

    // 只解析当前字表的度量（是否含字形 + advance），不触碰图集
    public GlyphMetricResolver? MetricResolver;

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
        return TryGetBakedCore(codepoint);
    }

    private bool TryGetBakedCore(int codepoint)
    {
        if ((uint)codepoint < (uint)_capacity)
        {
            var page = _pages[codepoint >> PageShift];
            if (page is not null && page[codepoint & PageMask].IsBaked) return true;
        }

        bool owns = ResolveOwnMetric(codepoint);
        if (!owns)
        {
            // 手工构造的字表没有 MetricResolver，仍允许 OnDemandBaker 直接补字形
            if (MetricResolver is null)
            {
                var manualBaker = OnDemandBaker;
                if (manualBaker is not null && manualBaker(codepoint)) return true;
            }
            for (int i = 0; i < _fallbackCount; i++)
            {
                if (_fallbacks![i].TryGetBakedCore(codepoint)) return true;
            }
            return false;
        }

        var glyph = Get(codepoint);
        if (glyph.IsBaked || glyph.IsBlank) return true;
        if (glyph.IsPending) return false;

        var baker = OnDemandBaker;
        if (baker is not null && baker(codepoint)) return true;

        glyph = Get(codepoint);
        if (glyph.IsBaked || glyph.IsBlank) return true;
        if (glyph.IsPending || MetricResolver is not null) return false;

        for (int i = 0; i < _fallbackCount; i++)
        {
            if (_fallbacks![i].TryGetBakedCore(codepoint)) return true;
        }
        return false;
    }

    // 只解析当前字表的度量；不回退、不分配图集。返回当前字表是否真的有这个字形。
    public bool ResolveOwnMetric(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return false;
        var glyph = Get(codepoint);
        if (glyph.HasMetric) return glyph.HasGlyph;

        var resolver = MetricResolver;
        if (resolver is null) return false;

        bool hasGlyph = resolver(codepoint, out float advance);
        int pageIndex = codepoint >> PageShift;
        var page = _pages[pageIndex];
        if (page is null)
        {
            page = new Glyph[PageSize];
            _pages[pageIndex] = page;
        }
        ref var slot = ref page[codepoint & PageMask];
        if (!slot.HasMetric)
        {
            slot.Advance = hasGlyph ? advance : Size * 0.5f;
            slot.Missing = !hasGlyph;
            slot.State = hasGlyph ? GlyphState.Ready : GlyphState.Unresolved;
        }
        return slot.HasGlyph;
    }

    public GlyphTable ResolveFor(int codepoint) => ResolveForCore(codepoint, record: true);

    private GlyphTable ResolveForCore(int codepoint, bool record)
    {
        if (record) GlyphRecorder.Record(codepoint);
        return TryResolveOwner(codepoint, out var owner) ? owner : this;
    }

    private bool TryResolveOwner(int codepoint, out GlyphTable owner)
    {
        if (ResolveOwnMetric(codepoint))
        {
            owner = this;
            return true;
        }
        for (int i = 0; i < _fallbackCount; i++)
        {
            // 回退链可能有多层（粗体 -> 常规 -> 脚本回退字体），继续向下找
            if (_fallbacks![i].TryResolveOwner(codepoint, out owner)) return true;
        }
        owner = this;
        return false;
    }

    public float ResolveAdvance(int codepoint)
    {
        ref readonly var own = ref Get(codepoint);
        if (own.HasGlyph && (own.IsBaked || own.Advance > 0f || own.State != GlyphState.Unresolved))
            return own.Advance;

        var owner = ResolveFor(codepoint);
        ref readonly var resolved = ref owner.Get(codepoint);
        if (resolved.HasGlyph) return resolved.Advance;

        // 整条字体链都缺这个字：按主字表的占位宽度留位置，绘制和测量才不会错位
        ref readonly var root = ref Get(codepoint);
        return root.Missing ? root.Advance : 0f;
    }

    public void Set(int codepoint, in Glyph glyph)
    {
        if ((uint)codepoint >= (uint)_capacity) return;
        int pageIndex = codepoint >> PageShift;
        var page = _pages[pageIndex];
        if (page is null)
        {
            page = new Glyph[PageSize];
            _pages[pageIndex] = page;
        }
        var normalized = glyph;
        if (normalized.State == GlyphState.Unresolved && normalized.HasMetric && !normalized.Missing)
            normalized.State = GlyphState.Ready;
        page[codepoint & PageMask] = normalized;
    }

    // 度量已解析、但图集满暂时没有位图：保留 Advance，回收后重试
    public void MarkPending(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return;
        var page = _pages[codepoint >> PageShift];
        if (page is null) return;
        ref var glyph = ref page[codepoint & PageMask];
        glyph.Atlas = default;
        glyph.BearingX = 0f;
        glyph.BearingY = 0f;
        glyph.Width = 0;
        glyph.Height = 0;
        glyph.State = GlyphState.Pending;
    }

    // 度量已解析且光栅化为空（空格等），不需要位图
    public void MarkBlank(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return;
        var page = _pages[codepoint >> PageShift];
        if (page is null) return;
        ref var glyph = ref page[codepoint & PageMask];
        glyph.Atlas = default;
        glyph.BearingX = 0f;
        glyph.BearingY = 0f;
        glyph.Width = 0;
        glyph.Height = 0;
        glyph.State = GlyphState.Blank;
    }

    // 回收时遍历实际烘过的码位（页稀疏，避免扫完整段 Unicode）
    public void CollectBaked(System.Collections.Generic.List<int> output)
    {
        for (int p = 0; p < _pages.Length; p++)
        {
            var page = _pages[p];
            if (page is null) continue;
            int baseCp = p << PageShift;
            for (int i = 0; i < PageSize; i++)
            {
                int cp = baseCp + i;
                if (cp >= _capacity) break;
                if (page[i].IsBaked) output.Add(cp);
            }
        }
    }

    // 清掉全部状态（度量也丢弃），下次重新解析/烘焙
    public void Clear(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return;
        var page = _pages[codepoint >> PageShift];
        if (page is not null) page[codepoint & PageMask] = default;
        ClearPhases(codepoint);
    }

    // 只回收位图与相位缓存，保留度量；Pending 回到 Ready，下次可重烘
    public void ClearBitmap(int codepoint)
    {
        if ((uint)codepoint >= (uint)_capacity) return;
        var page = _pages[codepoint >> PageShift];
        if (page is not null)
        {
            ref var glyph = ref page[codepoint & PageMask];
            bool hadMetric = glyph.HasMetric;
            var state = glyph.State;
            if (state == GlyphState.Pending) state = GlyphState.Ready;
            if (hadMetric && state == GlyphState.Unresolved && !glyph.Missing) state = GlyphState.Ready;
            glyph.Atlas = default;
            glyph.BearingX = 0f;
            glyph.BearingY = 0f;
            glyph.Width = 0;
            glyph.Height = 0;
            glyph.State = state;
        }
        ClearPhases(codepoint);
    }

    private void ClearPhases(int codepoint)
    {
        if (_phased is null || codepoint >= PhasedCapacity) return;
        for (int phase = 0; phase < PhaseCount; phase++)
        {
            _phased[codepoint * PhaseCount + phase] = default;
            _phasedBaked![codepoint * PhaseCount + phase] = false;
        }
    }


    private void EnsurePhased()
    {
        if (_phased is not null) return;
        int capacity = System.Math.Min(_capacity, PhasedCapacity);
        int n = capacity * PhaseCount;
        _phased = new Glyph[n];
        _phasedBaked = new bool[n];
        for (int cp = 0; cp < capacity; cp++)
        {
            ref readonly var g = ref Get(cp);
            if (g.IsBaked) { _phased[cp * PhaseCount] = g; _phasedBaked[cp * PhaseCount] = true; }
        }
    }

    public ref readonly Glyph GetPhase(int codepoint, int phase)
    {
        if (_phased is null || (uint)codepoint >= (uint)PhasedCapacity || (uint)phase >= PhaseCount)
            return ref Get(codepoint);
        return ref _phased[codepoint * PhaseCount + phase];
    }

    public bool IsPhaseBaked(int codepoint, int phase)
    {
        if ((uint)codepoint >= (uint)_capacity || (uint)phase >= PhaseCount) return false;
        if (codepoint >= PhasedCapacity || _phasedBaked is null)
            return phase == 0 && Get(codepoint).IsBaked;
        return _phasedBaked[codepoint * PhaseCount + phase];
    }

    public void SetPhase(int codepoint, int phase, in Glyph glyph)
    {
        if ((uint)codepoint >= (uint)_capacity || (uint)phase >= PhaseCount) return;

        if (BakePhaseCount <= 1 || codepoint >= PhasedCapacity)
        {
            if (phase == 0) Set(codepoint, glyph);
            return;
        }

        EnsurePhased();
        int idx = codepoint * PhaseCount + phase;
        _phased![idx] = glyph;
        _phasedBaked![idx] = true;
        if (phase == 0) Set(codepoint, glyph);
    }

    public static int PhaseOf(float penX)
    {
        float frac = penX - MathF.Floor(penX);
        return Math.Min(PhaseCount - 1, (int)(frac * PhaseCount + 0.5f)) & (PhaseCount - 1);
    }

    private long[]? _kernKeys;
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
            _kernKeys = new long[256];
            _kernValues = new sbyte[256];
        }

        long key = ((long)(uint)prev << 32) | (uint)cur;
        if (key == 0) return;

        if (_kernCount * 2 >= _kernKeys.Length) GrowKern();

        int mask = _kernKeys.Length - 1;
        uint hash = (uint)(key ^ (key >> 32));
        int idx = (int)((hash * 2654435761u) >> 16) & mask;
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
        _kernKeys = new long[oldKeys.Length * 2];
        _kernValues = new sbyte[oldKeys.Length * 2];
        _kernCount = 0;
        for (int i = 0; i < oldKeys.Length; i++)
        {
            if (oldKeys[i] == 0) continue;
            AddKern((int)(oldKeys[i] >> 32), (int)(uint)oldKeys[i], oldVals[i]);
        }
    }

    public int GetKern(int prev, int cur)
    {
        if (_kernKeys is null || _kernCount == 0) return 0;
        long key = ((long)(uint)prev << 32) | (uint)cur;
        int mask = _kernKeys.Length - 1;
        uint hash = (uint)(key ^ (key >> 32));
        int idx = (int)((hash * 2654435761u) >> 16) & mask;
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
        for (int i = 0; i < text.Length;)
        {
            int cp = NextCodepoint(text, ref i);
            if (cp == '\r' || cp == '\n')
            {
                prev = 0;
                any = false;
                continue;
            }
            if (prev != 0) w += GetKern(prev, cp);
            if (any) w += letterSpacing;
            w += ResolveAdvance(cp);
            prev = cp;
            any = true;
        }
        return w;
    }

    public float MeasureMaxLine(System.ReadOnlySpan<char> text)
    {
        float best = 0f, cur = 0f;
        for (int i = 0; i < text.Length;)
        {
            int cp = NextCodepoint(text, ref i);
            if (cp == '\n')
            {
                if (cur > best) best = cur;
                cur = 0f;
                continue;
            }
            if (cp == '\r') continue;
            cur += ResolveAdvance(cp);
        }
        return cur > best ? cur : best;
    }

    internal static int NextCodepoint(ReadOnlySpan<char> text, ref int index)
    {
        char c = text[index++];
        if (char.IsHighSurrogate(c) && index < text.Length && char.IsLowSurrogate(text[index]))
            return char.ConvertToUtf32(c, text[index++]);
        return c;
    }
}
