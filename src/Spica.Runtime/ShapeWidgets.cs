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

            if (radius > 12f)
            {
                int segments = Math.Clamp((int)MathF.Ceiling(radius * 0.8f), 24, 128);
                float step = MathF.Tau / segments;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i * step, a1 = a0 + step;
                    ui.PushQuadCorners(cx, cy,
                        cx + MathF.Cos(a0) * radius, cy + MathF.Sin(a0) * radius,
                        cx + MathF.Cos(a1) * radius, cy + MathF.Sin(a1) * radius,
                        cx, cy, color);
                }
                return;
            }

            int steps = Math.Max(6, (int)MathF.Ceiling(radius * 2f));
            float strip = radius * 2f / steps;
            for (int i = 0; i < steps; i++)
            {
                float y0 = cy - radius + i * strip;
                float y1 = y0 + strip;
                float dy = (y0 + y1) * 0.5f - cy;
                float half = MathF.Sqrt(MathF.Max(0f, radius * radius - dy * dy));
                if (half <= 0f) continue;
                ui.Fill(new Rect(cx - half, y0, half * 2f, y1 - y0), color);
            }
        }

        public void StrokeCircle(float cx, float cy, float radius, float width, in Color color)
        {
            if (radius <= 0f || width <= 0f) return;
            int segments = Math.Clamp((int)MathF.Ceiling(radius * 6f), 16, 96);
            ui.StrokeArc(cx, cy, radius, 0f, MathF.Tau, width, color, segments);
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

            int steps = segments > 0 ? segments
                : Math.Clamp((int)MathF.Ceiling(MathF.Abs(sweep) / 0.35f), 4, 48);

            var ctx = ui.Context;
            float pad = 0.5f / (ctx.DpiScale > 0f ? ctx.DpiScale : 1f);
            float inner = MathF.Max(0f, radius - width * 0.5f);
            float outer = radius + width * 0.5f;
            // 整圈没有端帽，开口弧的端帽按半个物理像素换算成角度
            float cap = MathF.Abs(sweep) >= MathF.Tau - 0.0001f ? 0f : pad / radius;

            ArcLayer(ref ui, cx, cy, inner - pad, outer + pad, startAngle - cap, sweep + cap * 2f, steps, color, FeatherOuter);
            ArcLayer(ref ui, cx, cy, inner, outer, startAngle, sweep, steps, color, FeatherMid);
            if (outer - inner > pad * 2f && sweep > cap * 2f)
                ArcLayer(ref ui, cx, cy, inner + pad, outer - pad, startAngle + cap, sweep - cap * 2f, steps, color, 1f);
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

    private static void ArcLayer(ref Ui ui, float cx, float cy, float inner, float outer,
        float start, float sweep, int steps, in Color color, float alpha)
    {
        if (outer <= inner || sweep <= 0f) return;
        float innerR = MathF.Max(0f, inner);
        var c = Fade(color, alpha);
        float step = sweep / steps;
        for (int i = 0; i < steps; i++)
        {
            // 相邻段共用一条边，角度必须按同一个式子算，顶点逐位相同才不漏缝
            float a0 = start + step * i, a1 = start + step * (i + 1);
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            ui.PushQuadCorners(
                cx + c0 * innerR, cy + s0 * innerR,
                cx + c0 * outer, cy + s0 * outer,
                cx + c1 * outer, cy + s1 * outer,
                cx + c1 * innerR, cy + s1 * innerR,
                c);
        }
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
