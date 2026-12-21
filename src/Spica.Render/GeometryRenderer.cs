using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Render;

public sealed unsafe class GeometryRenderer : IDisposable
{
    private readonly IRenderBackend _backend;
    private readonly Atlas _atlas;
    private readonly StyleAtlas _styleAtlas;
    private readonly IconAtlas _icons;
    private readonly BackdropBlur _backdrop;
    private int[] _indices = new int[1 << 16];
    private int _indicesReady = 0;

    private int[] _bandIndices = new int[1 << 16];
    private int _bandIndexCount = 0;
    private Vertex[] _bandVertices = new Vertex[1 << 15];
    private int _bandVertexCount = 0;

    private struct ClipPoint
    {
        public float X, Y;

        public ClipPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public Atlas Atlas => _atlas;
    public StyleAtlas StyleAtlas => _styleAtlas;
    public IconAtlas Icons => _icons;
    public BackdropBlur Backdrop => _backdrop;
    public IRenderBackend Backend => _backend;

    /// <summary>Atlas coordinates of the solid white texel sampled by solid-color primitives.</summary>
    public float WhiteU { get; }

    /// <summary>Atlas coordinates of the solid white texel sampled by solid-color primitives.</summary>
    public float WhiteV { get; }
    public int LastVertexCount { get; private set; }
    public bool LastOk { get; private set; }
    private bool _reportedError;
    private FrameDiagnostics? _diag;
    public int DrawCallsThisFrame { get; private set; }
    private float _viewW, _viewH;

    public BackendCaps Caps => _backend.Caps;

    public float DpiScale
    {
        get => _styleAtlas.Dpi;
        set
        {
            if (MathF.Abs(value - _styleAtlas.Dpi) < 0.01f) return;
            _atlas.ResetStyleRegion();
            var white = _atlas.AllocateStyle(4, 4);
            _atlas.FillSolid(white, 255, 255, 255, 255);
            _styleAtlas.Dpi = value;
            _atlas.ResetIconRegion();
            _icons.Clear();
            _backdrop.Clear();
        }
    }

    [Obsolete("Use Caps.FlipU instead. Kept for existing hosts.")]
    public bool FlipGlyphU => Caps.FlipU;

    public GeometryRenderer(IRenderBackend backend, int atlasSize = 1024, float dpi = 1f)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _atlas = new Atlas(backend, atlasSize);

        int styleReserve = Math.Min(512, Math.Max(256, atlasSize / 8));
        _atlas.ReserveStyle(styleReserve);
        _atlas.ReserveIcons(Math.Min(256, Math.Max(64, atlasSize / 16)));

        var white = _atlas.AllocateStyle(4, 4);
        _atlas.FillSolid(white, 255, 255, 255, 255);
        WhiteU = (white.U0 + white.U1) * 0.5f;
        WhiteV = (white.V0 + white.V1) * 0.5f;

        _styleAtlas = new StyleAtlas(_atlas, dpi);
        _icons = new IconAtlas(_atlas);
        _backdrop = new BackdropBlur(_atlas, _backend);
    }

    public void Submit(in Ui ui)
    {
        DrawCallsThisFrame = 0;
        LastOk = true;
        _viewW = ui.Context.ViewportW;
        _viewH = ui.Context.ViewportH;
        _diag = ui.Context.Diagnostics;
        _diag.Vertices = ui.VertexCount;
        _diag.ClipSpans = ui.Context.SpanCount;

        var verts = ui.Vertices;
        int vcount = verts.Length;
        if (vcount == 0) { LastVertexCount = 0; return; }

        _atlas.Upload();

        var spans = ui.Context.Spans;
        int clipCount = ui.Context.SpanCount;

        int cursor = 0;
        for (int i = 0; i < clipCount; i++)
        {
            var span = spans[i];
            if (span.Start > cursor) Emit(verts, cursor, span.Start - cursor, default);
            // 空裁剪交集表示整段不可见，不能当成没有裁剪而整块画出来
            if (!span.Clip.IsEmpty)
            {
                if (span.Radius > 0f)
                    EmitRounded(verts, span.Start, span.End - span.Start, span.Clip, span.Radius);
                else
                    Emit(verts, span.Start, span.End - span.Start, span.Clip);
            }
            cursor = span.End;
        }
        if (cursor < vcount) Emit(verts, cursor, vcount - cursor, default);

        LastVertexCount = vcount;

        if (_backdrop.HasRequests) _backdrop.Capture(ui.Context.ViewportW, ui.Context.ViewportH, DpiScale);
    }

