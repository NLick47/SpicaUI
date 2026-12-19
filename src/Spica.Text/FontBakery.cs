using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Render;

namespace Spica.Text;

public sealed unsafe class FontBakery : IDisposable
{
    private readonly Atlas _atlas;
    private readonly string _fontPath;
    private readonly char[] _charset;
    private readonly int _capacity;
    private readonly int _phaseCount;
    private readonly bool _isBold;
    private readonly float _dpi;
    private readonly List<FontBaker> _bakers = new();
    private readonly Dictionary<float, FontBaker> _bySize = new();
    private readonly HashSet<float> _failed = new();
    private readonly List<FontBaker> _fallbackBakers = new();
    private readonly List<(string Path, bool BakeCharset)> _fallbackSpecs = new();
    private readonly List<(GlyphTable Primary, string Path, GlyphTable Fallback)> _attachedFallbacks = new();

    // Bake 系列接收逻辑字号，框架按 dpi 换算物理像素；运行时字体回调收到物理字号，用 BakePhysical
    public FontBakery(Atlas atlas, string fontPath, ReadOnlySpan<char> charset,
        int codepointCapacity = GlyphTable.UnicodeCapacity, int phaseCount = GlyphTable.PhaseCount,
        bool isBold = false, float dpi = 1f)
    {
        _atlas = atlas;
        _fontPath = fontPath;
        _isBold = isBold;
        _dpi = dpi > 0f ? dpi : 1f;
        _ = codepointCapacity;
        _capacity = GlyphTable.UnicodeCapacity;
        _phaseCount = Math.Clamp(phaseCount, 1, GlyphTable.PhaseCount);
        _charset = charset.ToArray();
    }

    // 逻辑字号对应的取整物理字号：供回调里按物理字号判断档位
    public float PhysicalSize(float logicalSize) => TypeScale.SnapPhysical(logicalSize * _dpi);

    public int BakedSizes => _bakers.Count;

