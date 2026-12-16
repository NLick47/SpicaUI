using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

internal readonly struct ScrollBarState
{
    public readonly Rect Track;
    public readonly float ThumbY;
    public readonly float ThumbHeight;
    public readonly WidgetState Thumb;
    public readonly float Visibility;

    public ScrollBarState(in Rect track, float thumbY, float thumbHeight, in WidgetState thumb, float visibility)
    {
        Track = track;
        ThumbY = thumbY;
        ThumbHeight = thumbHeight;
        Thumb = thumb;
        Visibility = visibility;
    }
}

internal readonly struct ScrollBarXState
{
    public readonly Rect Track;
    public readonly float ThumbX;
    public readonly float ThumbWidth;
    public readonly WidgetState Thumb;
    public readonly float Visibility;

    public ScrollBarXState(in Rect track, float thumbX, float thumbWidth, in WidgetState thumb, float visibility)
    {
        Track = track;
        ThumbX = thumbX;
        ThumbWidth = thumbWidth;
        Thumb = thumb;
        Visibility = visibility;
    }
}

internal static class ScrollBar
{
    public const float Inset = 3f;
    public const float MinThumb = 18f;

    public static ScrollBarState Update(ref Ui ui, int key, in Rect area, ref ScrollState scroll,
        float maxScroll, float viewportH, float contentH, bool pointerOver, double now)
    {
        var ctx = ui.Context;
        if (maxScroll <= 0.5f) return default;

        float barW = ctx.Theme.Metrics.ScrollBarWidth;
        var track = new Rect(area.Right - barW - Inset, area.Y + Inset, barW, area.H - Inset * 2f);
        if (track.H <= 0f) return default;

        float thumbH = MathF.Min(track.H, MathF.Max(MinThumb, track.H * (viewportH / MathF.Max(1f, contentH))));
        float thumbY = track.Y + (track.H - thumbH) * (scroll.Y / maxScroll);
        var thumb = new Rect(track.X - Inset, thumbY, barW + Inset * 2f, thumbH);

        int thumbId = key ^ 0x5C011;
        var thumbSt = Interaction.Update(ctx, thumbId, thumb, focusable: false);
        var trackSt = Interaction.Update(ctx, thumbId ^ 0x5C012, track, focusable: false);
        var input = ctx.Input;
        bool moved = false;

        if (thumbSt.Hovered || thumbSt.Held) Interaction.SetCursor(ctx, CursorShape.ResizeV);

        if (thumbSt.Held)
        {
            float rel = (input.MouseY - track.Y - thumbH * 0.5f) / MathF.Max(1f, track.H - thumbH);
            scroll.JumpTo(Ease.Clamp01(rel) * maxScroll, maxScroll);
            moved = true;
        }
        else if (trackSt.Clicked && !thumbSt.Hovered)
        {
            float rel = (input.MouseY - thumbH * 0.5f - track.Y) / MathF.Max(1f, track.H - thumbH);
            scroll.JumpTo(Ease.Clamp01(rel) * maxScroll, maxScroll);
            moved = true;
        }
        if (moved)
        {
            thumbY = track.Y + (track.H - thumbH) * (scroll.Y / maxScroll);
            ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
        }

        bool show = thumbSt.Hovered || thumbSt.Held || pointerOver || (scroll.InputAt > 0 && now - scroll.InputAt < 0.9);
        float visibility = ctx.Values.Advance(ctx, thumbId ^ 0x5C013, show ? 1f : 0f, 0.07f);
        return new ScrollBarState(track, thumbY, thumbH, thumbSt, visibility);
    }

