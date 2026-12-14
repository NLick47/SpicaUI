using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public enum SurfaceLevel
{
    Sunken = 0,
    Base = 1,
    Raised = 2,
    Overlay = 3,
}

public static class SurfaceWidgets
{
    extension(ref Ui ui)
    {
        public void Surface(in Rect r, in BoxStyle style,
            SurfaceLevel level = SurfaceLevel.Base, float hoverT = 0f, float pressT = 0f)
        {
            if (r.IsEmpty) return;

            var p = ui.Theme.Palette;
            var m = ui.Theme.Metrics;
            float lift = 1f - Math.Clamp(pressT, 0f, 1f);
            float hover = Math.Clamp(hoverT, 0f, 1f);

            if (level == SurfaceLevel.Raised)
            {
                float spread = MathF.Min(6f, MathF.Max(2f, m.ShadowSize * 0.4f));
                float alpha = p.Shadow.A / 255f * (0.45f + hover * 0.35f) * lift;
                if (alpha > 0.004f)
                    ui.Shadow(r, style.Radius, p.Shadow.WithAlpha(alpha), spread, 1f + hover * 0.5f);
            }
            else if (level == SurfaceLevel.Overlay && lift > 0.01f)
            {
                ui.Shadow(r, style.Radius, p.Shadow.WithAlpha(p.Shadow.A / 255f * lift),
                    m.ShadowSize, m.ShadowOffsetY);
            }

            ui.Box(r, style);

            float inset = MathF.Min(style.Radius, MathF.Min(r.W, r.H) * 0.5f);
            float innerX = r.X + inset;
            float innerW = r.W - inset * 2f;
            if (innerW <= 1f) return;

            float bw = style.BorderWidth > 0f ? style.BorderWidth : 0f;
            if (level == SurfaceLevel.Sunken)
            {
                ui.Hairline(innerX, r.Y + bw, innerW, false, Color.Black.WithAlpha(0.16f));
                ui.Hairline(innerX, r.Bottom - bw, innerW, false, Color.White.WithAlpha(0.04f));
            }
            else if (level != SurfaceLevel.Base)
            {
                float highlight = (0.06f + hover * 0.05f) * lift;
                if (highlight > 0.004f)
                    ui.Hairline(innerX, r.Y + bw, innerW, false, Color.White.WithAlpha(highlight));
                ui.Hairline(innerX, r.Bottom - bw, innerW, false,
                    Color.Black.WithAlpha(0.08f + (1f - lift) * 0.08f));
            }
        }

        // ▼/▲ 字形不在梯度里，用两段线避免整字符集重烘
        public void CaretDown(float cx, float cy, float size, float width, in Color color)
        {
            float dx = size * 0.5f;
            float dy = size * 0.28f;
            ui.Line(cx - dx, cy - dy, cx, cy + dy, width, color);
            ui.Line(cx, cy + dy, cx + dx, cy - dy, width, color);
        }

        public void CaretUp(float cx, float cy, float size, float width, in Color color)
        {
            float dx = size * 0.5f;
            float dy = size * 0.28f;
            ui.Line(cx - dx, cy + dy, cx, cy - dy, width, color);
            ui.Line(cx, cy - dy, cx + dx, cy + dy, width, color);
        }
    }
}
