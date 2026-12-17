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

    private static readonly bool FastClipBands =
        Environment.GetEnvironmentVariable("SPICA_CLIP_QUALITY") == "fast"
        || Environment.GetEnvironmentVariable("SPICA_CLIP_FAST") is not null;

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

    // 场景提交后的整帧过渡层：不经过裁剪段，直接叠加在画面最上层
    internal bool SubmitOverlay(TextureHandle texture, ReadOnlySpan<Vertex> vertices, ReadOnlySpan<int> indices)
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

    private void EmitRounded(ReadOnlySpan<Vertex> verts, int start, int count, in Rect clip, float radius)
    {
        if (clip.W <= 0f || clip.H <= 0f) return;
        float r = MathF.Min(radius, MathF.Min(clip.W, clip.H) * 0.5f);
        if (r <= 0.5f) { Emit(verts, start, count, clip); return; }

        if (!TouchesCornerArcs(verts, start, count, in clip, r))
        {
            Emit(verts, start, count, clip);
            return;
        }

        // 横带只决定圆角轮廓，裁剪在 CPU 上做，所有带合并成一次提交
        // 否则每带一次 DrawGeometry，大圆角会拆出大量 draw call
        // SPICA_CLIP_QUALITY=fast 退回粗带
        // 带的边界落在整数逻辑像素，否则半透明重叠处会出现细横纹
        // 缩进取带的中线，弧线上下误差对半分
        float strip = FastClipBands ? Math.Max(4f, r * 0.5f) : 2f;
        float top = MathF.Floor(clip.Y);
        float midTop = MathF.Round(clip.Y + r);
        float midBottom = MathF.Round(clip.Bottom - r);
        float bottom = MathF.Ceiling(clip.Bottom);

        _bandVertexCount = 0;
        _bandIndexCount = 0;

        var mid = new Rect(clip.X, midTop, clip.W, MathF.Max(0f, midBottom - midTop));
        AppendBand(verts, start, count, mid);

        float next = top;
        for (float y = top; y < midTop; y = next)
        {
            float cy = clip.Y + r;
            bool steep = MathF.Abs(y + 1f - cy) > r * 0.7f;
            next = MathF.Min(y + (!FastClipBands && steep ? 1f : strip), midTop);
            float v = MathF.Min(1f, MathF.Abs((y + next) * 0.5f - cy) / r);
            float dx = r - r * MathF.Sqrt(MathF.Max(0f, 1f - v * v));
            var band = new Rect(clip.X + dx, y, MathF.Max(0f, clip.W - dx * 2f), next - y);
            AppendBand(verts, start, count, band);
        }

        float prev = bottom;
        for (float y = bottom; y > midBottom; y = prev)
        {
            float cy = clip.Bottom - r;
            bool steep = MathF.Abs(y - 1f - cy) > r * 0.7f;
            prev = MathF.Max(y - (!FastClipBands && steep ? 1f : strip), midBottom);
            float v = MathF.Min(1f, MathF.Abs((prev + y) * 0.5f - cy) / r);
            float dx = r - r * MathF.Sqrt(MathF.Max(0f, 1f - v * v));
            var band = new Rect(clip.X + dx, prev, MathF.Max(0f, clip.W - dx * 2f), y - prev);
            AppendBand(verts, start, count, band);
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

            if (qx0 < lx && qy0 < ty && OutsideArc(qx0, qx1, qy0, qy1, lx, ty, radius)) return true;
            if (qx1 > rx && qy0 < ty && OutsideArc(qx0, qx1, qy0, qy1, rx, ty, radius)) return true;
            if (qx0 < lx && qy1 > by && OutsideArc(qx0, qx1, qy0, qy1, lx, by, radius)) return true;
            if (qx1 > rx && qy1 > by && OutsideArc(qx0, qx1, qy0, qy1, rx, by, radius)) return true;
        }
        return false;
    }

    // 视口外的裁剪矩形会让 SDL 关掉裁剪，整块画出来
    // 圆角横带会把同一块内容叠画多遍，裁剪前先夹进视口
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
        float arcX, float arcY, float radius)
    {
        float r2 = radius * radius;
        float ox0 = MathF.Max(qx0, arcX - radius);
        float ox1 = MathF.Min(qx1, arcX);
        float oy0 = MathF.Max(qy0, arcY - radius);
        float oy1 = MathF.Min(qy1, arcY);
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

    private void AppendBand(ReadOnlySpan<Vertex> verts, int start, int count, in Rect band)
    {
        if (band.W <= 0f || band.H <= 0f) return;
        if (start < 0 || count <= 0 || start + count > verts.Length) return;

        var clipped = band;
        if (!ClampToViewport(ref clipped)) return;

        // 和原 scissor 一样按像素取整，保证边缘覆盖与之前一致
        float x0 = MathF.Floor(clipped.X), y0 = MathF.Floor(clipped.Y);
        float x1 = MathF.Ceiling(clipped.Right), y1 = MathF.Ceiling(clipped.Bottom);
        if (x1 <= x0 || y1 <= y0) return;

        int quads = count / 4;
        if (quads == 0) return;

        Span<Vertex> poly = stackalloc Vertex[12];
        Span<Vertex> tmp = stackalloc Vertex[12];

        for (int q = 0; q < quads; q++)
        {
            int vi = start + q * 4;
            if (!QuadIntersects(verts, vi, in band)) continue;

            poly[0] = verts[vi + 0];
            poly[1] = verts[vi + 1];
            poly[2] = verts[vi + 2];
            poly[3] = verts[vi + 3];
            int n = 4;

            n = ClipPlane(poly, tmp, n, 0, x0, keepGreater: true);
            if (n < 3) continue;
            n = ClipPlane(tmp, poly, n, 0, x1, keepGreater: false);
            if (n < 3) continue;
            n = ClipPlane(poly, tmp, n, 1, y0, keepGreater: true);
            if (n < 3) continue;
            n = ClipPlane(tmp, poly, n, 1, y1, keepGreater: false);
            if (n < 3) continue;

            EnsureBandVertexCapacity(_bandVertexCount + n);
            int baseVertex = _bandVertexCount;
            for (int i = 0; i < n; i++) _bandVertices[baseVertex + i] = poly[i];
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

    private static int ClipPlane(ReadOnlySpan<Vertex> src, Span<Vertex> dst, int count,
        int axis, float bound, bool keepGreater)
    {
        int outCount = 0;
        for (int i = 0; i < count; i++)
        {
            var a = src[i];
            var b = src[i + 1 == count ? 0 : i + 1];
            float av = axis == 0 ? a.X : a.Y;
            float bv = axis == 0 ? b.X : b.Y;
            bool aIn = keepGreater ? av >= bound : av <= bound;
            bool bIn = keepGreater ? bv >= bound : bv <= bound;
            if (aIn) dst[outCount++] = a;
            if (aIn != bIn)
            {
                float t = (bound - av) / (bv - av);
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
