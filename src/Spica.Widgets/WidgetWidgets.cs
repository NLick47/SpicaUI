using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class WidgetWidgets
{
    extension(ref Ui ui)
    {
        public WidgetState Widget(string id, Rect rect, bool focusable = true)
            => Interaction.Widget(ui.Context, id, rect, focusable);

        public WidgetState Interact(int id, Rect rect, bool focusable = true,
            CursorShape cursor = CursorShape.Hand)
        {
            var st = Interaction.Update(ui.Context, id, rect, focusable);
            if (st.Hovered || st.Held) Interaction.SetCursor(ui.Context, cursor);
            return st;
        }

        public PriorityScope PriorityOver(int priorityOver)
            => new(ui.Context, priorityOver);

        public WidgetIdScope IdScope(string name) => new(ui.Context, WidgetId.Hash(name));

        public WidgetIdScope IdScope(int id) => new(ui.Context, id);

        public int Id(string local) => ui.Context.ScopedHash(local);

        public int Id(int local) => ui.Context.ScopedId(local);

        public ActionGroupScope ActionGroup(int id, Rect rect, out WidgetState state,
            bool focusable = true, float focusRadius = -1f, bool drawFocusRing = true, int priorityOver = 0)
        {
            var ctx = ui.Context;
            state = priorityOver != 0
                ? Interaction.Update(ctx, id, rect, focusable, priorityOver)
                : Interaction.Update(ctx, id, rect, focusable);
            if (state.Hovered || state.Held) Interaction.SetCursor(ctx, CursorShape.Hand);
            if (drawFocusRing && state.Focused)
            {
                float radius = focusRadius < 0f ? ui.Theme.Metrics.RadiusSmall : focusRadius;
                Interaction.DrawFocusRing(ctx, ref ui, rect, radius);
            }
            return new ActionGroupScope(ctx, id);
        }

        public WidgetState ActionGroup(int id, Rect rect, UiFrame children,
            bool focusable = true, float focusRadius = -1f, bool drawFocusRing = true, int priorityOver = 0)
        {
            WidgetState state;
            using (ui.ActionGroup(id, rect, out state, focusable, focusRadius, drawFocusRing, priorityOver))
                children(ref ui);
            return state;
        }

        public InteractionScope NoInteraction(bool disabled = true)
            => new(ui.Context, disabled);

        public bool IsVisible(in Rect r)
        {
            if (r.W <= 0f || r.H <= 0f) return false;
            Rect clip = ui.Context.VisibleRect;
            return r.Right > clip.X && r.X < clip.Right && r.Bottom > clip.Y && r.Y < clip.Bottom;
        }

        public WidgetState Action(int id, Rect rect, bool focusable = true,
            float focusRadius = -1f, bool drawFocusRing = true, int priorityOver = 0)
        {
            var st = priorityOver != 0
                ? Interaction.Update(ui.Context, id, rect, focusable, priorityOver)
                : Interaction.Update(ui.Context, id, rect, focusable);
            if (st.Hovered || st.Held) Interaction.SetCursor(ui.Context, CursorShape.Hand);
            if (drawFocusRing && st.Focused)
            {
                float radius = focusRadius < 0f ? ui.Theme.Metrics.RadiusSmall : focusRadius;
                Interaction.DrawFocusRing(ui.Context, ref ui, rect, radius);
            }
            return st;
        }

        public WidgetState Hover(int id, in Rect rect, bool handCursor = false)
        {
            var st = Interaction.Hover(ui.Context, id, rect);
            if (handCursor && st.Hovered) Interaction.SetCursor(ui.Context, CursorShape.Hand);
            return st;
        }

        public void HandleFocusNavigation()
        {
            Interaction.HandleTabNavigation(ui.Context, ui.Context.Input.ShiftDown);
            Interaction.ClearFocusIfClickedOutside(ui.Context);
        }

        public void WidgetFocusRing(Rect rect, float radius = -1f)
        {
            if (radius < 0f) radius = ui.Theme.Metrics.Radius;
            Interaction.DrawFocusRing(ui.Context, ref ui, rect, radius);
        }

        public void Cursor(CursorShape shape) => Interaction.SetCursor(ui.Context, shape);

        public bool Hit(Rect rect) => Interaction.HitTest(ui.Context, rect);

        public VisualState ToVisualState(WidgetState state,
            bool selected = false, bool disabled = false)
            => new()
            {
                Hovered = state.Hovered,
                Pressed = state.Held,
                Focused = state.Focused,
                Selected = selected,
                Disabled = disabled,
            };

        public void WidgetTooltip(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            Rect anchor, bool hovered)
            => ui.TooltipFor(id, h.Text, anchor, hovered);

        public void WidgetTooltip(string id, ReadOnlySpan<char> text, Rect anchor, bool hovered)
            => ui.TooltipFor(id, text, anchor, hovered);
    }
}