    /// <summary>场景提交后的整帧叠加层：不经过裁剪段，直接叠加在画面最上层</summary>
    public bool SubmitOverlay(TextureHandle texture, ReadOnlySpan<Vertex> vertices, ReadOnlySpan<int> indices)
    {
        if (vertices.IsEmpty || indices.IsEmpty) return true;
        bool ok = _backend.DrawGeometry(texture, vertices, indices, null);
        DrawCallsThisFrame++;
        if (_diag is { } diag) diag.DrawCalls = DrawCallsThisFrame;
        if (!ok)
        {
            LastOk = false;
            if (!_reportedError)
            {
                _reportedError = true;
                Console.WriteLine($"[Render] DrawGeometry failed: {_backend.LastError}");
            }
        }
        return ok;
    }

    private void Emit(ReadOnlySpan<Vertex> verts, int start, int count, in Rect clip)
    {
        if (start < 0 || count <= 0 || start + count > verts.Length) return;

        int quads = count / 4;
        if (quads == 0) return;

        Rect? scissor = null;
        if (clip.W > 0f && clip.H > 0f)
        {
            var c = clip;
            if (!ClampToViewport(ref c)) return;
            scissor = c;
        }

        EnsureIndices(quads);


        bool ok = _backend.DrawGeometry(
            _atlas.Texture,
            verts.Slice(start, quads * 4),
            _indices.AsSpan(0, quads * 6),
            scissor);

        DrawCallsThisFrame++;
        if (_diag is { } diag)
            diag.DrawCalls = DrawCallsThisFrame;
        if (!ok)
        {
            LastOk = false;
            if (!_reportedError)
            {
                _reportedError = true;
                Console.WriteLine($"[Render] DrawGeometry failed: {_backend.LastError}");
            }
        }
    }

