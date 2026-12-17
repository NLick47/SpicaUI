using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class ShapeWidgets
{
    // 贴图实现按这个直径封顶，超出就退回通用圆贴图
    private const int MaxExactCirclePx = 126;

    // 三层叠加的不透明度：外扩 0.25、真实边 0.667、内缩 1，叠出来是 0.25 / 0.75 / 1
    private const float FeatherOuter = 0.25f;
    private const float FeatherMid = 0.667f;

    extension(ref Ui ui)
    {
        public void FillCircle(float cx, float cy, float radius, in Color color)
        {
            if (radius <= 0f) return;

            var ctx = ui.Context;
            var atlas = ctx.StyleAtlas;
            float dpi = ctx.DpiScale > 0f ? ctx.DpiScale : 1f;
            float diameter = radius * 2f * dpi;
            if (atlas is not null)
            {
                // 按整数直径烘，零头靠缩放补，抗锯齿带最多偏 1/d
                int d = (int)MathF.Round(diameter);
                if (d >= 2 && d <= MaxExactCirclePx && atlas.CircleSprite(d) is { IsValid: true } exact)
                {
                    float size = (d + 2) * (diameter / d) / dpi;
                    ui.PushTexture(exact, new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size), color);
                    return;
                }
                if (diameter <= 96f && atlas.CircleSprite() is { IsValid: true } src)
                {
                    ui.PushTexture(src, new Rect(cx - radius, cy - radius, radius * 2f, radius * 2f), color);
                    return;
                }
            }

            float pad = 0.5f / dpi;
            float inner = radius - pad;
            if (inner <= 0f)
            {
                int smallSteps = Math.Max(6, (int)MathF.Ceiling(radius * 2f));
                float strip = radius * 2f / smallSteps;
                for (int i = 0; i < smallSteps; i++)
                {
                    float y0 = cy - radius + i * strip;
                    float y1 = y0 + strip;
                    float dy = (y0 + y1) * 0.5f - cy;
                    float half = MathF.Sqrt(MathF.Max(0f, radius * radius - dy * dy));
                    if (half <= 0f) continue;
                    ui.Fill(new Rect(cx - half, y0, half * 2f, y1 - y0), color);
                }
                return;
            }

            float outer = radius + pad;
            int segments = Math.Clamp((int)MathF.Ceiling(MathF.Tau * radius * dpi / 2.5f), 16, 512);
            float step = MathF.Tau / segments;
            var transparent = new Color(color.R, color.G, color.B, 0);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step;
                float a1 = i == segments - 1 ? MathF.Tau : step * (i + 1);
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                ui.PushQuadCorners(cx, cy,
                    cx + c0 * inner, cy + s0 * inner,
                    cx + c1 * inner, cy + s1 * inner,
                    cx, cy, color);
                PushQuadColors(ref ui,
                    cx + c0 * inner, cy + s0 * inner,
                    cx + c0 * outer, cy + s0 * outer,
                    cx + c1 * outer, cy + s1 * outer,
                    cx + c1 * inner, cy + s1 * inner,
                    color, transparent, transparent, color);
            }
        }

        public void StrokeCircle(float cx, float cy, float radius, float width, in Color color)
        {
            if (radius <= 0f || width <= 0f) return;
            ui.StrokeArc(cx, cy, radius, 0f, MathF.Tau, width, color);
        }

        public void FillTriangle(float ax, float ay, float bx, float by, float cx, float cy, in Color color)
        {
            float minY = MathF.Min(ay, MathF.Min(by, cy));
            float maxY = MathF.Max(ay, MathF.Max(by, cy));
            float height = maxY - minY;
            if (height <= 0f) return;

            int steps = Math.Max(2, (int)MathF.Ceiling(height));
            float step = height / steps;
            for (int i = 0; i < steps; i++)
            {
                float y0 = minY + i * step;
                float y1 = y0 + step;
                float ym = (y0 + y1) * 0.5f;
                if (!SpanAt(ax, ay, bx, by, cx, cy, ym, out float left, out float right)) continue;
                if (right <= left) continue;
                ui.Fill(new Rect(left, y0, right - left, y1 - y0), color);
            }
        }

        public void Line(float x0, float y0, float x1, float y1, float width, in Color color)
        {
            if (width <= 0f) return;
            float dx = x1 - x0, dy = y1 - y0;
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len <= 0.0001f) return;
            float ux = dx / len, uy = dy / len;

            var ctx = ui.Context;
            float pad = 0.5f / (ctx.DpiScale > 0f ? ctx.DpiScale : 1f);
            // 太细的线留不出内核，叠出来只有半透明，按 1.5 个物理像素保底
            float hw = MathF.Max(width * 0.5f, pad * 1.5f);
            LineLayer(ref ui, x0, y0, x1, y1, ux, uy, hw + pad, pad, color, FeatherOuter);
            LineLayer(ref ui, x0, y0, x1, y1, ux, uy, hw, 0f, color, FeatherMid);
            if (hw > pad && len > pad * 2f)
                LineLayer(ref ui, x0, y0, x1, y1, ux, uy, hw - pad, -pad, color, 1f);
        }

        public void StrokeArc(float cx, float cy, float radius, float startAngle, float endAngle,
            float width, in Color color, int segments = 0)
        {
            if (radius <= 0f || width <= 0f) return;
            float sweep = endAngle - startAngle;
            if (sweep <= 0.0001f) return;

            var ctx = ui.Context;
            float dpi = ctx.DpiScale > 0f ? ctx.DpiScale : 1f;
            float pad = 0.5f / dpi;
            float inner = MathF.Max(0f, radius - width * 0.5f);
            float outer = radius + width * 0.5f;
            bool full = sweep >= MathF.Tau - 0.0001f;
            if (full && inner <= pad)
            {
                ui.FillCircle(cx, cy, outer, color);
                return;
            }

            // 开口弧两端按半物理像素的角宽度羽化
            float cap = full ? 0f : MathF.Min(pad / MathF.Max(radius, 1e-4f), sweep * 0.5f);
            float bodySweep = MathF.Max(0f, sweep - cap * 2f);
            int steps;
            if (segments > 0) steps = Math.Max(1, segments);
            else
            {
                float arcPx = (full ? sweep : bodySweep) * MathF.Max(radius, 1e-4f) * dpi;
                steps = Math.Clamp((int)MathF.Ceiling(arcPx / 2.5f), full ? 8 : 1, 512);
            }

            if (inner <= pad)
            {
                float mid = MathF.Max(0f, outer - pad);
                if (mid > 0f)
                    EmitArcBand(ref ui, cx, cy, 0f, mid, 1f, 1f, startAngle, sweep, steps, full, cap, color);
                EmitArcBand(ref ui, cx, cy, mid, outer + pad, 1f, 0f, startAngle, sweep, steps, full, cap, color);
                return;
            }

            if (outer - inner <= pad * 2f)
            {
                float mid = (inner + outer) * 0.5f;
                float peak = Math.Clamp((outer - inner) * dpi, 0f, 1f);
                EmitArcBand(ref ui, cx, cy, inner - pad, mid, 0f, peak, startAngle, sweep, steps, full, cap, color);
                EmitArcBand(ref ui, cx, cy, mid, outer + pad, peak, 0f, startAngle, sweep, steps, full, cap, color);
                return;
            }

            // 内沿羽化、实心带、外沿羽化：顶点 alpha 按径向覆盖率插值
            EmitArcBand(ref ui, cx, cy, inner - pad, inner + pad, 0f, 1f, startAngle, sweep, steps, full, cap, color);
            EmitArcBand(ref ui, cx, cy, inner + pad, outer - pad, 1f, 1f, startAngle, sweep, steps, full, cap, color);
            EmitArcBand(ref ui, cx, cy, outer - pad, outer + pad, 1f, 0f, startAngle, sweep, steps, full, cap, color);
        }

        public void StrokeRoundedRect(float x, float y, float w, float h, float radius, float width, in Color color)
        {
            ui.Box(new Rect(x, y, w, h), new BoxStyle
            {
                Fill = Color.Transparent,
                Border = color,
                BorderWidth = width,
                Radius = radius,
                Padding = 0,
            });
        }

        public void Chevron(float x, float y, float size, int direction, float width, in Color color)
        {
            float cx = x + size * 0.5f;
            float cy = y + size * 0.5f;
            float dx = size * 0.22f * direction;
            ui.Line(cx - dx, cy - size * 0.35f, cx + dx, cy, width, color);
            ui.Line(cx + dx, cy, cx - dx, cy + size * 0.35f, width, color);
        }
    }

    // 几何边没有 MSAA 兜底：外扩、真实、内缩三层叠出 0.25 / 0.75 / 1 的边缘覆盖率
    private static Color Fade(in Color color, float k) => new(color.R, color.G, color.B, (byte)(color.A * k + 0.5f));

    private static void LineLayer(ref Ui ui, float x0, float y0, float x1, float y1, float ux, float uy,
        float halfWidth, float endExtend, in Color color, float alpha)
    {
        if (halfWidth <= 0f) return;
        float nx = -uy * halfWidth, ny = ux * halfWidth;
        float ex = ux * endExtend, ey = uy * endExtend;
        ui.PushQuadCorners(
            x0 + nx - ex, y0 + ny - ey,
            x0 - nx - ex, y0 - ny - ey,
            x1 - nx + ex, y1 - ny + ey,
            x1 + nx + ex, y1 + ny + ey,
            Fade(color, alpha));
    }

    private static void EmitArcBand(ref Ui ui, float cx, float cy, float rIn, float rOut,
        float radialIn, float radialOut, float start, float sweep, int steps, bool full, float cap,
        in Color color)
    {
        if (rOut <= rIn) return;
        if (rIn < 0f) rIn = 0f;
        float end = start + sweep;
        if (full)
        {
            float step = sweep / Math.Max(1, steps);
            float a0 = start;
            for (int i = 0; i < steps; i++)
            {
                float a1 = i == steps - 1 ? start : start + step * (i + 1);
                EmitArcQuad(ref ui, cx, cy, rIn, rOut, radialIn, radialOut, a0, a1, 1f, 1f, color);
                a0 = a1;
            }
            return;
        }

        float capStart = start + cap;
        float capEnd = end - cap;
        if (cap > 0f)
            EmitArcQuad(ref ui, cx, cy, rIn, rOut, radialIn, radialOut, start, capStart, 0f, 1f, color);
        if (capEnd > capStart + 1e-6f)
        {
            int n = Math.Max(1, steps);
            float step = (capEnd - capStart) / n;
            float a0 = capStart;
            for (int i = 0; i < n; i++)
            {
                float a1 = i == n - 1 ? capEnd : capStart + step * (i + 1);
                EmitArcQuad(ref ui, cx, cy, rIn, rOut, radialIn, radialOut, a0, a1, 1f, 1f, color);
                a0 = a1;
            }
        }
        if (cap > 0f)
            EmitArcQuad(ref ui, cx, cy, rIn, rOut, radialIn, radialOut, capEnd, end, 1f, 0f, color);
    }

    private static void EmitArcQuad(ref Ui ui, float cx, float cy, float rIn, float rOut,
        float radialIn, float radialOut, float a0, float a1, float angular0, float angular1,
        in Color color)
    {
        float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
        float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
        PushQuadColors(ref ui,
            cx + c0 * rIn, cy + s0 * rIn,
            cx + c0 * rOut, cy + s0 * rOut,
            cx + c1 * rOut, cy + s1 * rOut,
            cx + c1 * rIn, cy + s1 * rIn,
            ScaleAlpha(color, radialIn * angular0),
            ScaleAlpha(color, radialOut * angular0),
            ScaleAlpha(color, radialOut * angular1),
            ScaleAlpha(color, radialIn * angular1));
    }

    private static Color ScaleAlpha(in Color color, float k)
    {
        if (k >= 1f) return color;
        if (k <= 0f) return new Color(color.R, color.G, color.B, 0);
        return new Color(color.R, color.G, color.B, (byte)(color.A * k + 0.5f));
    }

    private static void PushQuadColors(ref Ui ui,
        float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3,
        in Color c0, in Color c1, in Color c2, in Color c3)
    {
        if (ui.Context.MeasureOnly) return;
        float u = ui.Context.WhiteU, v = ui.Context.WhiteV;
        c0.ToFloats(out float r0, out float g0, out float b0, out float a0);
        c1.ToFloats(out float r1, out float g1, out float b1, out float a1);
        c2.ToFloats(out float r2, out float g2, out float b2, out float a2);
        c3.ToFloats(out float r3, out float g3, out float b3, out float a3);
        ui.Push(new Vertex { X = x0, Y = y0, R = r0, G = g0, B = b0, A = a0, U = u, V = v });
        ui.Push(new Vertex { X = x1, Y = y1, R = r1, G = g1, B = b1, A = a1, U = u, V = v });
        ui.Push(new Vertex { X = x2, Y = y2, R = r2, G = g2, B = b2, A = a2, U = u, V = v });
        ui.Push(new Vertex { X = x3, Y = y3, R = r3, G = g3, B = b3, A = a3, U = u, V = v });
    }

    private static bool SpanAt(float ax, float ay, float bx, float by, float cx, float cy, float y,
        out float left, out float right)
    {
        left = float.MaxValue;
        right = float.MinValue;
        AddEdge(ax, ay, bx, by, y, ref left, ref right);
        AddEdge(bx, by, cx, cy, y, ref left, ref right);
        AddEdge(cx, cy, ax, ay, y, ref left, ref right);
        return left <= right;
    }

    private static void AddEdge(float x0, float y0, float x1, float y1, float y,
        ref float left, ref float right)
    {
        if ((y0 <= y && y1 >= y) || (y1 <= y && y0 >= y))
        {
            if (MathF.Abs(y1 - y0) < 0.0001f) return;
            float t = (y - y0) / (y1 - y0);
            float x = x0 + (x1 - x0) * t;
            if (x < left) left = x;
            if (x > right) right = x;
        }
    }
}
