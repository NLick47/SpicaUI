using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Platform.Fonts;
using Spica.Render;

namespace Spica.Text;

public sealed unsafe class FontBaker : IDisposable
{
    private readonly IFontRasterizer _rasterizer;
    private readonly Atlas _atlas;
    private readonly GlyphTable _table;
    private readonly int _phaseCount;
    private readonly bool _isBold;

    public GlyphTable Table => _table;

    public static FontBaker CreateSibling(Atlas atlas, string fontPath, float size,
        ReadOnlySpan<char> textToBake, int codepointCapacity = GlyphTable.UnicodeCapacity,
        int phaseCount = GlyphTable.PhaseCount, float dpi = 1f)
    {
        var b = new FontBaker(atlas, fontPath, size, codepointCapacity, phaseCount, dpi: dpi);
        b.BakeText(textToBake);
        b.BakeKerning();
        b.EnableOnDemand();
        return b;
    }
    public float Size { get; }

    public long GlyphsBaked { get; private set; }

    private bool _onDemandEnabled;
    private bool _disposed;
    private static bool _atlasFullReported;
    private byte[] _rgba = Array.Empty<byte>();

    // 图集的字形区满了：宿主据此回收按需烘的字形
    private readonly List<int> _evictable = new();
    // 已解析度量、等图集腾出空间的字形；与已驻留位图分开管理
    private readonly List<int> _pending = new();
    private int _startupCount;

    public static bool EvictRequested { get; set; }

    internal bool EvictPending { get; private set; }

    internal void ClearEvictRequest() => EvictPending = false;

    public void EnableOnDemand()
    {
        if (_onDemandEnabled || _disposed) return;
        _onDemandEnabled = true;
        _table.OnDemandBaker = cp => Bake(cp);
    }

    public int EvictableCount => Math.Max(0, _evictable.Count - _startupCount) + _pending.Count;

    // 已烘过位图、可回收的按需字形数（不含等待重烘的 Pending）
    internal int DemandBitmapCount => Math.Max(0, _evictable.Count - _startupCount);

    // 等待图集空间重烘的字形数
    internal int PendingCount => _pending.Count;

    // 之后的字形都可回收
    public void MarkStartup() => _startupCount = _evictable.Count;

    // 回收一块按需字形时不立即放掉 Pending：调用方在统一回收完所有字体表后再释放，
    // 否则同一轮里前一张表刚释放的 Pending 会在后一张表回收前又被标回 Pending。
    internal int EvictDemandSlice(int max)
    {
        if (max <= 0) max = int.MaxValue;
        int available = DemandBitmapCount;
        int count = Math.Min(available, max);
        if (count <= 0) return 0;
        // 从最久远的按需字形开始回收，保留刚烘的当前内容；
        // _evictable 前 _startupCount 个是启动字形，永远不动。
        for (int i = 0; i < count; i++) EvictGlyph(_evictable[_startupCount + i]);
        _evictable.RemoveRange(_startupCount, count);
        return count;
    }

    // 按块回收最久远的按需字形，不打断启动字形
    public int EvictDemand(int max)
    {
        int evicted = EvictDemandSlice(max);
        ReleasePending();
        EvictPending = false;
        return evicted;
    }

    // 回收后的字形由调用方回卷图集
    public void RewindOnDemand()
    {
        for (int i = _evictable.Count - 1; i >= _startupCount; i--) _table.ClearBitmap(_evictable[i]);
        _evictable.RemoveRange(_startupCount, _evictable.Count - _startupCount);
        ReleasePending();
        EvictPending = false;
    }

    // 图集腾出空间后，把 Pending 恢复成 Ready，下一帧重试烘焙
    internal void ReleasePending()
    {
        if (_pending.Count == 0) return;
        for (int i = 0; i < _pending.Count; i++) _table.ClearBitmap(_pending[i]);
        _pending.Clear();
    }

    private void EvictGlyph(int codepoint)
    {
        ref readonly var baseGlyph = ref _table.Get(codepoint);
        bool baseFreed = false;
        if (_table.BakePhaseCount > 1 && codepoint < GlyphTable.PhasedCapacity)
        {
            for (int phase = 0; phase < GlyphTable.PhaseCount; phase++)
            {
                if (!_table.IsPhaseBaked(codepoint, phase)) continue;
                ref readonly var phaseGlyph = ref _table.GetPhase(codepoint, phase);
                if (!phaseGlyph.IsBaked) continue;
                _atlas.FreeGlyph(phaseGlyph.Atlas);
                if (SameAtlasRect(phaseGlyph.Atlas, baseGlyph.Atlas)) baseFreed = true;
            }
        }
        if (baseGlyph.IsBaked && !baseFreed) _atlas.FreeGlyph(baseGlyph.Atlas);
        _table.ClearBitmap(codepoint);
    }

    private static bool SameAtlasRect(in AtlasRect a, in AtlasRect b)
        => a.X == b.X && a.Y == b.Y && a.W == b.W && a.H == b.H;

    // size 是逻辑字号，框架按 dpi 换算成整数物理像素烘焙，调用方不再自己乘缩放
    public FontBaker(Atlas atlas, string fontPath, float size, int codepointCapacity = GlyphTable.UnicodeCapacity,
        int phaseCount = GlyphTable.PhaseCount, bool isBold = false, float dpi = 1f)
    {
        _atlas = atlas;
        _isBold = isBold;
        // 物理字号取整烘焙，避免 Windows 分数缩放下字形发虚
        Size = TypeScale.SnapPhysical(size * (dpi > 0f ? dpi : 1f));
        _phaseCount = Math.Clamp(phaseCount, 1, GlyphTable.PhaseCount);

        _rasterizer = FontRasterizers.Create(fontPath, Size);
        // 字形表按页稀疏存储，统一覆盖完整 Unicode；参数保留用于兼容旧调用
        _ = codepointCapacity;
        int capacity = GlyphTable.UnicodeCapacity;
        _table = new GlyphTable(capacity, _rasterizer.LineHeight, _rasterizer.Ascent,
            Size, _phaseCount, _isBold);
        // 度量查询不依赖图集：是否含字形与 advance 直接从光栅器读取
        _table.MetricResolver = ResolveMetric;
    }

