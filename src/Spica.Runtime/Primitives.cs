using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public interface IStyleAtlas
{
    NineSlice RoundedFill(float radius, float borderWidth);
    NineSlice RoundedBorder(float radius, float borderWidth);

    NineSlice Shadow(float radius, float spread);

    // 按实际烘焙的 spread 外扩目标矩形，任意模糊半径按请求值烘焙、预算不足时退回阶梯
    NineSlice Shadow(float radius, float spread, out float expand)
    {
        expand = ShadowSpread(spread);
        return Shadow(radius, spread);
    }

    // 调用方按量化后的 spread 外扩目标矩形
    float ShadowSpread(float spread) => spread;

    AtlasRect Glow();

    AtlasRect CircleSprite() => default;

    // 按物理像素直径烘的圆，抗锯齿带正好 1 像素
    AtlasRect CircleSprite(int diameterPx) => CircleSprite();
}

public static class Primitives
{
    extension(ref Ui ui)
    {
        public void Fill(in Rect r, in Color c)
        {
            if (r.IsEmpty) return;
            float u = ui.Context.WhiteU, v = ui.Context.WhiteV;
            ui.PushQuad(r, u, v, u, v, c);
        }

        public void Hairline(float x, float y, float length, bool vertical, in Color c,
            float thickness = 1f)
        {
            float dpi = ui.Context.DpiScale > 0f ? ui.Context.DpiScale : 1f;
            float physical = MathF.Max(1f, thickness);
            float logical = physical / dpi;

            float px = MathF.Round((vertical ? x : y) * dpi, MidpointRounding.AwayFromZero) / dpi;
            var r = vertical
                ? new Rect(px, y, logical, length)
                : new Rect(x, px, length, logical);
            ui.Fill(r, c);
        }

        public void GradientRect(in Rect r, in Gradient g)
        {
            if (r.IsEmpty) return;
            g.Corners(out var tl, out var tr, out var br, out var bl);
            float u = ui.Context.WhiteU, v = ui.Context.WhiteV;
            ui.PushQuadGradient(r, u, v, u, v, tl, tr, br, bl);
        }

        /// <summary>多段线性渐变：横向/纵向按段切条，斜向用网格近似</summary>
        public void GradientRect(in Rect r, ReadOnlySpan<GradientStop> stops, float dirX = 1f, float dirY = 0f)
        {
            if (r.IsEmpty || stops.IsEmpty) return;
            float norm = MathF.Abs(dirX) + MathF.Abs(dirY);
            if (norm < 1e-6f)
            {
                ui.Fill(r, stops[0].Color);
                return;
            }
            float u = ui.Context.WhiteU, v = ui.Context.WhiteV;
            if (MathF.Abs(dirY) < 1e-5f)
            {
                int n = Math.Clamp(stops.Length - 1, 1, 8);
                for (int i = 0; i < n; i++)
                {
                    float xa = (float)i / n, xb = (float)(i + 1) / n;
                    var ca = SampleStops(stops, xa, 0.5f, dirX, dirY, norm);
                    var cb = SampleStops(stops, xb, 0.5f, dirX, dirY, norm);
                    ui.PushQuadGradient(new Rect(r.X + r.W * xa, r.Y, r.W * (xb - xa), r.H),
                        u, v, u, v, ca, cb, cb, ca);
                }
                return;
            }
            if (MathF.Abs(dirX) < 1e-5f)
            {
                int n = Math.Clamp(stops.Length - 1, 1, 8);
                for (int i = 0; i < n; i++)
                {
                    float ya = (float)i / n, yb = (float)(i + 1) / n;
                    var ca = SampleStops(stops, 0.5f, ya, dirX, dirY, norm);
                    var cb = SampleStops(stops, 0.5f, yb, dirX, dirY, norm);
                    ui.PushQuadGradient(new Rect(r.X, r.Y + r.H * ya, r.W, r.H * (yb - ya)),
                        u, v, u, v, ca, ca, cb, cb);
                }
                return;
            }
            int nx = Math.Clamp(stops.Length * 2, 2, 8);
            int ny = Math.Clamp(nx / 2, 2, 4);
            for (int iy = 0; iy < ny; iy++)
            {
                float ya = (float)iy / ny, yb = (float)(iy + 1) / ny;
                for (int ix = 0; ix < nx; ix++)
                {
                    float xa = (float)ix / nx, xb = (float)(ix + 1) / nx;
                    ui.PushQuadGradient(
                        new Rect(r.X + r.W * xa, r.Y + r.H * ya, r.W * (xb - xa), r.H * (yb - ya)),
                        u, v, u, v,
                        SampleStops(stops, xa, ya, dirX, dirY, norm),
                        SampleStops(stops, xb, ya, dirX, dirY, norm),
                        SampleStops(stops, xb, yb, dirX, dirY, norm),
                        SampleStops(stops, xa, yb, dirX, dirY, norm));
                }
            }
        }

