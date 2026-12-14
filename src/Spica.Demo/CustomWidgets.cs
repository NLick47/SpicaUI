using System;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Demo;

// 应用自己写的控件：框架只给 WidgetState 与几何原语，命中、绘制、动画都在这里
internal static class CustomWidgets
{
    private const int StarCount = 5;
    private const int StarAnimKey = 0x53544152;

    extension(ref Ui ui)
    {
        internal int Rating(string id, ref int value, float width)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var p = t.Palette;

            float h = MathF.Min(width / StarCount, t.Metrics.ControlHeight);
            Rect r = ctx.Allocate(width, h);
            int wid = WidgetId.Hash(id);
            var st = ui.Widget(id, r);

            if (st.Hovered) ui.Cursor(CursorShape.Hand);

            int hover = -1;
            if (st.Hovered)
            {
                float local = (ctx.Input.MouseX - r.X) / MathF.Max(1f, r.W);
                hover = Math.Clamp((int)(local * StarCount) + 1, 1, StarCount);
            }

            if (st.Clicked && hover > 0) value = hover;
            if (ctx.FocusedId == wid)
            {
                if (ctx.Input.LeftPressedKey) value = Math.Max(1, value - 1);
                if (ctx.Input.RightPressedKey) value = Math.Min(StarCount, value + 1);
            }

            float shown = ui.AnimValue(wid ^ StarAnimKey, hover > 0 ? hover : value,
                (float)t.Motion.ToggleSeconds * 0.5f);
            float cell = r.W / StarCount;
            float size = MathF.Min(cell - 4f, r.H);
            var empty = Color.Lerp(p.TextDim.WithAlpha(0.30f), p.TextDim.WithAlpha(0.6f), st.HoverT);

            for (int i = 0; i < StarCount; i++)
            {
                var star = new Rect(r.X + cell * i + (cell - size) * 0.5f, r.CenterY - size * 0.5f, size, size);
                ui.Icon(IconId.Star, star, empty);

                float fill = Math.Clamp(shown - i, 0f, 1f);
                if (fill <= 0.01f) continue;

                using (ui.Clip(new Rect(star.X, star.Y, star.W * fill, star.H)))
                    ui.Icon(IconId.Star, star, p.Accent);
            }

            if (st.Focused) ui.WidgetFocusRing(r, t.Metrics.RadiusSmall);
            if (st.Hovered) ui.TooltipFor(id, "点击星星或按左右键调整", r, true);
            return value;
        }
    }

    internal static void RingGauge(ref Ui ui, in Rect area, float value01)
    {
        var p = ui.Theme.Palette;
        float radius = MathF.Min(area.W, area.H) * 0.5f - 8f;
        if (radius <= 0f) return;

        float cx = area.CenterX;
        float cy = area.CenterY;
        float v = ui.AnimValue(0x52494E47, Ease.Clamp01(value01), 0.12f);
        const float Start = -MathF.PI * 0.5f;
        const float Sweep = MathF.PI * 2f;

        ui.FillCircle(cx, cy, radius - 10f, p.SurfaceSunken);
        ui.StrokeArc(cx, cy, radius, Start, Start + Sweep, 8f, p.SurfaceActive);
        if (v > 0.002f)
            ui.StrokeArc(cx, cy, radius, Start, Start + Sweep * v, 8f, p.Accent);

        ui.TextPercent(v, new Rect(cx - radius, cy - 14f, radius * 2f, 28f),
            new TextStyle
            {
                Color = p.Text,
                Scale = GalleryTheme.ScaleFor(17f),
                Bold = true,
                AlignX = 0.5f,
                AlignY = 0.5f,
            });
    }
}