    private bool ResolveMetric(int codepoint, out float advance)
    {
        if (_rasterizer.HasGlyph(codepoint, out int glyph))
        {
            advance = _rasterizer.Advance(glyph);
            return true;
        }
        advance = 0f;
        return false;
    }

    public void BakeKerning()
    {
        if (!_rasterizer.SupportsKerning) return;

        var used = new List<int>();
        _table.CollectBaked(used);
        if (used.Count == 0) return;

        int keep = 0;
        for (int i = 0; i < used.Count; i++)
            if (MayKern(used[i])) used[keep++] = used[i];
        used.RemoveRange(keep, used.Count - keep);
        if (used.Count == 0) return;

        foreach (int a in used)
        {
            foreach (int b in used)
            {
                if (_rasterizer.TryGetKerning(a, b, out int k) && k != 0)
                    _table.AddKern(a, b, k);
            }
        }
    }

    // CJK 等大字符集不参与 kerning，全量两两查询会平方爆炸
    private static bool MayKern(int codepoint)
        => (uint)(codepoint - 32) < 0x2E60;

    public void BakeRange(int from, int to)
    {
        for (int cp = from; cp <= to; cp++) Bake(cp);
    }

    public void BakeText(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length;)
        {
            int cp = NextCodepoint(text, ref i);
            if (cp == '\n' || cp == '\r') continue;
            Bake(cp);
        }
    }

    private static int NextCodepoint(ReadOnlySpan<char> text, ref int index)
    {
        char c = text[index++];
        if (char.IsHighSurrogate(c) && index < text.Length && char.IsLowSurrogate(text[index]))
            return char.ConvertToUtf32(c, text[index++]);
        return c;
    }

    public bool Bake(int codepoint)
    {
        if (codepoint < 0 || codepoint >= _table.Capacity) return false;
        // 度量解析不碰图集；没有字形就不进入光栅化
        if (!_table.ResolveOwnMetric(codepoint)) return false;

        var existing = _table.Get(codepoint);
        if (existing.IsBaked) return true;
        if (existing.IsBlank) return true;
        if (existing.IsPending) return false;

        bool baked = BakeGlyph(codepoint, existing.Advance, out bool atlasFull);
        if (baked)
        {
            GlyphsBaked++;
            var after = _table.Get(codepoint);
            if (after.IsBlank) return true;
            // 位图/部分相位已写入图集，记入可回收列表（部分相位失败时 EvictRequested 已置位）
            if (after.IsBaked) _evictable.Add(codepoint);
            return true;
        }

        // 图集满：保留已知 Advance，仅把位图状态标成等待回收，不能污染测量
        if (atlasFull)
        {
            _table.MarkPending(codepoint);
            _pending.Add(codepoint);
        }
        return false;
    }

    private bool BakeGlyph(int codepoint, float advance, out bool atlasFull)
    {
        atlasFull = false;
        if (!_rasterizer.HasGlyph(codepoint, out int glyph)) return false;

        int phases = _rasterizer.SupportsPhases && codepoint >= 32 && codepoint < 127 ? _phaseCount : 1;
        bool any = false;
        for (int phase = 0; phase < phases; phase++)
        {
            if (phase > 0 && _table.IsPhaseBaked(codepoint, phase)) continue;

            if (!_rasterizer.Rasterize(glyph, out byte[] alpha, out int gw, out int gh,
                    out float bearingX, out float bearingY, phase))
            {
                continue;
            }

            if (!_atlas.TryAllocateGlyph(gw, gh, out AtlasRect dst))
            {
                if (!_atlasFullReported)
                {
                    _atlasFullReported = true;
                    Console.WriteLine("[FontBaker] glyph region full; on-demand glyphs will be recycled.");
                }
                EvictPending = true;
                EvictRequested = true;
                atlasFull = true;
                return any;
            }

            int pixelCount = gw * gh;
            int rgbaLen = pixelCount * 4;
            if (_rgba.Length < rgbaLen) _rgba = new byte[rgbaLen];
            var rgba = _rgba.AsSpan(0, rgbaLen);
            for (int i = 0; i < pixelCount; i++)
            {
                rgba[i * 4 + 0] = alpha[i];
                rgba[i * 4 + 1] = 255;
                rgba[i * 4 + 2] = 255;
                rgba[i * 4 + 3] = 255;
            }
            _atlas.Blit(dst, rgba, gw, gh);

            var g = new Glyph
            {
                Atlas = dst,
                Advance = advance,
                BearingX = bearingX,
                BearingY = bearingY,
                Width = gw,
                Height = gh,
                State = GlyphState.Ready,
            };
            if (phases == 1)
            {
                _table.Set(codepoint, g);
            }
            else
            {
                _table.SetPhase(codepoint, phase, g);
                if (phase > 0 && !_table.Get(codepoint).IsBaked) _table.Set(codepoint, g);
            }
            any = true;
        }

        // 空格等没有位图的字形：度量已保留，标记 Blank 避免每帧重复光栅化
        if (!any)
        {
            _table.MarkBlank(codepoint);
            return true;
        }
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _table.OnDemandBaker = null;
        _table.MetricResolver = null;
        _pending.Clear();
        _evictable.Clear();
        _rasterizer.Dispose();
    }
}