        /// <summary>椭圆径向渐变：中心与半径都是相对 r 的 0..1 比例</summary>
        public void RadialGradient(in Rect r, in Color inner, in Color outer,
            float centerU = 0.5f, float centerV = 0.5f, float radiusU = 0.5f, float radiusV = 0.5f,
            float falloff = 1f)
        {
            if (r.IsEmpty) return;
            if (radiusU <= 1e-5f || radiusV <= 1e-5f)
            {
                ui.Fill(r, inner);
                return;
            }
            float u = ui.Context.WhiteU, v = ui.Context.WhiteV;
            const int Nx = 8, Ny = 6;
            for (int iy = 0; iy < Ny; iy++)
            {
                float ya = (float)iy / Ny, yb = (float)(iy + 1) / Ny;
                for (int ix = 0; ix < Nx; ix++)
                {
                    float xa = (float)ix / Nx, xb = (float)(ix + 1) / Nx;
                    ui.PushQuadGradient(
                        new Rect(r.X + r.W * xa, r.Y + r.H * ya, r.W * (xb - xa), r.H * (yb - ya)),
                        u, v, u, v,
                        SampleRadial(xa, ya, inner, outer, centerU, centerV, radiusU, radiusV, falloff),
                        SampleRadial(xb, ya, inner, outer, centerU, centerV, radiusU, radiusV, falloff),
                        SampleRadial(xb, yb, inner, outer, centerU, centerV, radiusU, radiusV, falloff),
                        SampleRadial(xa, yb, inner, outer, centerU, centerV, radiusU, radiusV, falloff));
                }
            }
        }

        public void Box(in Rect r, in BoxStyle s)
        {
            if (r.IsEmpty) return;

            var atlas = ui.Context.StyleAtlas;
            if (s.Radius > 0f && atlas is not null)
            {
                // 正圆用按物理像素烘的圆贴图，避开九宫格角块缩放贴图时的重采样锯齿
                float minSide = MathF.Min(r.W, r.H);
                if (s.BorderWidth <= 0f && MathF.Abs(r.W - r.H) <= 0.01f
                    && s.Radius >= minSide * 0.5f - 0.01f)
                {
                    float dpi = ui.Context.DpiScale > 0f ? ui.Context.DpiScale : 1f;
                    float diameterPx = minSide * dpi;
                    int d = (int)MathF.Round(diameterPx);
                    if (d >= 2 && atlas.CircleSprite(d) is { IsValid: true } disc)
                    {
                        float size = (d + 2) * (diameterPx / d) / dpi;
                        var dst = new Rect(r.CenterX - size * 0.5f, r.CenterY - size * 0.5f, size, size);
                        if (s.Gradient is { } circleGrad)
                        {
                            float pad = (size - minSide) * 0.5f;
                            float u0 = -pad / r.W, u1 = 1f + pad / r.W;
                            float v0 = -pad / r.H, v1 = 1f + pad / r.H;
                            bool flip = ui.Context.Caps.FlipU;
                            float su0 = flip ? disc.U1 : disc.U0;
                            float su1 = flip ? disc.U0 : disc.U1;
                            ui.PushQuadGradient(dst, su0, disc.V0, su1, disc.V1,
                                circleGrad.At(u0, v0), circleGrad.At(u1, v0),
                                circleGrad.At(u1, v1), circleGrad.At(u0, v1));
                            return;
                        }
                        if (s.Fill.A > 0)
                        {
                            ui.PushTexture(disc, dst, s.Fill);
                            return;
                        }
                    }
                }

                bool drewFill = false, drewBorder = false;
                if (s.Gradient is { } grad)
                {
                    var fill = atlas.RoundedFill(s.Radius, 0f);
                    drewFill = fill.IsValid;
                    if (drewFill) ui.NineSliceRectGradient(r, fill, grad);
                }
                else if (s.Fill.A > 0)
                {
                    var fill = atlas.RoundedFill(s.Radius, 0f);
                    drewFill = fill.IsValid;
                    if (drewFill) ui.NineSliceRect(r, fill, s.Fill);
                }
                if (s.BorderWidth > 0f && s.Border.A > 0)
                {
                    var border = atlas.RoundedBorder(s.Radius, s.BorderWidth);
                    drewBorder = border.IsValid;
                    if (drewBorder) ui.NineSliceRect(r, border, s.Border);
                }
                if (drewFill || drewBorder) return;
            }

            if (s.Gradient is { } g2) ui.GradientRect(r, g2);
            else if (s.Fill.A > 0) ui.Fill(r, s.Fill);

            if (s.BorderWidth > 0f && s.Border.A > 0)
            {
                float bw = s.BorderWidth;
                ui.Fill(new Rect(r.X, r.Y, r.W, bw), s.Border);
                ui.Fill(new Rect(r.X, r.Bottom - bw, r.W, bw), s.Border);
                ui.Fill(new Rect(r.X, r.Y + bw, bw, r.H - bw * 2), s.Border);
                ui.Fill(new Rect(r.Right - bw, r.Y + bw, bw, r.H - bw * 2), s.Border);
            }
        }