    public static void Draw(ref Ui ui, in ScrollBarState state)
    {
        if (state.Visibility <= 0.004f) return;

        var skin = ui.Context.Styles.ScrollBar();
        float barW = ui.Theme.Metrics.ScrollBarWidth;
        float grow = MathF.Max(state.Thumb.HoverT, state.Thumb.PressT);
        float thumbW = barW + 2f * grow;
        var visual = new Rect(state.Track.Right - thumbW, state.ThumbY, thumbW, state.ThumbHeight);
        var color = Interaction.ResolveAnimated(skin.Thumb,
            new VisualState { Hovered = state.Thumb.Hovered, Pressed = state.Thumb.Held },
            state.Thumb.HoverT, state.Thumb.PressT);
        ui.Box(visual, new BoxStyle
        {
            Fill = color.WithAlpha(color.A / 255f * state.Visibility),
            Border = Color.Transparent, BorderWidth = 0f, Radius = thumbW * 0.5f, Padding = 0f,
        });
    }

    public static ScrollBarXState UpdateX(ref Ui ui, int key, in Rect area, ref ScrollState scroll,
        float maxScroll, float viewportW, float contentW, bool pointerOver, double now)
    {
        var ctx = ui.Context;
        if (maxScroll <= 0.5f) return default;

        float barH = ctx.Theme.Metrics.ScrollBarWidth;
        var track = new Rect(area.X + Inset, area.Bottom - barH - Inset, area.W - Inset * 2f, barH);
        if (track.W <= 0f) return default;

        float thumbW = MathF.Min(track.W, MathF.Max(MinThumb, track.W * (viewportW / MathF.Max(1f, contentW))));
        float thumbX = track.X + (track.W - thumbW) * (scroll.X / maxScroll);
        var thumb = new Rect(thumbX, track.Y - Inset, thumbW, barH + Inset * 2f);

        int thumbId = key ^ 0x5C021;
        var thumbSt = Interaction.Update(ctx, thumbId, thumb, focusable: false);
        var trackSt = Interaction.Update(ctx, thumbId ^ 0x5C022, track, focusable: false);
        var input = ctx.Input;
        bool moved = false;

        if (thumbSt.Hovered || thumbSt.Held) Interaction.SetCursor(ctx, CursorShape.ResizeH);

        if (thumbSt.Held)
        {
            float rel = (input.MouseX - track.X - thumbW * 0.5f) / MathF.Max(1f, track.W - thumbW);
            scroll.JumpToX(Ease.Clamp01(rel) * maxScroll, maxScroll);
            moved = true;
        }
        else if (trackSt.Clicked && !thumbSt.Hovered)
        {
            float rel = (input.MouseX - thumbW * 0.5f - track.X) / MathF.Max(1f, track.W - thumbW);
            scroll.JumpToX(Ease.Clamp01(rel) * maxScroll, maxScroll);
            moved = true;
        }
        if (moved)
        {
            thumbX = track.X + (track.W - thumbW) * (scroll.X / maxScroll);
            ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
        }

        bool show = thumbSt.Hovered || thumbSt.Held || pointerOver || (scroll.InputAt > 0 && now - scroll.InputAt < 0.9);
        float visibility = ctx.Values.Advance(ctx, thumbId ^ 0x5C023, show ? 1f : 0f, 0.07f);
        return new ScrollBarXState(track, thumbX, thumbW, thumbSt, visibility);
    }

    public static void DrawX(ref Ui ui, in ScrollBarXState state)
    {
        if (state.Visibility <= 0.004f) return;

        var skin = ui.Context.Styles.ScrollBar();
        float barH = ui.Theme.Metrics.ScrollBarWidth;
        float grow = MathF.Max(state.Thumb.HoverT, state.Thumb.PressT);
        float thumbH = barH + 2f * grow;
        var visual = new Rect(state.ThumbX, state.Track.Bottom - thumbH, state.ThumbWidth, thumbH);
        var color = Interaction.ResolveAnimated(skin.Thumb,
            new VisualState { Hovered = state.Thumb.Hovered, Pressed = state.Thumb.Held },
            state.Thumb.HoverT, state.Thumb.PressT);
        ui.Box(visual, new BoxStyle
        {
            Fill = color.WithAlpha(color.A / 255f * state.Visibility),
            Border = Color.Transparent, BorderWidth = 0f, Radius = thumbH * 0.5f, Padding = 0f,
        });
    }
}
