using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public ref struct TitleBarScope
{
    private readonly UiContext _ctx;
    private readonly int _frameIndex;

    public readonly Rect Bounds;

    public readonly Rect CaptionBounds;

    internal TitleBarScope(UiContext ctx, int frameIndex, Rect bounds, Rect caption)
    {
        _ctx = ctx;
        _frameIndex = frameIndex;
        Bounds = bounds;
        CaptionBounds = caption;
    }

    public readonly Rect RightButton(int index, float size = 0f)
    {
        float s = size > 0f ? size : Bounds.H;
        float right = Bounds.Right - index * s;
        return new Rect(right - s, Bounds.Y, s, Bounds.H);
    }

    public readonly Rect LeftButton(int index, float size = 0f)
    {
        float s = size > 0f ? size : Bounds.H;
        return new Rect(CaptionBounds.X + index * s, Bounds.Y, s, Bounds.H);
    }

    public readonly void Dispose()
    {
        var ctx = _ctx;
        // 测量遍不登记命中也不触发窗口操作，否则同一帧触发两次
        if (!ctx.MeasureOnly)
        {
            ctx.Chrome.AddCaptionRegion(CaptionBounds);
            TitleBarWidgets.HandleCaptionPointer(ctx, CaptionBounds);
        }

        ctx.LayoutDepth = _frameIndex;
        if (_frameIndex <= 0) return;

        ref var parent = ref ctx.LayoutStack[_frameIndex - 1];
        if (parent.IsRow)
        {
            parent.CursorX += Bounds.W + parent.Gap;
            if (Bounds.H > parent.MaxChildH) parent.MaxChildH = Bounds.H;
        }
        else
        {
            parent.CursorY += Bounds.H + parent.Gap;
            if (Bounds.W > parent.MaxChildW) parent.MaxChildW = Bounds.W;
        }
    }

}

public static class TitleBarWidgets
{
    internal static void HandleCaptionPointer(UiContext ctx, in Rect caption)
    {
        if (ctx.ActiveId != 0 || ctx.InputOccluded) return;

        var events = ctx.Input.Events;
        for (int i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind != InputEventKind.PointerDown || e.Button != MouseButton.Left) continue;
            if (!caption.Contains(e.X, e.Y)) continue;

            if (e.Clicks >= 2) ctx.Chrome.ToggleMaximize();
            else ctx.Chrome.BeginDrag(e.X, e.Y);
            return;
        }
    }

    extension(ref Ui ui)
    {
        public void CaptionDragRegion(in Rect rect)
        {
            var ctx = ui.Context;
            if (ctx.MeasureOnly || rect.IsEmpty) return;
            ctx.Chrome.AddCaptionRegion(rect);
            HandleCaptionPointer(ctx, rect);
        }

        public TitleBarScope TitleBar(float height = 0f)
        {
            var ctx = ui.Context;
            Rect slot = ctx.NextSlot();
            float h = height > 0f ? height : ctx.Theme.Metrics.ControlHeight;
            return ui.TitleBar(new Rect(slot.X, slot.Y, slot.W, h));
        }

        public TitleBarScope TitleBar(scoped in Rect bounds)
        {
            var ctx = ui.Context;
            var chrome = ctx.Styles.Chrome();

            Rect systemButtons = ctx.Chrome.SystemButtonRegion;
            Rect caption = bounds;
            Rect overlap = Rect.Intersect(systemButtons, bounds);
            if (!systemButtons.IsEmpty && !overlap.IsEmpty)
            {
                // macOS 的系统按钮在左侧，Windows 在右侧：把重叠的那一侧让出来
                bool onLeft = (systemButtons.X - bounds.X) <= (bounds.Right - systemButtons.Right);
                if (onLeft)
                {
                    float cut = MathF.Min(bounds.Right, MathF.Max(bounds.X, systemButtons.Right));
                    caption = new Rect(cut, bounds.Y, MathF.Max(0f, bounds.Right - cut), bounds.H);
                }
                else
                {
                    float cut = MathF.Max(bounds.X, MathF.Min(bounds.Right, systemButtons.X));
                    caption = new Rect(bounds.X, bounds.Y, MathF.Max(0f, cut - bounds.X), bounds.H);
                }
            }

            ui.Surface(bounds, new BoxStyle
            {
                Fill = chrome.Background.Normal,
                Border = Color.Transparent,
                BorderWidth = 0f,
                Radius = 0f,
                Padding = 0f,
            }, SurfaceLevel.Base);
            ui.Hairline(bounds.X, bounds.Bottom, bounds.W, false, chrome.Divider.Normal);

            int idx = ctx.PushLayout(bounds, ctx.Theme.Spacing, isRow: true,
                0f, bounds.W, 0f, bounds.H);
            return new TitleBarScope(ctx, idx, bounds, caption);
        }

        public bool CaptionButton(string id, IconId icon, in Rect r)
            => ui.CaptionButton(id, icon, r, CaptionButtonKind.None);

        public bool CaptionButton(string id, IconId icon, in Rect r, CaptionButtonKind kind)
        {
            var ctx = ui.Context;
            var chrome = ctx.Styles.Chrome();
            var st = Interaction.Update(ctx, ctx.ScopedHash(id), r, focusable: false);

            if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);

            var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
            ui.Surface(r, Interaction.ResolveAnimated(chrome.Button, state, st.HoverT, st.PressT),
                SurfaceLevel.Base, st.HoverT, st.PressT);
            ui.Icon(icon, r, Interaction.ResolveAnimated(chrome.Icon, state, st.HoverT, st.PressT), scale: 0.7f);

            if (!ctx.MeasureOnly && kind != CaptionButtonKind.None)
                ctx.Chrome.AddSystemButtonRegion(kind, r);
            return st.Clicked;
        }
    }
}