        public void Shadow(in Rect r, float radius, in Color color)
        {
            float spread = ui.Theme.Metrics.ShadowSize;
            float offsetY = ui.Theme.Metrics.ShadowOffsetY;
            ui.Shadow(r, radius, color, spread, offsetY);
        }

        public void Shadow(in Rect r, float radius, in Color color, float spread, float offsetY)
            => ui.Shadow(r, radius, color, spread, 0f, offsetY);

        public void Shadow(in Rect r, float radius, in Color color, float spread, float offsetX, float offsetY)
        {
            var atlas = ui.Context.StyleAtlas;
            if (atlas is null || r.IsEmpty || color.A == 0) return;
            if (spread <= 0f) return;

            // 目标矩形按实际烘焙的 spread 外扩，形状才落在 r 上
            var ns = atlas.Shadow(radius, spread, out float s);
            if (!ns.IsValid || s <= 0f) return;
            var sr = new Rect(r.X - s + offsetX, r.Y - s + offsetY, r.W + s * 2f, r.H + s * 2f);
            ui.NineSliceRect(sr, ns, color);
        }

        public void Glow(in Rect r, in Color color)
        {
            var atlas = ui.Context.StyleAtlas;
            if (atlas is null || r.IsEmpty || color.A == 0) return;
            var src = atlas.Glow();
            if (!src.IsValid) return;
            ui.PushTexture(src, r, color);
        }

        /// <summary>椭圆光晕：中心与半径直接给像素坐标</summary>
        public void GlowEllipse(float centerX, float centerY, float radiusX, float radiusY, in Color color)
        {
            if (radiusX <= 0f || radiusY <= 0f || color.A == 0) return;
            ui.Glow(new Rect(centerX - radiusX, centerY - radiusY, radiusX * 2f, radiusY * 2f), color);
        }