    public int EvictableCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < _bakers.Count; i++) total += _bakers[i].EvictableCount;
            for (int i = 0; i < _fallbackBakers.Count; i++) total += _fallbackBakers[i].EvictableCount;
            return total;
        }
    }

    internal int DemandBitmapCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < _bakers.Count; i++) total += _bakers[i].DemandBitmapCount;
            for (int i = 0; i < _fallbackBakers.Count; i++) total += _fallbackBakers[i].DemandBitmapCount;
            return total;
        }
    }

    internal int PendingCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < _bakers.Count; i++) total += _bakers[i].PendingCount;
            for (int i = 0; i < _fallbackBakers.Count; i++) total += _fallbackBakers[i].PendingCount;
            return total;
        }
    }

    // 不释放 Pending：调用方跨多个字号/字重表统一回收后再释放
    internal int EvictDemandSlice(int max)
    {
        if (max <= 0) max = int.MaxValue;
        int total = 0;
        while (total < max)
        {
            int active = 0;
            for (int i = 0; i < _bakers.Count; i++)
                if (_bakers[i].DemandBitmapCount > 0) active++;
            for (int i = 0; i < _fallbackBakers.Count; i++)
                if (_fallbackBakers[i].DemandBitmapCount > 0) active++;
            if (active == 0) break;

            int remaining = max == int.MaxValue ? int.MaxValue : max - total;
            int quota = remaining == int.MaxValue ? int.MaxValue : Math.Max(1, remaining / active);
            bool progress = false;

            for (int i = 0; i < _bakers.Count && total < max; i++)
            {
                var baker = _bakers[i];
                if (baker.DemandBitmapCount <= 0) continue;
                int allow = max == int.MaxValue ? int.MaxValue : Math.Min(quota, max - total);
                int n = baker.EvictDemandSlice(allow);
                if (n <= 0) continue;
                total += n;
                progress = true;
            }
            for (int i = 0; i < _fallbackBakers.Count && total < max; i++)
            {
                var baker = _fallbackBakers[i];
                if (baker.DemandBitmapCount <= 0) continue;
                int allow = max == int.MaxValue ? int.MaxValue : Math.Min(quota, max - total);
                int n = baker.EvictDemandSlice(allow);
                if (n <= 0) continue;
                total += n;
                progress = true;
            }
            if (!progress) break;
        }
        return total;
    }

    public int EvictDemand(int max)
    {
        int total = EvictDemandSlice(max);
        ReleasePending();
        ClearEvictRequest();
        return total;
    }

    internal void ReleasePending()
    {
        for (int i = 0; i < _bakers.Count; i++) _bakers[i].ReleasePending();
        for (int i = 0; i < _fallbackBakers.Count; i++) _fallbackBakers[i].ReleasePending();
    }

    internal bool EvictRequested
    {
        get
        {
            for (int i = 0; i < _bakers.Count; i++)
                if (_bakers[i].EvictPending) return true;
            for (int i = 0; i < _fallbackBakers.Count; i++)
                if (_fallbackBakers[i].EvictPending) return true;
            return false;
        }
    }

    internal void ClearEvictRequest()
    {
        for (int i = 0; i < _bakers.Count; i++) _bakers[i].ClearEvictRequest();
        for (int i = 0; i < _fallbackBakers.Count; i++) _fallbackBakers[i].ClearEvictRequest();
    }

    public long GlyphsBaked
    {
        get
        {
            long total = 0;
            for (int i = 0; i < _bakers.Count; i++) total += _bakers[i].GlyphsBaked;
            for (int i = 0; i < _fallbackBakers.Count; i++) total += _fallbackBakers[i].GlyphsBaked;
            return total;
        }
    }

    // 框架统一给字体配方挂当前平台的系统回退链，应用不需要关心具体回退字体
    internal void AttachSystemFallbacks(int maxFallbacks = int.MaxValue)
    {
        string[] fontPaths = FontLocator.ResolveAll();
        for (int i = 1; i < fontPaths.Length && i <= maxFallbacks; i++)
            RegisterFallback(fontPaths[i], bakeCharset: false);
    }

    private void RegisterFallback(string fontPath, bool bakeCharset)
    {
        if (string.IsNullOrEmpty(fontPath)) return;

        bool registered = false;
        for (int i = 0; i < _fallbackSpecs.Count; i++)
            if (_fallbackSpecs[i].Path == fontPath) { registered = true; break; }
        if (!registered) _fallbackSpecs.Add((fontPath, bakeCharset));

        // fallback 挂到所有已烘字号上，避免大字号缺生僻字时没有回退字体
        foreach (var pair in _bySize)
            AttachFallback(pair.Value.Table, fontPath, pair.Key, bakeCharset);
    }

    public GlyphTable? BakeFallback(string fontPath, float size, bool bakeCharset = false)
    {
        if (string.IsNullOrEmpty(fontPath) || size <= 0f) return null;
        float key = PhysicalSize(size);
        if (!_bySize.TryGetValue(key, out var primary)) return null;

        RegisterFallback(fontPath, bakeCharset);
        return FindFallback(primary.Table, fontPath);
    }

    private GlyphTable? AttachFallback(GlyphTable primary, string fontPath, float size, bool bakeCharset)
    {
        for (int i = 0; i < _attachedFallbacks.Count; i++)
        {
            var item = _attachedFallbacks[i];
            if (ReferenceEquals(item.Primary, primary) && item.Path == fontPath) return item.Fallback;
        }

        try
        {
            var fallback = new FontBaker(_atlas, fontPath, size, _capacity, 1);
            if (bakeCharset) fallback.BakeText(_charset);
            fallback.EnableOnDemand();
            primary.AddFallback(fallback.Table);
            _fallbackBakers.Add(fallback);
            _attachedFallbacks.Add((primary, fontPath, fallback.Table));
            return fallback.Table;
        }
        catch (Exception)
        {
            // 某个系统缺字体或格式不支持时不影响主字体
            return null;
        }
    }

    private GlyphTable? FindFallback(GlyphTable primary, string fontPath)
    {
        for (int i = 0; i < _attachedFallbacks.Count; i++)
        {
            var item = _attachedFallbacks[i];
            if (ReferenceEquals(item.Primary, primary) && item.Path == fontPath) return item.Fallback;
        }
        return null;
    }

    // size 是逻辑字号
    public GlyphTable? Bake(float size, bool bakeCharset = true)
        => BakeSize(PhysicalSize(size), bakeCharset ? _charset.AsSpan() : ReadOnlySpan<char>.Empty, bakeAscii: bakeCharset);

    // 大字号只烘高频字：整套字表在 2x 下会把字形区吃满
    public GlyphTable? Bake(float size, ReadOnlySpan<char> charset)
        => BakeSize(PhysicalSize(size), charset, bakeAscii: true);

    // 物理字号版本：FontSet 的 SetFactory 回调传的是物理字号，直接用它，不再乘 dpi
    public GlyphTable? BakePhysical(float size, bool bakeCharset = true)
        => BakeSize(TypeScale.SnapPhysical(size), bakeCharset ? _charset.AsSpan() : ReadOnlySpan<char>.Empty, bakeAscii: bakeCharset);

    public GlyphTable? BakePhysical(float size, ReadOnlySpan<char> charset)
        => BakeSize(TypeScale.SnapPhysical(size), charset, bakeAscii: true);

    private GlyphTable? BakeSize(float size, ReadOnlySpan<char> charset, bool bakeAscii)
    {
        if (size <= 0f) return null;

        float key = TypeScale.SnapPhysical(size);
        if (_bySize.TryGetValue(key, out var existing)) return existing.Table;
        // 失败过就不重试，否则每帧重烘整个字符集会卡死
        if (_failed.Contains(key)) return null;

        try
        {
            var baker = new FontBaker(_atlas, _fontPath, key, _capacity, _phaseCount, _isBold);
            if (bakeAscii)
            {
                // 每个字号都要能画 ASCII，别指望字符集里恰好带了数字和标点
                baker.BakeRange(32, 126);
                if (!charset.IsEmpty) baker.BakeText(charset);
                baker.BakeKerning();
            }
            baker.EnableOnDemand();

            _bakers.Add(baker);
            _bySize[key] = baker;
            for (int i = 0; i < _fallbackSpecs.Count; i++)
            {
                var spec = _fallbackSpecs[i];
                AttachFallback(baker.Table, spec.Path, key, spec.BakeCharset);
            }
            return baker.Table;
        }
        catch (Exception)
        {
            _failed.Add(key);
            return null;
        }
    }

    // 之后的字形都可回收
    public void MarkStartup()
    {
        for (int i = 0; i < _bakers.Count; i++) _bakers[i].MarkStartup();
        for (int i = 0; i < _fallbackBakers.Count; i++) _fallbackBakers[i].MarkStartup();
    }

    // 回收后的字形由调用方回卷图集
    public void RewindOnDemand()
    {
        for (int i = 0; i < _bakers.Count; i++) _bakers[i].RewindOnDemand();
        for (int i = 0; i < _fallbackBakers.Count; i++) _fallbackBakers[i].RewindOnDemand();
        ClearEvictRequest();
    }

    public bool BakeAscii(float size)
    {
        float key = PhysicalSize(size);
        if (!_bySize.TryGetValue(key, out var baker)) return false;
        baker.BakeRange(32, 126);
        return true;
    }

    public void Dispose()
    {
        for (int i = 0; i < _bakers.Count; i++) _bakers[i].Dispose();
        for (int i = 0; i < _fallbackBakers.Count; i++) _fallbackBakers[i].Dispose();
        _bakers.Clear();
        _fallbackBakers.Clear();
        _bySize.Clear();
        _fallbackSpecs.Clear();
        _attachedFallbacks.Clear();
    }
}