    // 圆角裁剪没有 stencil/MSAA：把圆角矩形拆成内缩 0.5 物理像素的实心区
    // 加一圈 1 物理像素宽的羽化环，CPU 裁内容时给环上顶点乘覆盖率 alpha，
    // 让光栅化在边缘插值出抗锯齿；所有块合并成一次提交。
    private void EmitRounded(ReadOnlySpan<Vertex> verts, int start, int count, in Rect clip, float radius)
    {
        if (clip.W <= 0f || clip.H <= 0f) return;
        float r = MathF.Min(radius, MathF.Min(clip.W, clip.H) * 0.5f);
        float dpi = _styleAtlas.Dpi > 0f ? _styleAtlas.Dpi : 1f;
        float inset = 0.5f / dpi;
        if (r <= inset) { Emit(verts, start, count, clip); return; }

        if (!TouchesCornerArcs(verts, start, count, in clip, r))
        {
            Emit(verts, start, count, clip);
            return;
        }

        float ix = clip.X + inset, iy = clip.Y + inset;
        float iw = clip.W - inset * 2f, ih = clip.H - inset * 2f;
        if (iw <= 0f || ih <= 0f)
        {
            Emit(verts, start, count, clip);
            return;
        }

        float ri = r - inset;
        if (ri <= 0f)
        {
            Emit(verts, start, count, clip);
            return;
        }
        float ro = r + inset;

        float arcPx = MathF.PI * 0.5f * ri * dpi;
        int segs = Math.Clamp((int)MathF.Ceiling(arcPx / 2f), 1, 256);

        _bandVertexCount = 0;
        _bandIndexCount = 0;

        Span<Vertex> poly = stackalloc Vertex[12];
        Span<Vertex> tmp = stackalloc Vertex[12];
        Span<ClipPoint> cell = stackalloc ClipPoint[4];

        float cxL = clip.X + r, cxR = clip.Right - r;
        float cyT = clip.Y + r, cyB = clip.Bottom - r;

        // 内缩实心区：上下圆角区按 <=2 物理像素弧段分带，中段合并成整块
        for (int k = 0; k < segs; k++)
        {
            QuarterArc(k, segs, out float s0, out float c0);
            QuarterArc(k + 1, segs, out float s1, out float c1);
            float y0 = cyT - ri * c0, y1 = cyT - ri * c1;
            cell[0] = new ClipPoint(cxL - ri * s0, y0);
            cell[1] = new ClipPoint(cxR + ri * s0, y0);
            cell[2] = new ClipPoint(cxR + ri * s1, y1);
            cell[3] = new ClipPoint(cxL - ri * s1, y1);
            AppendClippedCell(verts, start, count, cell, feather: false, in clip, r, dpi, poly, tmp);
        }

        if (clip.H - r * 2f > 1e-4f)
        {
            cell[0] = new ClipPoint(ix, cyT);
            cell[1] = new ClipPoint(ix + iw, cyT);
            cell[2] = new ClipPoint(ix + iw, cyB);
            cell[3] = new ClipPoint(ix, cyB);
            AppendClippedCell(verts, start, count, cell, feather: false, in clip, r, dpi, poly, tmp);
        }

        for (int k = 0; k < segs; k++)
        {
            QuarterArc(k, segs, out float s0, out float c0);
            QuarterArc(k + 1, segs, out float s1, out float c1);
            float y0 = cyB + ri * s0, y1 = cyB + ri * s1;
            cell[0] = new ClipPoint(cxL - ri * c0, y0);
            cell[1] = new ClipPoint(cxR + ri * c0, y0);
            cell[2] = new ClipPoint(cxR + ri * c1, y1);
            cell[3] = new ClipPoint(cxL - ri * c1, y1);
            AppendClippedCell(verts, start, count, cell, feather: false, in clip, r, dpi, poly, tmp);
        }

        // 羽化环：四条直边各一块，四个圆角按同样弧段分块，外沿 alpha=0 内沿 alpha=1
        float ox = clip.X - inset, oy = clip.Y - inset;
        float orx = clip.Right + inset, oby = clip.Bottom + inset;
        if (clip.W - r * 2f > 1e-4f)
        {
            cell[0] = new ClipPoint(cxL, oy);
            cell[1] = new ClipPoint(cxR, oy);
            cell[2] = new ClipPoint(cxR, iy);
            cell[3] = new ClipPoint(cxL, iy);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);

            cell[0] = new ClipPoint(cxL, iy + ih);
            cell[1] = new ClipPoint(cxR, iy + ih);
            cell[2] = new ClipPoint(cxR, oby);
            cell[3] = new ClipPoint(cxL, oby);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);
        }

        if (clip.H - r * 2f > 1e-4f)
        {
            cell[0] = new ClipPoint(ox, cyT);
            cell[1] = new ClipPoint(ix, cyT);
            cell[2] = new ClipPoint(ix, cyB);
            cell[3] = new ClipPoint(ox, cyB);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);

            cell[0] = new ClipPoint(ix + iw, cyT);
            cell[1] = new ClipPoint(orx, cyT);
            cell[2] = new ClipPoint(orx, cyB);
            cell[3] = new ClipPoint(ix + iw, cyB);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);
        }

        for (int k = 0; k < segs; k++)
        {
            QuarterArc(k, segs, out float s0, out float c0);
            QuarterArc(k + 1, segs, out float s1, out float c1);

            cell[0] = new ClipPoint(cxL - ri * s0, cyT - ri * c0);
            cell[1] = new ClipPoint(cxL - ro * s0, cyT - ro * c0);
            cell[2] = new ClipPoint(cxL - ro * s1, cyT - ro * c1);
            cell[3] = new ClipPoint(cxL - ri * s1, cyT - ri * c1);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);

            cell[0] = new ClipPoint(cxR + ri * s0, cyT - ri * c0);
            cell[1] = new ClipPoint(cxR + ro * s0, cyT - ro * c0);
            cell[2] = new ClipPoint(cxR + ro * s1, cyT - ro * c1);
            cell[3] = new ClipPoint(cxR + ri * s1, cyT - ri * c1);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);

            cell[0] = new ClipPoint(cxL - ri * c0, cyB + ri * s0);
            cell[1] = new ClipPoint(cxL - ro * c0, cyB + ro * s0);
            cell[2] = new ClipPoint(cxL - ro * c1, cyB + ro * s1);
            cell[3] = new ClipPoint(cxL - ri * c1, cyB + ri * s1);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);

            cell[0] = new ClipPoint(cxR + ri * c0, cyB + ri * s0);
            cell[1] = new ClipPoint(cxR + ro * c0, cyB + ro * s0);
            cell[2] = new ClipPoint(cxR + ro * c1, cyB + ro * s1);
            cell[3] = new ClipPoint(cxR + ri * c1, cyB + ri * s1);
            AppendClippedCell(verts, start, count, cell, feather: true, in clip, r, dpi, poly, tmp);
        }

        if (_bandVertexCount == 0) return;

        var overall = clip;
        if (!ClampToViewport(ref overall)) return;
        bool ok = _backend.DrawGeometry(
            _atlas.Texture,
            _bandVertices.AsSpan(0, _bandVertexCount),
            _bandIndices.AsSpan(0, _bandIndexCount),
            overall);

        DrawCallsThisFrame++;
        if (_diag is { } diag)
            diag.DrawCalls = DrawCallsThisFrame;
        if (!ok)
        {
            LastOk = false;
            if (!_reportedError)
            {
                _reportedError = true;
                Console.WriteLine($"[Render] DrawGeometry failed: {_backend.LastError}");
            }
        }
    }

    private static void QuarterArc(int index, int segments, out float sin, out float cos)
    {
        if (index <= 0) { sin = 0f; cos = 1f; return; }
        if (index >= segments) { sin = 1f; cos = 0f; return; }
        float angle = MathF.PI * 0.5f * index / segments;
        sin = MathF.Sin(angle);
        cos = MathF.Cos(angle);
    }

    private static float RoundedMaskAlpha(float x, float y, in Rect clip, float radius, float dpi)
    {
        float cx = clip.X + clip.W * 0.5f, cy = clip.Y + clip.H * 0.5f;
        float hx = MathF.Max(0f, clip.W * 0.5f - radius);
        float hy = MathF.Max(0f, clip.H * 0.5f - radius);
        float qx = MathF.Abs(x - cx) - hx;
        float qy = MathF.Abs(y - cy) - hy;
        float ox = MathF.Max(qx, 0f), oy = MathF.Max(qy, 0f);
        float dist = MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0f) - radius;
        return Math.Clamp(0.5f - dist * dpi, 0f, 1f);
    }

    private static bool TouchesCornerArcs(ReadOnlySpan<Vertex> verts, int start, int count,
        in Rect clip, float radius)
    {
        int quads = count / 4;

        float lx = clip.X + radius, rx = clip.Right - radius;
        float ty = clip.Y + radius, by = clip.Bottom - radius;

        for (int q = 0; q < quads; q++)
        {
            int vi = start + q * 4;
            ref readonly var v0 = ref verts[vi];
            ref readonly var v1 = ref verts[vi + 1];
            ref readonly var v2 = ref verts[vi + 2];
            ref readonly var v3 = ref verts[vi + 3];

            float qx0 = MathF.Min(MathF.Min(v0.X, v1.X), MathF.Min(v2.X, v3.X));
            float qx1 = MathF.Max(MathF.Max(v0.X, v1.X), MathF.Max(v2.X, v3.X));
            float qy0 = MathF.Min(MathF.Min(v0.Y, v1.Y), MathF.Min(v2.Y, v3.Y));
            float qy1 = MathF.Max(MathF.Max(v0.Y, v1.Y), MathF.Max(v2.Y, v3.Y));

            if (qx0 < lx && qy0 < ty && OutsideArc(qx0, qx1, qy0, qy1, lx, ty, radius, left: true, top: true)) return true;
            if (qx1 > rx && qy0 < ty && OutsideArc(qx0, qx1, qy0, qy1, rx, ty, radius, left: false, top: true)) return true;
            if (qx0 < lx && qy1 > by && OutsideArc(qx0, qx1, qy0, qy1, lx, by, radius, left: true, top: false)) return true;
            if (qx1 > rx && qy1 > by && OutsideArc(qx0, qx1, qy0, qy1, rx, by, radius, left: false, top: false)) return true;
        }
        return false;
    }

    // 视口外的裁剪矩形会让 SDL 关掉裁剪，整块画出来
    // 圆角分块提交也需要一个有效的整体 scissor，裁剪前先夹进视口
    private bool ClampToViewport(ref Rect clip)
    {
        if (_viewW <= 0f || _viewH <= 0f) return true;
        float x0 = MathF.Max(clip.X, 0f), y0 = MathF.Max(clip.Y, 0f);
        float x1 = MathF.Min(clip.Right, _viewW), y1 = MathF.Min(clip.Bottom, _viewH);
        if (x1 <= x0 || y1 <= y0) return false;
        clip = new Rect(x0, y0, x1 - x0, y1 - y0);
        return true;
    }

    private static bool OutsideArc(float qx0, float qx1, float qy0, float qy1,
        float arcX, float arcY, float radius, bool left, bool top)
    {
        float r2 = radius * radius;
        float ax0 = left ? arcX - radius : arcX;
        float ax1 = left ? arcX : arcX + radius;
        float ay0 = top ? arcY - radius : arcY;
        float ay1 = top ? arcY : arcY + radius;
        float ox0 = MathF.Max(qx0, ax0);
        float ox1 = MathF.Min(qx1, ax1);
        float oy0 = MathF.Max(qy0, ay0);
        float oy1 = MathF.Min(qy1, ay1);
        if (ox1 <= ox0 || oy1 <= oy0) return false;

        float maxDistSq = 0f;
        for (int i = 0; i < 2; i++)
        {
            float px = i == 0 ? ox0 : ox1;
            for (int j = 0; j < 2; j++)
            {
                float py = j == 0 ? oy0 : oy1;
                float dx = px - arcX;
                float dy = py - arcY;
                float d = dx * dx + dy * dy;
                if (d > maxDistSq) maxDistSq = d;
            }
        }
        return maxDistSq > r2;
    }

    private void AppendClippedCell(ReadOnlySpan<Vertex> verts, int start, int count,
        ReadOnlySpan<ClipPoint> cell, bool feather, in Rect clip, float radius, float dpi,
        Span<Vertex> poly, Span<Vertex> tmp)
    {
        if (start < 0 || count <= 0 || start + count > verts.Length) return;
        int quads = count / 4;
        if (quads == 0 || cell.Length != 4) return;

        float area2 = 0f;
        float minX = cell[0].X, maxX = cell[0].X;
        float minY = cell[0].Y, maxY = cell[0].Y;
        for (int i = 0; i < 4; i++)
        {
            var a = cell[i];
            var b = cell[(i + 1) & 3];
            area2 += a.X * b.Y - b.X * a.Y;
            if (a.X < minX) minX = a.X;
            if (a.X > maxX) maxX = a.X;
            if (a.Y < minY) minY = a.Y;
            if (a.Y > maxY) maxY = a.Y;
        }
        if (MathF.Abs(area2) < 1e-7f) return;
        float sign = area2 > 0f ? 1f : -1f;
        var bounds = new Rect(minX, minY, maxX - minX, maxY - minY);

        for (int q = 0; q < quads; q++)
        {
            int vi = start + q * 4;
            if (!QuadIntersects(verts, vi, in bounds)) continue;

            poly[0] = verts[vi + 0];
            poly[1] = verts[vi + 1];
            poly[2] = verts[vi + 2];
            poly[3] = verts[vi + 3];
            int n = 4;
            for (int e = 0; e < 4; e++)
            {
                var a = cell[e];
                var b = cell[(e + 1) & 3];
                float dx = b.X - a.X, dy = b.Y - a.Y;
                n = (e & 1) == 0
                    ? ClipEdge(poly, tmp, n, a.X, a.Y, dx, dy, sign)
                    : ClipEdge(tmp, poly, n, a.X, a.Y, dx, dy, sign);
                if (n < 3) break;
            }
            if (n < 3) continue;

            EnsureBandVertexCapacity(_bandVertexCount + n);
            int baseVertex = _bandVertexCount;
            for (int i = 0; i < n; i++)
            {
                var v = poly[i];
                if (feather) v.A *= RoundedMaskAlpha(v.X, v.Y, in clip, radius, dpi);
                _bandVertices[baseVertex + i] = v;
            }
            _bandVertexCount += n;

            EnsureBandIndexCapacity(_bandIndexCount + (n - 2) * 3);
            for (int i = 1; i < n - 1; i++)
            {
                _bandIndices[_bandIndexCount++] = baseVertex;
                _bandIndices[_bandIndexCount++] = baseVertex + i;
                _bandIndices[_bandIndexCount++] = baseVertex + i + 1;
            }
        }
    }

    private static int ClipEdge(ReadOnlySpan<Vertex> src, Span<Vertex> dst, int count,
        float ax, float ay, float dx, float dy, float sign)
    {
        int outCount = 0;
        for (int i = 0; i < count; i++)
        {
            var a = src[i];
            var b = src[i + 1 == count ? 0 : i + 1];
            float sa = (dx * (a.Y - ay) - dy * (a.X - ax)) * sign;
            float sb = (dx * (b.Y - ay) - dy * (b.X - ax)) * sign;
            bool aIn = sa >= 0f;
            bool bIn = sb >= 0f;
            if (aIn) dst[outCount++] = a;
            if (aIn != bIn)
            {
                float t = sa / (sa - sb);
                dst[outCount++] = LerpVertex(in a, in b, t);
            }
        }
        return outCount;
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

    private static bool QuadIntersects(ReadOnlySpan<Vertex> verts, int vi, in Rect band)
    {
        ref readonly var v0 = ref verts[vi];
        ref readonly var v1 = ref verts[vi + 1];
        ref readonly var v2 = ref verts[vi + 2];
        ref readonly var v3 = ref verts[vi + 3];

        float minY = MathF.Min(MathF.Min(v0.Y, v1.Y), MathF.Min(v2.Y, v3.Y));
        float maxY = MathF.Max(MathF.Max(v0.Y, v1.Y), MathF.Max(v2.Y, v3.Y));
        if (maxY < band.Y || minY > band.Bottom) return false;

        float minX = MathF.Min(MathF.Min(v0.X, v1.X), MathF.Min(v2.X, v3.X));
        float maxX = MathF.Max(MathF.Max(v0.X, v1.X), MathF.Max(v2.X, v3.X));
        if (maxX < band.X || minX > band.Right) return false;

        return true;
    }

    private void EnsureIndices(int quads)
    {
        int needed = quads * 6;
        if (needed > _indices.Length)
        {
            int newSize = _indices.Length;
            while (newSize < needed) newSize *= 2;
            Array.Resize(ref _indices, newSize);
        }
        FillIndices(_indices, ref _indicesReady, quads);
    }

    private void EnsureBandVertexCapacity(int needed)
    {
        if (needed <= _bandVertices.Length) return;
        int newSize = _bandVertices.Length;
        while (newSize < needed) newSize *= 2;
        Array.Resize(ref _bandVertices, newSize);
    }

    private void EnsureBandIndexCapacity(int needed)
    {
        if (needed <= _bandIndices.Length) return;
        int newSize = _bandIndices.Length;
        while (newSize < needed) newSize *= 2;
        Array.Resize(ref _bandIndices, newSize);
    }

    private static void FillIndices(int[] indices, ref int ready, int quads)
    {
        for (int q = ready; q < quads; q++)
        {
            int b = q * 4;
            int i = q * 6;
            indices[i + 0] = b + 0;
            indices[i + 1] = b + 1;
            indices[i + 2] = b + 2;
            indices[i + 3] = b + 0;
            indices[i + 4] = b + 2;
            indices[i + 5] = b + 3;
        }
        if (quads > ready) ready = quads;
    }

    // atlas 纹理挂在 renderer 上，销毁顺序必须 atlas -> renderer
    public void Dispose()
    {
        _atlas.Dispose();
        _backend.Dispose();
    }

}
