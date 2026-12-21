using System;
using System.Collections.Generic;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class IconWidgets
{
    private const int MaxCachedMasks = 256;
    private static readonly Dictionary<int, byte[]> Masks = new();

    extension(ref Ui ui)
    {
        public void Icon(IconId id, Rect rect, in Color? color = null, float scale = 1f, float rotation = 0f)
        {
            var c = color ?? ui.Theme.Text;
            var ctx = ui.Context;
            float box = MathF.Min(rect.W, rect.H) * (scale <= 0f ? 1f : MathF.Min(scale, 1f));
            if (box <= 0f) return;

            float dpi = ctx.DpiScale > 0f ? ctx.DpiScale : 1f;
            int pixels = Math.Clamp((int)MathF.Round(box * dpi), 4, 256);
            float size = pixels / dpi;
            float x = MathF.Round((rect.X + (rect.W - size) * 0.5f) * dpi) / dpi;
            float y = MathF.Round((rect.Y + (rect.H - size) * 0.5f) * dpi) / dpi;

            if (ctx.IconAtlas is { } atlas && atlas.TryGet(id, pixels, out var src))
            {
                var dst = new Rect(x, y, size, size);
                if (rotation == 0f) ui.PushTexture(src, dst, c);
                else PushRotated(ref ui, src, dst, rotation, c);
                return;
            }
            if (ctx.Icons is { } icons && icons.TryGet(id, out var baked))
            {
                if (rotation == 0f) ui.PushTexture(baked, rect, c);
                else PushRotated(ref ui, baked, rect, rotation, c);
                return;
            }
            DrawMask(ref ui, id, pixels, x, y, size, c);
        }

        public WidgetState IconButton(string id, IconId icon, Rect rect, ButtonStyle? style = null)
            => ui.IconButton(ui.Context.ScopedHash(id), icon, rect, style);

        // iconSize = 0 表示取按钮短边的 85%，tint 给定时代替状态色
        public WidgetState IconButton(int id, IconId icon, Rect rect, ButtonStyle? style = null,
            float iconSize = 0f, in Color? tint = null, SurfaceLevel level = SurfaceLevel.Base)
        {
            var ctx = ui.Context;
            var s = style ?? ctx.Styles.Button();
            var st = Interaction.Update(ctx, id, rect, focusable: true);
            if (st.Hovered || st.Held) Interaction.SetCursor(ctx, CursorShape.Hand);

            var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
            var box = Interaction.ResolveAnimated(s.Body, state, st.HoverT, st.PressT);
            ui.Surface(rect, box, level, st.HoverT, st.PressT);

            float press = st.PressT * 1.25f;
            var ink = tint ?? Interaction.ResolveAnimated(s.Label, state, st.HoverT, st.PressT).Color;
            var iconRect = iconSize > 0f
                ? new Rect(rect.CenterX - iconSize * 0.5f, rect.CenterY - iconSize * 0.5f, iconSize, iconSize)
                : rect;
            ui.Icon(icon, iconRect.Offset(press, press), ink, scale: iconSize > 0f ? 1f : 0.85f);

            if (st.Focused) Interaction.DrawFocusRing(ctx, ref ui, rect, box.Radius);
            return st;
        }
    }

    private static void PushRotated(ref Ui ui, in AtlasRect src, in Rect dst, float rotation, in Color tint)
    {
        float cx = dst.CenterX, cy = dst.CenterY;
        float cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
        var tl = Rotate(dst.X, dst.Y, cx, cy, cos, sin);
        var tr = Rotate(dst.Right, dst.Y, cx, cy, cos, sin);
        var br = Rotate(dst.Right, dst.Bottom, cx, cy, cos, sin);
        var bl = Rotate(dst.X, dst.Bottom, cx, cy, cos, sin);
        ui.PushTextureCorners(src, tl.X, tl.Y, tr.X, tr.Y, br.X, br.Y, bl.X, bl.Y, tint);
    }

    private static (float X, float Y) Rotate(float x, float y, float cx, float cy, float cos, float sin)
        => (cx + (x - cx) * cos - (y - cy) * sin, cy + (x - cx) * sin + (y - cy) * cos);

    private static void DrawMask(ref Ui ui, IconId id, int pixels, float x, float y, float size, in Color color)
    {
        int key = ((int)id << 16) | pixels;
        if (!Masks.TryGetValue(key, out var mask))
        {
            if (Masks.Count >= MaxCachedMasks) Masks.Clear();
            mask = new byte[pixels * pixels];
            IconGeometry.Rasterize(id, pixels, mask);
            Masks[key] = mask;
        }

        float cell = size / pixels;
        for (int row = 0; row < pixels; row++)
        {
            int run = -1;
            for (int col = 0; col <= pixels; col++)
            {
                bool on = col < pixels && mask[row * pixels + col] >= 128;
                if (on)
                {
                    if (run < 0) run = col;
                    continue;
                }
                if (run < 0) continue;
                ui.Fill(new Rect(x + run * cell, y + row * cell, (col - run) * cell, cell), color);
                run = -1;
            }
        }
    }
}
