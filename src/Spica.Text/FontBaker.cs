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
    private static bool _atlasFullReported;
    private byte[] _rgba = Array.Empty<byte>();

    // 图集的字形区满了：宿主据此回收按需烘的字形
    private readonly List<int> _evictable = new();
    private int _startupCount;

    public static bool EvictRequested { get; set; }

    internal bool EvictPending { get; private set; }

    internal void ClearEvictRequest() => EvictPending = false;

    public void EnableOnDemand()
    {
        if (_onDemandEnabled) return;
        _onDemandEnabled = true;
        _table.OnDemandBaker = cp => Bake(cp);
    }

    public int EvictableCount => Math.Max(0, _evictable.Count - _startupCount);

    // 之后的字形都可回收
    public void MarkStartup() => _startupCount = _evictable.Count;

    // 按块回收最久远的按需字形，不打断启动字形
    public int EvictDemand(int max)
    {
        if (max <= 0) max = int.MaxValue;
        int evicted = 0;
        while (_evictable.Count > _startupCount && evicted < max)
        {
            int last = _evictable.Count - 1;
            int cp = _evictable[last];
            _evictable.RemoveAt(last);
            if (_table.BakePhaseCount > 1 && cp < GlyphTable.PhasedCapacity)
            {
                for (int phase = 0; phase < GlyphTable.PhaseCount; phase++)
                {
                    if (!_table.IsPhaseBaked(cp, phase)) continue;
                    ref readonly var phaseGlyph = ref _table.GetPhase(cp, phase);
                    _atlas.FreeGlyph(phaseGlyph.Atlas);
                }
            }
            else
            {
                ref readonly var glyph = ref _table.Get(cp);
                if (glyph.IsBaked) _atlas.FreeGlyph(glyph.Atlas);
            }
            _table.Clear(cp);
            evicted++;
        }
        EvictPending = false;
        return evicted;
    }

    // 回收后的字形由调用方回卷图集
    public void RewindOnDemand()
    {
        for (int i = _evictable.Count - 1; i >= _startupCount; i--) _table.Clear(_evictable[i]);
        _evictable.RemoveRange(_startupCount, _evictable.Count - _startupCount);
        EvictPending = false;
    }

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
        ref readonly var existing = ref _table.Get(codepoint);
        if (existing.IsBaked) return true;
        // 字体没有这个字就不再重试，否则每帧都问一遍
        if (existing.Missing) return false;
        // 空白字形（空格）没有位图，但宽度已经量过；不拦住的话每帧都会重烘并再记一次可回收
        if (existing.Advance > 0f) return true;

        if (codepoint < 0 || codepoint >= _table.Capacity) return false;

        bool baked = BakeGlyph(codepoint, out bool atlasFull);
        if (baked) GlyphsBaked++;
        // 部分相位烘了也要记上，回收时才不会留下失效矩形
        if (baked || _table.Get(codepoint).IsBaked)
        {
            _evictable.Add(codepoint);
            return baked;
        }

        // 图集满了标缺失，避免每帧反复光栅化
        // 记进可回收列表，宿主回收后会自动重烘
        if (atlasFull && !_table.Get(codepoint).Missing)
        {
            _table.Set(codepoint, new Glyph { Missing = true });
            _evictable.Add(codepoint);
        }
        return false;
    }

    private bool BakeGlyph(int codepoint, out bool atlasFull)
    {
        atlasFull = false;
        if (!_rasterizer.HasGlyph(codepoint, out int glyph))
        {
            _table.Set(codepoint, new Glyph { Advance = Size * 0.5f, Width = 0, Height = 0, Missing = true });
            return false;
        }

        float advance = _rasterizer.Advance(glyph);

        int phases = _rasterizer.SupportsPhases && codepoint >= 32 && codepoint < 127 ? _phaseCount : 1;
        for (int phase = 0; phase < phases; phase++)
        {
            if (phase > 0 && _table.IsPhaseBaked(codepoint, phase)) continue;

            if (!_rasterizer.Rasterize(glyph, out byte[] alpha, out int gw, out int gh,
                    out float bearingX, out float bearingY, phase))
            {
                // Missing 只留给字体缺字，否则空格会被量成 0
                if (phase == 0) _table.Set(codepoint, new Glyph { Advance = advance, Width = 0, Height = 0 });
                continue;
            }

            if (!_atlas.TryAllocateGlyph(gw, gh, out AtlasRect dst))
            {
                if (!_atlasFullReported)
                {
                    _atlasFullReported = true;
                    Console.WriteLine("[FontBaker] glyph region full; on-demand glyphs will be recycled.");
                }
                // 不标缺失，宿主回收后会重烘
                EvictPending = true;
                EvictRequested = true;
                atlasFull = true;
                return false;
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
            };
            if (phases == 1) _table.Set(codepoint, g);
            else _table.SetPhase(codepoint, phase, g);
        }
        return true;
    }

    public void Dispose()
    {
        _table.OnDemandBaker = null;
        _rasterizer.Dispose();
    }
}
