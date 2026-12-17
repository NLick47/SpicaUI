using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Render;

// 主题切换扫描过渡：先抓一帧旧画面，再按 x+y 递增的半平面把旧画面盖在新画面上，扫过的地方露出新主题
public sealed class ThemeWipe : IDisposable
{
    private const float InvSqrt2 = 0.70710678f;
    // 先冲到中间停一拍，再加速冲过剩余半程
    private const float ReachAt = 0.34f;
    private const float HoldUntil = 0.47f;

    private struct WipeLight
    {
        public float TrailWidth;
        public float TrailAlpha;
        public float GlowWidth;
        public float GlowAlpha;
        public float CoreHalf;
        public float CoreAlpha;
        public float CoreMix;
    }

    private IRenderBackend? _backend;
    private TextureHandle _snapshot;
    private int _width;
    private int _height;
    private float _viewportW;
    private float _viewportH;
    private double _startAt;
    private float _duration;
    private ThemeWipeDirection _direction;
    private bool _active;

    public bool Active => _active;

    public double EndAt => _startAt + _duration;

    public bool Capture(IRenderBackend backend, in Rect viewport, int pixelWidth, int pixelHeight,
        double now, float duration, ThemeWipeDirection direction = ThemeWipeDirection.TopLeftToBottomRight)
    {
        if (backend is null || viewport.W <= 0f || viewport.H <= 0f || duration <= 0f) return false;
        if (pixelWidth <= 0 || pixelHeight <= 0) return false;
        long capacity = (long)pixelWidth * pixelHeight * 4;
        if (capacity > int.MaxValue) return false;

        byte[] buffer = GC.AllocateUninitializedArray<byte>((int)capacity);
        if (!backend.ReadPixels(viewport, buffer, out int w, out int h)) return false;
        long length = (long)w * h * 4;
        if (length <= 0 || length > buffer.Length) return false;
        int bytes = (int)length;
        var span = buffer.AsSpan(0, bytes);

        // 读回来是 BGRA，纹理要 ABGR，32 位整像素循环右移一个字节
        var pixels = MemoryMarshal.Cast<byte, uint>(span);
        for (int i = 0; i < pixels.Length; i++)
        {
            uint v = pixels[i];
            pixels[i] = (v << 8) | (v >> 24);
        }

        if (_snapshot.IsNull || _width != w || _height != h)
        {
            ReleaseTexture();
            _snapshot = backend.CreateTexture(w, h);
            _width = w;
            _height = h;
            if (_snapshot.IsNull)
            {
                _width = 0;
                _height = 0;
                _active = false;
                return false;
            }
            _backend = backend;
        }
        backend.UpdateTexture(_snapshot, 0, 0, w, h, span, w * 4);
        _backend = backend;
        _viewportW = viewport.W;
        _viewportH = viewport.H;
        _startAt = now;
        _duration = duration;
        _direction = direction;
        _active = true;
        return true;
    }

    public void Draw(GeometryRenderer renderer, float viewportW, float viewportH, in Color accent, double now)
    {
        if (!_active || _snapshot.IsNull) return;
        float t = _duration <= 0f ? 1f : (float)((now - _startAt) / _duration);
        if (t >= 1f || MathF.Abs(viewportW - _viewportW) > 0.5f || MathF.Abs(viewportH - _viewportH) > 0.5f)
        {
            Stop();
            return;
        }
        if (t < 0f) t = 0f;
        float progress = Progress(t);
        float s = progress * (viewportW + viewportH);
        Direction(_direction, viewportW, viewportH, out float sx, out float sy, out float offset);
        DrawOldScene(renderer, viewportW, viewportH, s, sx, sy, offset);
        DrawScanLine(renderer, viewportW, viewportH, s, sx, sy, offset, accent, Light(t));
    }

    internal static float Progress(float t)
    {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        if (t < ReachAt)
            return 0.5f * Ease.OutCubic(t / ReachAt);
        if (t < HoldUntil)
            return 0.5f;
        return 0.5f + 0.5f * Ease.InCubic((t - HoldUntil) / (1f - HoldUntil));
    }