        public void NineSliceRect(in Rect dst, in NineSlice ns, in Color tint)
        {
            if (dst.IsEmpty || !ns.IsValid) return;
            if (!LayoutNineSlice(in dst, in ns, out var L)) return;

            ui.PushQuad(Rect.FromLtrb(L.X0, L.Y0, L.X1, L.Y1), L.U0, L.V0, L.UL, L.VT, tint);
            ui.PushQuad(Rect.FromLtrb(L.X2, L.Y0, L.X3, L.Y1), L.UR, L.V0, L.U1, L.VT, tint);
            ui.PushQuad(Rect.FromLtrb(L.X0, L.Y2, L.X1, L.Y3), L.U0, L.VB, L.UL, L.V1, tint);
            ui.PushQuad(Rect.FromLtrb(L.X2, L.Y2, L.X3, L.Y3), L.UR, L.VB, L.U1, L.V1, tint);

            if (L.MidW > 0)
            {
                ui.PushQuad(Rect.FromLtrb(L.X1, L.Y0, L.X2, L.Y1), L.UL, L.V0, L.UR, L.VT, tint);
                ui.PushQuad(Rect.FromLtrb(L.X1, L.Y2, L.X2, L.Y3), L.UL, L.VB, L.UR, L.V1, tint);
            }
            if (L.MidH > 0)
            {
                ui.PushQuad(Rect.FromLtrb(L.X0, L.Y1, L.X1, L.Y2), L.U0, L.VT, L.UL, L.VB, tint);
                ui.PushQuad(Rect.FromLtrb(L.X2, L.Y1, L.X3, L.Y2), L.UR, L.VT, L.U1, L.VB, tint);
            }

            if (L.MidW > 0 && L.MidH > 0)
                ui.PushQuad(Rect.FromLtrb(L.X1, L.Y1, L.X2, L.Y2), L.UL, L.VT, L.UR, L.VB, tint);
        }

