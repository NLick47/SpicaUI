using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Render;

internal static class RoundedBake
{
    public static NineSlice Create(Atlas atlas, int radius, float borderWidth, float dpi)
    {
        int r = Math.Max(1, (int)(radius * dpi));
        int bw = Math.Max(0, (int)(borderWidth * dpi));

        // 中间格太窄会让双线性采样混入边缘，整块发淡串色
        // slice >= r + bw 才能让描边环完整落在角块内
        int slice = r + bw + 1;
        int size = slice * 2 + 8;
        // 四边各留 1 像素透明白，九宫格在非整数缩放下采样到外沿时
        // 双线性不会混入图集空白像素，否则圆角边缘会发黑
        int alloc = size + 2;

        // 风格区分配失败返回 invalid，Primitives 会降级
        if (!atlas.TryAllocateStyle(alloc, alloc, out var src))
            return default;
        FillDisc(atlas, src, r, bw);

        var body = new AtlasRect(src.X + 1, src.Y + 1, size, size, atlas.Size, atlas.Size);
        int safeSlice = Math.Min(slice, (size - 2) / 2);
        return new NineSlice(body, safeSlice, safeSlice, safeSlice, safeSlice, dpi);
    }

    private static void FillDisc(Atlas atlas, in AtlasRect dst, int radius, int borderWidth)
    {
        int w = dst.W, h = dst.H;
        var px = new byte[w * h * 4];

        // 外圈保持白色透明，避免线性采样的透明黑描边
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 4;
            px[o + 1] = 255;
            px[o + 2] = 255;
            px[o + 3] = 255;
        }

        int bodyW = w - 2, bodyH = h - 2;
        // 描边 = 外轮廓 - 内轮廓
        // 只缩半径会让内轮廓包住外轮廓，描边整条消失
        int innerW = bodyW - borderWidth * 2, innerH = bodyH - borderWidth * 2;
        int innerRadius = Math.Max(0, radius - borderWidth);

        for (int y = 0; y < bodyH; y++)
        {
            for (int x = 0; x < bodyW; x++)
            {
                float coverage = RoundedCoverage(x + 0.5f, y + 0.5f, bodyW, bodyH, radius);

                if (borderWidth > 0)
                {
                    // 采样点在内轮廓盒子外算 0
                    float ix = x + 0.5f - borderWidth, iy = y + 0.5f - borderWidth;
                    float inner = ix > 0f && iy > 0f && ix < innerW && iy < innerH
                        ? RoundedCoverage(ix, iy, innerW, innerH, innerRadius)
                        : 0f;
                    coverage -= inner;
                    if (coverage < 0f) coverage = 0f;
                }

                int o = ((y + 1) * w + (x + 1)) * 4;
                px[o + 0] = (byte)(coverage * 255f + 0.5f);
                px[o + 1] = 255;
                px[o + 2] = 255;
                px[o + 3] = 255;
            }
        }

        atlas.Blit(dst, px, w, h);
    }

    private static float RoundedCoverage(float px, float py, int w, int h, int radius)
    {
        if (radius <= 0) return 1f;
        if (px > radius && px < w - radius && py > radius && py < h - radius) return 1f;

        float cx, cy;
        if (px < radius) cx = radius;
        else if (px > w - radius) cx = w - radius;
        else return 1f;

        if (py < radius) cy = radius;
        else if (py > h - radius) cy = h - radius;
        else return 1f;

        float dx = px - cx, dy = py - cy;
        float d = MathF.Sqrt(dx * dx + dy * dy);
        float edge = radius - d;
        if (edge >= 1f) return 1f;
        if (edge <= -1f) return 0f;
        return (edge + 1f) * 0.5f;
    }
}

internal sealed class ShadowBake
{
    public readonly NineSlice Slice;
    public readonly int Size;

    public ShadowBake(NineSlice slice, int size)
    {
        Slice = slice;
        Size = size;
    }

    public static ShadowBake Create(Atlas atlas, int radius, float spread, float dpi)
    {
        int blur = Math.Max(2, (int)(spread * dpi));
        int r = Math.Max(1, (int)(radius * dpi));
        return CreatePixels(atlas, r, blur, dpi);
    }

