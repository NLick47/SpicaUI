using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class ShapeWidgets
{
    extension(ref Ui ui)
    {
        public void FillCircle(float cx, float cy, float radius, in Color color)
        {
            if (radius <= 0f) return;

            var ctx = ui.Context;
            var atlas = ctx.StyleAtlas;
            float dpi = ctx.DpiScale > 0f ? ctx.DpiScale : 1f;
            if (atlas is not null && radius * 2f * dpi <= 96f)
            {
                var src = atlas.CircleSprite();
                if (src.IsValid)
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
            float inner = MathF.Max(0f, radius - width * 0.5f);
            float outer = radius + width * 0.5f;
            float step = MathF.Tau / segments;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step;
                float a1 = a0 + step * 1.02f;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                ui.PushQuadCorners(
                    cx + c0 * inner, cy + s0 * inner,
                    cx + c0 * outer, cy + s0 * outer,
                    cx + c1 * outer, cy + s1 * outer,
                    cx + c1 * inner, cy + s1 * inner,
                    color);
            }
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
            float nx = -dy / len * width * 0.5f;
            float ny = dx / len * width * 0.5f;
            ui.PushQuadCorners(
                x0 + nx, y0 + ny,
                x0 - nx, y0 - ny,
                x1 - nx, y1 - ny,
                x1 + nx, y1 + ny,
                color);
        }

        public void StrokeArc(float cx, float cy, float radius, float startAngle, float endAngle,
            float width, in Color color, int segments = 0)
        {
            if (radius <= 0f || width <= 0f) return;
            float sweep = endAngle - startAngle;
            if (sweep <= 0.0001f) return;

            int steps = segments > 0 ? segments
                : Math.Clamp((int)MathF.Ceiling(MathF.Abs(sweep) / 0.35f), 4, 48);

            float inner = MathF.Max(0f, radius - width * 0.5f);
            float outer = radius + width * 0.5f;
            float step = sweep / steps;

            for (int i = 0; i < steps; i++)
            {
                float a0 = startAngle + step * i;
                float a1 = a0 + step * 1.02f;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

                ui.PushQuadCorners(
                    cx + c0 * inner, cy + s0 * inner,
                    cx + c0 * outer, cy + s0 * outer,
                    cx + c1 * outer, cy + s1 * outer,
                    cx + c1 * inner, cy + s1 * inner,
                    color);
            }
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