        public void NineSliceRectGradient(in Rect dst, in NineSlice ns, in Gradient grad)
        {
            if (dst.IsEmpty || !ns.IsValid) return;
            if (!LayoutNineSlice(in dst, in ns, out var L)) return;

            float iw = dst.W > 0f ? 1f / dst.W : 0f;
            float ih = dst.H > 0f ? 1f / dst.H : 0f;

            ui.PushQuadGradient(
                Rect.FromLtrb(L.X0, L.Y0, L.X1, L.Y1), L.U0, L.V0, L.UL, L.VT,
                grad.At((L.X0 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                grad.At((L.X1 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                grad.At((L.X1 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                grad.At((L.X0 - dst.X) * iw, (L.Y1 - dst.Y) * ih));

            ui.PushQuadGradient(
                Rect.FromLtrb(L.X2, L.Y0, L.X3, L.Y1), L.UR, L.V0, L.U1, L.VT,
                grad.At((L.X2 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                grad.At((L.X3 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                grad.At((L.X3 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                grad.At((L.X2 - dst.X) * iw, (L.Y1 - dst.Y) * ih));

            ui.PushQuadGradient(
                Rect.FromLtrb(L.X0, L.Y2, L.X1, L.Y3), L.U0, L.VB, L.UL, L.V1,
                grad.At((L.X0 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                grad.At((L.X1 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                grad.At((L.X1 - dst.X) * iw, (L.Y3 - dst.Y) * ih),
                grad.At((L.X0 - dst.X) * iw, (L.Y3 - dst.Y) * ih));

            ui.PushQuadGradient(
                Rect.FromLtrb(L.X2, L.Y2, L.X3, L.Y3), L.UR, L.VB, L.U1, L.V1,
                grad.At((L.X2 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                grad.At((L.X3 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                grad.At((L.X3 - dst.X) * iw, (L.Y3 - dst.Y) * ih),
                grad.At((L.X2 - dst.X) * iw, (L.Y3 - dst.Y) * ih));

            if (L.MidW > 0)
            {
                ui.PushQuadGradient(
                    Rect.FromLtrb(L.X1, L.Y0, L.X2, L.Y1), L.UL, L.V0, L.UR, L.VT,
                    grad.At((L.X1 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y0 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X1 - dst.X) * iw, (L.Y1 - dst.Y) * ih));

                ui.PushQuadGradient(
                    Rect.FromLtrb(L.X1, L.Y2, L.X2, L.Y3), L.UL, L.VB, L.UR, L.V1,
                    grad.At((L.X1 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y3 - dst.Y) * ih),
                    grad.At((L.X1 - dst.X) * iw, (L.Y3 - dst.Y) * ih));
            }
            if (L.MidH > 0)
            {
                ui.PushQuadGradient(
                    Rect.FromLtrb(L.X0, L.Y1, L.X1, L.Y2), L.U0, L.VT, L.UL, L.VB,
                    grad.At((L.X0 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X1 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X1 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                    grad.At((L.X0 - dst.X) * iw, (L.Y2 - dst.Y) * ih));

                ui.PushQuadGradient(
                    Rect.FromLtrb(L.X2, L.Y1, L.X3, L.Y2), L.UR, L.VT, L.U1, L.VB,
                    grad.At((L.X2 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X3 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X3 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y2 - dst.Y) * ih));
            }

            if (L.MidW > 0 && L.MidH > 0)
                ui.PushQuadGradient(
                    Rect.FromLtrb(L.X1, L.Y1, L.X2, L.Y2), L.UL, L.VT, L.UR, L.VB,
                    grad.At((L.X1 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y1 - dst.Y) * ih),
                    grad.At((L.X2 - dst.X) * iw, (L.Y2 - dst.Y) * ih),
                    grad.At((L.X1 - dst.X) * iw, (L.Y2 - dst.Y) * ih));
        }
    }

    private static Color SampleStops(ReadOnlySpan<GradientStop> stops, float u, float v,
        float dirX, float dirY, float norm)
        => GradientStops.Sample(stops, ((u - 0.5f) * dirX + (v - 0.5f) * dirY) / norm + 0.5f);

    private static Color SampleRadial(float u, float v, in Color inner, in Color outer,
        float centerU, float centerV, float radiusU, float radiusV, float falloff)
    {
        float dx = (u - centerU) / radiusU;
        float dy = (v - centerV) / radiusV;
        float t = Math.Clamp(MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
        if (falloff != 1f) t = MathF.Pow(t, MathF.Max(0.05f, falloff));
        return Color.Lerp(inner, outer, t);
    }

    private struct NineSliceLayout
    {
        public float X0, X1, X2, X3;
        public float Y0, Y1, Y2, Y3;
        public float U0, V0, U1, V1;
        public float UL, UR, VT, VB;
        public float MidW, MidH;
    }

    private static bool LayoutNineSlice(in Rect dst, in NineSlice ns, out NineSliceLayout L)
    {
        L = default;
        var src = ns.Source;
        float sw = src.W, sh = src.H;
        if (sw <= 0f || sh <= 0f) return false;

        float scale = ns.Scale <= 0f ? 1f : ns.Scale;
        float l = ns.Corner > 0f ? ns.Corner : ns.Left / scale;
        float t = ns.Corner > 0f ? ns.Corner : ns.Top / scale;
        float rr = ns.Corner > 0f ? ns.Corner : ns.Right / scale;
        float b = ns.Corner > 0f ? ns.Corner : ns.Bottom / scale;

        float dl = l, dt = t, dr = rr, db = b;
        float midW = dst.W - dl - dr;
        float midH = dst.H - dt - db;
        // 角块各占一半，裁掉贴图放不下的那截
        // 不能整体压缩，否则圆角弧变小，胶囊会画成圆角矩形
        if (midW < 0) { dl = dr = dst.W * 0.5f; midW = 0; }
        if (midH < 0) { dt = db = dst.H * 0.5f; midH = 0; }

        float u0 = src.U0, v0 = src.V0, u1 = src.U1, v1 = src.V1;
        float uw = u1 - u0, vh = v1 - v0;

        L.U0 = u0; L.V0 = v0; L.U1 = u1; L.V1 = v1;
        L.UL = u0 + uw * (ns.Left / sw) * (l > 0f ? dl / l : 1f);
        L.UR = u1 - uw * (ns.Right / sw) * (rr > 0f ? dr / rr : 1f);
        L.VT = v0 + vh * (ns.Top / sh) * (t > 0f ? dt / t : 1f);
        L.VB = v1 - vh * (ns.Bottom / sh) * (b > 0f ? db / b : 1f);

        L.X0 = dst.X; L.X1 = dst.X + dl; L.X2 = dst.Right - dr; L.X3 = dst.Right;
        L.Y0 = dst.Y; L.Y1 = dst.Y + dt; L.Y2 = dst.Bottom - db; L.Y3 = dst.Bottom;
        L.MidW = midW;
        L.MidH = midH;
        return true;
    }
}