    public static ShadowBake CreatePixels(Atlas atlas, int r, int blur, float dpi)
    {
        r = Math.Max(1, r);
        blur = Math.Max(2, blur);

        // 角块要装下 blur 加整段圆角弧
        // 目标矩形按 spread 外扩后形状才落在调用方给的矩形上
        int slice = blur + r + 1;
        int size = slice * 2 + 2;

        if (!atlas.TryAllocateStyle(size, size, out var rect))
            return new ShadowBake(default, size);
        int w = size, h = size;
        var px = new byte[w * h * 4];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dist = RoundedDistance(x + 0.5f, y + 0.5f, w, h, r, blur);
                float a = 1f - dist / blur;
                if (a < 0f) a = 0f;
                else if (a > 1f) a = 1f;
                a *= a;

                int o = (y * w + x) * 4;
                px[o + 0] = (byte)(a * 255f + 0.5f);
                px[o + 1] = 255;
                px[o + 2] = 255;
                px[o + 3] = 255;
            }
        }

        atlas.Blit(rect, px, w, h);
        return new ShadowBake(new NineSlice(rect, slice, slice, slice, slice, dpi), size);
    }

    // 往里缩 inset 的圆角矩形距离，内部负数
    private static float RoundedDistance(float px, float py, int w, int h, int radius, int inset)
    {
        float halfW = w * 0.5f - inset, halfH = h * 0.5f - inset;
        if (halfW <= 0f || halfH <= 0f) return 0f;

        float rad = MathF.Min(radius, MathF.Min(halfW, halfH));
        float qx = MathF.Abs(px - w * 0.5f) - halfW + rad;
        float qy = MathF.Abs(py - h * 0.5f) - halfH + rad;
        float ox = MathF.Max(qx, 0f), oy = MathF.Max(qy, 0f);
        return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0f) - rad;
    }
}

internal sealed class GlowBake
{
    public readonly AtlasRect Rect;

    public GlowBake(AtlasRect rect) => Rect = rect;
}

public sealed class StyleAtlas : Spica.Runtime.IStyleAtlas, IDisposable
{
    internal static readonly int[] RadiusLadder = { 0, 2, 4, 8, 12, 16, 20, 24, 28, 32, 40, 48, 64, 80 };

    private static readonly float[] BorderWidths = { 1f, 1.5f, 2f, 3f };

    private readonly Atlas _atlas;
    private float _dpi;

    private static readonly float[] SpreadLadder = { 2f, 4f, 6f, 8f, 12f, 16f, 20f, 24f, 32f, 40f };

    private const int MaxExactShadows = 48;
    private readonly NineSlice?[] _fills;
    private readonly NineSlice?[] _borders;
    private readonly ShadowBake?[] _shadows;
    private readonly System.Collections.Generic.Dictionary<int, ShadowBake> _exactShadows = new();
    private long _exactShadowArea;
    private GlowBake? _glow;
    private AtlasRect _circle;
    private readonly AtlasRect[] _circles = new AtlasRect[MaxCirclePx + 1];

    // 圆的直径上限：再大就退回扇形拼
    private const int MaxCirclePx = 126;

    public StyleAtlas(Atlas atlas, float dpi = 1f)
    {
        _atlas = atlas;
        _dpi = dpi <= 0f ? 1f : dpi;
        _fills = new NineSlice?[RadiusLadder.Length];
        _borders = new NineSlice?[RadiusLadder.Length * BorderWidths.Length];
        _shadows = new ShadowBake?[RadiusLadder.Length * SpreadLadder.Length];
    }

    public float Dpi
    {
        get => _dpi;
        set
        {
            float v = value <= 0f ? 1f : value;
            if (MathF.Abs(v - _dpi) < 0.01f) return;
            _dpi = v;
            Array.Clear(_fills);
            Array.Clear(_borders);
            Array.Clear(_shadows);
            _exactShadows.Clear();
            _exactShadowArea = 0;
            _glow = null;
            Array.Clear(_circles);
            _circle = default;
        }
    }

    public NineSlice RoundedFill(float radius, float borderWidth)
    {
        int idx = LadderIndex(radius);
        if (_fills[idx] is null)
            _fills[idx] = RoundedBake.Create(_atlas, RadiusLadder[idx], 0f, _dpi);
        return _fills[idx]!.Value.WithCorner(CornerSize(idx, radius, 0f));
    }

    public NineSlice RoundedBorder(float radius, float borderWidth)
    {
        int idx = LadderIndex(radius);
        int bw = BorderIndex(borderWidth);
        int slot = idx * BorderWidths.Length + bw;
        if (_borders[slot] is null)
            _borders[slot] = RoundedBake.Create(_atlas, RadiusLadder[idx], BorderWidths[bw], _dpi);
        return _borders[slot]!.Value.WithCorner(CornerSize(idx, radius, BorderWidths[bw]));
    }

    // 贴图按档位烘，角块等比缩放后弧半径正好是请求值
    // 角块 = 弧 + 一段直边
    private float CornerSize(int idx, float radius, float borderWidth)
    {
        float baked = RadiusLadder[idx];
        if (baked <= 0f) return 0f;
        return (baked + borderWidth + 1f / _dpi) * radius / baked;
    }

    public NineSlice Shadow(float radius, float spread) => Shadow(radius, spread, out _);

