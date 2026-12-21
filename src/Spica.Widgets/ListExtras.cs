using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class ListExtras
{
    extension(ref Ui ui)
    {
        public int ReorderList(string id, ref string[] items, int selected, float height = 180f)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            ref readonly var skin = ref ctx.Styles.List();
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : 240f;
            Rect outer = ctx.Allocate(w, height);
            int listId = ctx.ScopedHash(id);

            ui.Box(outer, skin.Body.Normal);

            float itemH = m.ControlHeight * 0.85f;
            int result = selected;
            bool ownsDrag = ctx.DragId != 0 && ctx.DragIndex >= 0
                && ctx.DragId == Interaction.Mix(listId, ctx.DragIndex);

            if (ownsDrag && ctx.Dragging && ctx.DragIndex < items.Length)
            {
                float dist = (ctx.DragY - ctx.DragStartY) / itemH;
                ctx.DragTarget = Math.Clamp(ctx.DragIndex + (int)MathF.Round(dist), 0, items.Length - 1);
            }

            if (ownsDrag && !ctx.Input.LeftDown)
            {
                if (ctx.Dragging && ctx.DragTarget >= 0 && ctx.DragTarget != ctx.DragIndex
                    && ctx.DragIndex < items.Length && ctx.DragTarget < items.Length)
                {
                    string tmp = items[ctx.DragIndex];
                    items[ctx.DragIndex] = items[ctx.DragTarget];
                    items[ctx.DragTarget] = tmp;
                    if (result == ctx.DragIndex) result = ctx.DragTarget;
                    else if (result == ctx.DragTarget) result = ctx.DragIndex;
                }
                ctx.DragId = 0;
                ctx.DragIndex = -1;
                ctx.DragTarget = -1;
                ctx.Dragging = false;
            }

            int visible = Math.Min(items.Length, (int)((outer.H - 4f) / itemH));
            for (int i = 0; i < visible; i++)
            {
                var row = new Rect(outer.X + 2f, outer.Y + 2f + itemH * i, outer.W - 4f, itemH);
                int rid = Interaction.Mix(listId, i);
                var st = Interaction.Update(ctx, rid, row, focusable: false);
                if (st.Clicked) result = i;

                if (st.Held && ctx.DragId == 0)
                {
                    ctx.DragId = rid;
                    ctx.DragIndex = i;
                    ctx.DragTarget = i;
                    ctx.DragStartY = ctx.Input.MouseY;
                    ctx.DragY = ctx.Input.MouseY;
                }
                if (ctx.DragId == rid) ctx.DragY = ctx.Input.MouseY;
                if (ctx.DragId == rid && MathF.Abs(ctx.DragY - ctx.DragStartY) > m.DragThreshold)
                    ctx.Dragging = true;

                bool skip = ownsDrag && ctx.Dragging && i == ctx.DragIndex;
                if (i == result && !skip)
                    ui.Box(row, new BoxStyle
                    {
                        Fill = ctx.Theme.Palette.Accent.WithAlpha(0.8f),
                        Border = Color.Transparent, BorderWidth = 0, Radius = m.RadiusSmall, Padding = 0,
                    });
                else if (st.Hovered && !skip)
                    ui.Box(row, skin.Row.Hover);

                if (skip) continue;
                if (ownsDrag && ctx.Dragging && i == ctx.DragTarget)
                    ui.Fill(new Rect(row.X, row.Y, row.W, 2f), skin.Marker.Selected);

                ui.Text(items[i], new Rect(row.X + 16f, row.Y, row.W - 20f, row.H),
                    (i == result ? skin.Label.Normal with { Color = ctx.Theme.Palette.AccentText } : skin.Label.Normal)
                        with { AlignY = 0.5f });
                ui.Text("⋮⋮", new Rect(row.X + 2f, row.Y, 12f, row.H),
                    skin.Label.Normal with { Scale = 0.8f, AlignY = 0.5f });
            }

            return result;
        }
    }
}
