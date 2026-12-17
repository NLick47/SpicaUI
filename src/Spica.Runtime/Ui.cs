using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

public ref struct Ui
{
    private readonly UiContext _ctx;

    public Ui(UiContext ctx) => _ctx = ctx;

    public readonly UiContext Context => _ctx;
    public readonly Theme Theme => _ctx.Theme;
    public readonly InputSnapshot Input => _ctx.Input;
    public readonly double Now => _ctx.Now;
    public readonly float Dt => (float)(_ctx.Now - _ctx.PrevNow);
    public readonly int VertexCount => _ctx.VertexCount;
    public readonly GlyphTable? Glyphs => _ctx.Glyphs;
    public readonly ReadOnlySpan<Vertex> Vertices => _ctx.Vertices.AsSpan(0, _ctx.VertexCount);

    public readonly Span<char> RentText(int length) => _ctx.RentText(length);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Push(in Vertex v)
    {
        if (_ctx.MeasureOnly || _ctx.LayerAlpha <= 0f) return;
        var vertex = v;
        if (_ctx.LayerAlpha < 1f) vertex.A *= _ctx.LayerAlpha;
        if (_ctx.LayerScale != 1f || _ctx.LayerOffsetX != 0f || _ctx.LayerOffsetY != 0f)
        {
            vertex.X = vertex.X * _ctx.LayerScale + _ctx.LayerOffsetX;
            vertex.Y = vertex.Y * _ctx.LayerScale + _ctx.LayerOffsetY;
        }
        _ctx.EnsureVertexCapacity(1);
        _ctx.Vertices[_ctx.VertexCount++] = vertex;
    }

    public readonly void PushQuad(in Rect r, float u0, float v0, float u1, float v1, in Color c)
    {
        c.ToFloats(out float cr, out float cg, out float cb, out float ca);
        PushQuadCore(r, u0, v0, u1, v1, cr, cg, cb, ca);
    }

    public readonly void PushTexture(in AtlasRect src, in Rect dst, in Color tint)
    {
        if (!src.IsValid || dst.IsEmpty) return;
        bool flip = _ctx.Caps.FlipU;
        float u0 = flip ? src.U1 : src.U0;
        float u1 = flip ? src.U0 : src.U1;
        PushQuad(dst, u0, src.V0, u1, src.V1, tint);
    }

    // 旋转贴图四角按左上右下左下给，纹理坐标一一对应
    public readonly void PushTextureCorners(in AtlasRect src,
        float x0, float y0, float x1, float y1,
        float x2, float y2, float x3, float y3, in Color tint)
    {
        if (!src.IsValid || _ctx.MeasureOnly || _ctx.LayerAlpha <= 0f) return;
        bool flip = _ctx.Caps.FlipU;
        float u0 = flip ? src.U1 : src.U0;
        float u1 = flip ? src.U0 : src.U1;
        _ctx.EnsureVertexCapacity(4);
        var verts = _ctx.Vertices;
        int i = _ctx.VertexCount;
        verts[i + 0] = MakeVertex(x0, y0, u0, src.V0, tint);
        verts[i + 1] = MakeVertex(x1, y1, u1, src.V0, tint);
        verts[i + 2] = MakeVertex(x2, y2, u1, src.V1, tint);
        verts[i + 3] = MakeVertex(x3, y3, u0, src.V1, tint);
        _ctx.VertexCount = i + 4;
    }

    public readonly void PushQuadCorners(
        float x0, float y0, float x1, float y1,
        float x2, float y2, float x3, float y3,
        in Color color)
    {
        if (_ctx.MeasureOnly || _ctx.LayerAlpha <= 0f) return;
        _ctx.EnsureVertexCapacity(4);
        var verts = _ctx.Vertices;
        int i = _ctx.VertexCount;
        float u = _ctx.WhiteU;
        float v = _ctx.WhiteV;
        verts[i + 0] = MakeVertex(x0, y0, u, v, color);
        verts[i + 1] = MakeVertex(x1, y1, u, v, color);
        verts[i + 2] = MakeVertex(x2, y2, u, v, color);
        verts[i + 3] = MakeVertex(x3, y3, u, v, color);
        _ctx.VertexCount = i + 4;
    }

    public readonly void PushQuadGradient(
        in Rect r, float u0, float v0, float u1, float v1,
        in Color tl, in Color tr, in Color br, in Color bl)
    {
        if (_ctx.MeasureOnly || _ctx.LayerAlpha <= 0f) return;
        _ctx.EnsureVertexCapacity(4);
        var verts = _ctx.Vertices;
        int i = _ctx.VertexCount;

        verts[i + 0] = MakeVertex(r.X, r.Y, u0, v0, tl);
        verts[i + 1] = MakeVertex(r.Right, r.Y, u1, v0, tr);
        verts[i + 2] = MakeVertex(r.Right, r.Bottom, u1, v1, br);
        verts[i + 3] = MakeVertex(r.X, r.Bottom, u0, v1, bl);
        _ctx.VertexCount = i + 4;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly void PushQuadCore(in Rect r, float u0, float v0, float u1, float v1,
        float cr, float cg, float cb, float ca)
    {
        if (_ctx.MeasureOnly || _ctx.LayerAlpha <= 0f) return;
        _ctx.EnsureVertexCapacity(4);
        var verts = _ctx.Vertices;
        int i = _ctx.VertexCount;
        float x0 = r.X, y0 = r.Y, x1 = r.Right, y1 = r.Bottom;
        if (_ctx.LayerScale != 1f || _ctx.LayerOffsetX != 0f || _ctx.LayerOffsetY != 0f)
        {
            x0 = x0 * _ctx.LayerScale + _ctx.LayerOffsetX;
            x1 = x1 * _ctx.LayerScale + _ctx.LayerOffsetX;
            y0 = y0 * _ctx.LayerScale + _ctx.LayerOffsetY;
            y1 = y1 * _ctx.LayerScale + _ctx.LayerOffsetY;
        }
        if (_ctx.LayerAlpha < 1f) ca *= _ctx.LayerAlpha;

        verts[i + 0] = new Vertex { X = x0, Y = y0, R = cr, G = cg, B = cb, A = ca, U = u0, V = v0 };
        verts[i + 1] = new Vertex { X = x1, Y = y0, R = cr, G = cg, B = cb, A = ca, U = u1, V = v0 };
        verts[i + 2] = new Vertex { X = x1, Y = y1, R = cr, G = cg, B = cb, A = ca, U = u1, V = v1 };
        verts[i + 3] = new Vertex { X = x0, Y = y1, R = cr, G = cg, B = cb, A = ca, U = u0, V = v1 };
        _ctx.VertexCount = i + 4;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly Vertex MakeVertex(float x, float y, float u, float v, in Color c)
    {
        c.ToFloats(out float r, out float g, out float b, out float a);
        if (_ctx.LayerAlpha < 1f) a *= _ctx.LayerAlpha;
        if (_ctx.LayerScale != 1f || _ctx.LayerOffsetX != 0f || _ctx.LayerOffsetY != 0f)
        {
            x = x * _ctx.LayerScale + _ctx.LayerOffsetX;
            y = y * _ctx.LayerScale + _ctx.LayerOffsetY;
        }
        return new Vertex { X = x, Y = y, R = r, G = g, B = b, A = a, U = u, V = v };
    }

    public readonly float Anim(double startedAt, double duration)
        => Anim(startedAt, duration, EaseKind.Linear);

    public readonly float Anim(double startedAt, double duration, EaseKind ease)
    {
        if (!_ctx.AnimationsEnabled) return 1f;
        if (startedAt < 0) return 1f;
        if (duration <= 0) return 1f;
        double t = (_ctx.Now - startedAt) / duration;
        if (t >= 1.0) return 1f;
        if (t < 0.0) t = 0.0;
        _ctx.RequestWake(startedAt + duration);
        return Ease.Apply(ease, (float)t);
    }

    public readonly void WakeAt(double when) => _ctx.RequestWake(when);

    /// <summary>主题切换时调用：下一帧起用扫描线把新主题从指定角扫向对角</summary>
    public readonly void RequestThemeWipe(float seconds = 0.9f,
        ThemeWipeDirection direction = ThemeWipeDirection.TopLeftToBottomRight)
        => _ctx.RequestThemeWipe(seconds, direction);
}