    public NineSlice Shadow(float radius, float spread, out float expand)
    {
        int rpx = Math.Max(1, (int)MathF.Round(radius * _dpi));
        int bpx = Math.Max(2, (int)MathF.Round(spread * _dpi));
        int key = (rpx << 16) | (bpx & 0xFFFF);
        if (_exactShadows.TryGetValue(key, out var exact))
        {
            expand = bpx / _dpi;
            return exact.Slice;
        }

        int size = (bpx + rpx + 1) * 2 + 2;
        long area = (long)size * size;
        long budget = Math.Max(65536L, _atlas.StyleAreaPixels / 4);
        if (_exactShadows.Count < MaxExactShadows && _exactShadowArea + area <= budget)
        {
            var baked = ShadowBake.CreatePixels(_atlas, rpx, bpx, _dpi);
            if (baked.Slice.IsValid)
            {
                _exactShadows[key] = baked;
                _exactShadowArea += area;
                expand = bpx / _dpi;
                return baked.Slice;
            }
        }

        int idx = LadderIndex(radius);
        int sIdx = SpreadIndex(spread);
        int slot = idx * SpreadLadder.Length + sIdx;
        var bake = _shadows[slot];
        if (bake is null)
        {
            bake = ShadowBake.Create(_atlas, RadiusLadder[idx], SpreadLadder[sIdx], _dpi);
            _shadows[slot] = bake;
        }
        expand = SpreadLadder[sIdx];
        return bake.Slice;
    }

    // 阴影贴图量化过，外扩量要用量化值
    public float ShadowSpread(float spread)
    {
        if (spread <= 0f) return 0f;
        return Math.Max(2, (int)MathF.Round(spread * _dpi)) / _dpi;
    }

    public AtlasRect Glow()
    {
        if (_glow is null) _glow = CreateGlow(_atlas, 128);
        return _glow.Rect;
    }

    public AtlasRect CircleSprite()
    {
        if (_circle.IsValid) return _circle;

        const int size = 64;
        if (!_atlas.TryAllocateStyle(size, size, out var rect)) return default;
        var px = new byte[size * size * 4];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float coverage = Math.Clamp(half - 0.5f - d, 0f, 1f);
                int o = (y * size + x) * 4;
                px[o + 0] = (byte)(coverage * 255f + 0.5f);
                px[o + 1] = 255;
                px[o + 2] = 255;
                px[o + 3] = 255;
            }
        }
        _atlas.Blit(rect, px, size, size);
        _circle = rect;
        return rect;
    }

    // 按实际直径烘：贴图 1 纹素 = 1 物理像素，边缘的 1 像素渐变不会被缩放压没
    public AtlasRect CircleSprite(int diameterPx)
    {
        if (diameterPx < 2 || diameterPx > MaxCirclePx) return default;
        if (_circles[diameterPx].IsValid) return _circles[diameterPx];

        // 四周留 1 像素放渐变带
        int size = diameterPx + 2;
        if (!_atlas.TryAllocateStyle(size, size, out var rect)) return default;
        var px = new byte[size * size * 4];
        float half = size * 0.5f;
        float radius = diameterPx * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float coverage = Math.Clamp(radius - MathF.Sqrt(dx * dx + dy * dy) + 0.5f, 0f, 1f);
                int o = (y * size + x) * 4;
                px[o + 0] = (byte)(coverage * 255f + 0.5f);
                px[o + 1] = 255;
                px[o + 2] = 255;
                px[o + 3] = 255;
            }
        }

        _atlas.Blit(rect, px, size, size);
        _circles[diameterPx] = rect;
        return rect;
    }

    private static GlowBake CreateGlow(Atlas atlas, int size)
    {
        if (!atlas.TryAllocateStyle(size, size, out var rect))
            return new GlowBake(default);

        var px = new byte[size * size * 4];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = 1f - Math.Clamp(d, 0f, 1f);
                a *= a;

                int o = (y * size + x) * 4;
                px[o + 0] = (byte)(a * 255f + 0.5f);
                px[o + 1] = 255;
                px[o + 2] = 255;
                px[o + 3] = 255;
            }
        }

        atlas.Blit(rect, px, size, size);
        return new GlowBake(rect);
    }

    private static int LadderIndex(float radius)
    {
        int r = (int)MathF.Round(radius);
        int best = 0;
        int bestDiff = int.MaxValue;
        // 有圆角不取 0 档，0 档没有弧缩放不出圆角
        for (int i = r > 0 ? 1 : 0; i < RadiusLadder.Length; i++)
        {
            int d = Math.Abs(RadiusLadder[i] - r);
            if (d < bestDiff)
            {
                bestDiff = d;
                best = i;
            }
        }
        return best;
    }

    private static int BorderIndex(float borderWidth)
    {
        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < BorderWidths.Length; i++)
        {
            float d = MathF.Abs(BorderWidths[i] - borderWidth);
            if (d < bestDiff)
            {
                bestDiff = d;
                best = i;
            }
        }
        return best;
    }

    private static int SpreadIndex(float spread)
    {
        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < SpreadLadder.Length; i++)
        {
            float d = MathF.Abs(SpreadLadder[i] - spread);
            if (d < bestDiff)
            {
                bestDiff = d;
                best = i;
            }
        }
        return best;
    }

    public void Dispose() { }
}