    // 停顿段光晕收紧、核心变亮蓄力；冲刺开始瞬间闪亮，随后随速度拉长拖尾并增强光晕
    private static WipeLight Light(float t)
    {
        if (t < ReachAt)
        {
            return new WipeLight
            {
                TrailWidth = 72f, TrailAlpha = 0.13f,
                GlowWidth = 20f, GlowAlpha = 0.30f,
                CoreHalf = 1.4f, CoreAlpha = 0.95f, CoreMix = 0.62f,
            };
        }
        if (t < HoldUntil)
        {
            float h = Ease.SmoothStep((t - ReachAt) / (HoldUntil - ReachAt));
            return new WipeLight
            {
                TrailWidth = Lerp(72f, 40f, h),
                TrailAlpha = Lerp(0.13f, 0.08f, h),
                GlowWidth = Lerp(20f, 13f, h),
                GlowAlpha = Lerp(0.30f, 0.42f, h),
                CoreHalf = Lerp(1.4f, 1.7f, h),
                CoreAlpha = Lerp(0.95f, 1f, h),
                CoreMix = Lerp(0.62f, 0.78f, h),
            };
        }
        float d = (t - HoldUntil) / (1f - HoldUntil);
        float flare = Ease.SmoothStep(MathF.Min(1f, d / 0.22f));
        float speed = d * d;
        return new WipeLight
        {
            TrailWidth = 40f + 40f * flare + 110f * speed,
            TrailAlpha = 0.08f + 0.08f * flare + 0.06f * speed,
            GlowWidth = 13f + 17f * flare + 16f * speed,
            GlowAlpha = 0.42f + 0.08f * flare + 0.06f * speed,
            CoreHalf = 1.7f + 0.5f * flare,
            CoreAlpha = 1f,
            CoreMix = 0.78f + 0.10f * flare,
        };
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    // 起点角处 d = sx*x + sy*y + offset = 0，对角处 d = w + h；已扫过的区域是 d <= s
    private static void Direction(ThemeWipeDirection direction, float w, float h,
        out float sx, out float sy, out float offset)
    {
        switch (direction)
        {
            case ThemeWipeDirection.TopRightToBottomLeft:
                sx = -1f; sy = 1f; offset = w;
                break;
            case ThemeWipeDirection.BottomLeftToTopRight:
                sx = 1f; sy = -1f; offset = h;
                break;
            case ThemeWipeDirection.BottomRightToTopLeft:
                sx = -1f; sy = -1f; offset = w + h;
                break;
            default:
                sx = 1f; sy = 1f; offset = 0f;
                break;
        }
    }

    // 旧画面只保留未扫过的一侧 d >= s，边界由扫描线盖住
    private void DrawOldScene(GeometryRenderer renderer, float w, float h, float s,
        float sx, float sy, float offset)
    {
        bool flipU = renderer.Caps.FlipU;
        bool flipV = renderer.Caps.FlipV;
        float u0 = 0.5f / _width, u1 = 1f - 0.5f / _width;
        float v0 = 0.5f / _height, v1 = 1f - 0.5f / _height;
        if (flipU) (u0, u1) = (u1, u0);
        if (flipV) (v0, v1) = (v1, v0);

        Span<Vertex> input = stackalloc Vertex[4];
        input[0] = SnapshotVertex(0f, 0f, w, h, u0, u1, v0, v1);
        input[1] = SnapshotVertex(w, 0f, w, h, u0, u1, v0, v1);
        input[2] = SnapshotVertex(w, h, w, h, u0, u1, v0, v1);
        input[3] = SnapshotVertex(0f, h, w, h, u0, u1, v0, v1);

        Span<Vertex> poly = stackalloc Vertex[8];
        int n = 0;
        for (int i = 0; i < 4; i++)
        {
            Vertex a = input[i];
            Vertex b = input[(i + 1) & 3];
            float da = sx * a.X + sy * a.Y + offset - s;
            float db = sx * b.X + sy * b.Y + offset - s;
            if (da >= 0f) poly[n++] = a;
            if ((da >= 0f) != (db >= 0f))
                poly[n++] = LerpVertex(a, b, da / (da - db));
        }
        if (n < 3) return;

        Span<int> indices = stackalloc int[9];
        int ic = 0;
        for (int i = 1; i < n - 1; i++)
        {
            indices[ic++] = 0;
            indices[ic++] = i;
            indices[ic++] = i + 1;
        }
        renderer.SubmitOverlay(_snapshot, poly[..n], indices[..ic]);
    }

    private static Vertex SnapshotVertex(float x, float y, float w, float h,
        float u0, float u1, float v0, float v1)
    {
        float tx = x / w, ty = y / h;
        return new Vertex
        {
            X = x, Y = y, R = 1f, G = 1f, B = 1f, A = 1f,
            U = u0 + (u1 - u0) * tx, V = v0 + (v1 - v0) * ty,
        };
    }

    private static Vertex LerpVertex(in Vertex a, in Vertex b, float t)
    {
        return new Vertex
        {
            X = a.X + (b.X - a.X) * t,
            Y = a.Y + (b.Y - a.Y) * t,
            R = a.R + (b.R - a.R) * t,
            G = a.G + (b.G - a.G) * t,
            B = a.B + (b.B - a.B) * t,
            A = a.A + (b.A - a.A) * t,
            U = a.U + (b.U - a.U) * t,
            V = a.V + (b.V - a.V) * t,
        };
    }

    private static void DrawScanLine(GeometryRenderer renderer, float w, float h, float s,
        float sx, float sy, float offset, in Color accent, in WipeLight light)
    {
        // 线中点取视口中心在 d = s 上的投影
        float cx = w * 0.5f, cy = h * 0.5f;
        float delta = s - (sx * cx + sy * cy + offset);
        float px = cx + sx * delta * 0.5f;
        float py = cy + sy * delta * 0.5f;
        float ext = w + h;
        float ax = px - sy * ext, ay = py + sx * ext;
        float bx = px + sy * ext, by = py - sx * ext;

        var trail = Color.Lerp(accent, Color.White, 0.2f).WithAlpha(light.TrailAlpha);
        var glow = accent.WithAlpha(light.GlowAlpha);
        var core = Color.Lerp(accent, Color.White, light.CoreMix).WithAlpha(light.CoreAlpha);

        Span<Vertex> verts = stackalloc Vertex[16];
        Span<int> indices = stackalloc int[24];
        int vc = 0, ic = 0;
        float u = renderer.WhiteU, v = renderer.WhiteV;

        AppendBand(verts, indices, ref vc, ref ic, ax, ay, bx, by, sx, sy,
            -light.TrailWidth, 0f, trail.WithAlpha(0f), trail, u, v);
        AppendBand(verts, indices, ref vc, ref ic, ax, ay, bx, by, sx, sy,
            -light.GlowWidth, 0f, glow.WithAlpha(0f), glow, u, v);
        AppendBand(verts, indices, ref vc, ref ic, ax, ay, bx, by, sx, sy,
            0f, light.GlowWidth, glow, glow.WithAlpha(0f), u, v);
        AppendBand(verts, indices, ref vc, ref ic, ax, ay, bx, by, sx, sy,
            -light.CoreHalf, light.CoreHalf, core, core, u, v);

        renderer.SubmitOverlay(renderer.Atlas.Texture, verts[..vc], indices[..ic]);
    }

    private static void AppendBand(Span<Vertex> verts, Span<int> indices, ref int vc, ref int ic,
        float ax, float ay, float bx, float by, float sx, float sy,
        float d0, float d1, in Color c0, in Color c1, float u, float v)
    {
        c0.ToFloats(out float r0, out float g0, out float b0, out float a0);
        c1.ToFloats(out float r1, out float g1, out float b1, out float a1);
        float ox0 = d0 * sx * InvSqrt2, oy0 = d0 * sy * InvSqrt2;
        float ox1 = d1 * sx * InvSqrt2, oy1 = d1 * sy * InvSqrt2;
        int b = vc;
        verts[vc++] = new Vertex { X = ax + ox0, Y = ay + oy0, R = r0, G = g0, B = b0, A = a0, U = u, V = v };
        verts[vc++] = new Vertex { X = bx + ox0, Y = by + oy0, R = r0, G = g0, B = b0, A = a0, U = u, V = v };
        verts[vc++] = new Vertex { X = bx + ox1, Y = by + oy1, R = r1, G = g1, B = b1, A = a1, U = u, V = v };
        verts[vc++] = new Vertex { X = ax + ox1, Y = ay + oy1, R = r1, G = g1, B = b1, A = a1, U = u, V = v };
        indices[ic++] = b;
        indices[ic++] = b + 1;
        indices[ic++] = b + 2;
        indices[ic++] = b;
        indices[ic++] = b + 2;
        indices[ic++] = b + 3;
    }

    private void Stop()
    {
        _active = false;
        ReleaseTexture();
    }

    private void ReleaseTexture()
    {
        if (_backend is not null && !_snapshot.IsNull)
            _backend.DestroyTexture(_snapshot);
        _snapshot = TextureHandle.Null;
        _width = 0;
        _height = 0;
    }

    public void Dispose()
    {
        Stop();
        _backend = null;
    }
}
