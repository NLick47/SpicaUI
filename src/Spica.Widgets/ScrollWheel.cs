using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public static class ScrollWheel
{
    // 慢速触摸板滚动时并非每帧都有滚轮事件；只按当帧位移判断滚动，
    // 空档帧会误放行悬停，导致行上的播放/暂停提示一帧隐一帧现。收手后保留一小段冷却。
    internal const double HoverSuppressHold = 0.15;

    internal static bool RecentlyScrolled(in ScrollState scroll, double now)
        => scroll.InputAt > 0.0 && now - scroll.InputAt < HoverSuppressHold;

    public static void Apply(ref ScrollState scroll, UiContext ctx, Theme theme)
        => Apply(ref scroll, ctx, theme, horizontal: false, vertical: true);

    public static void Apply(ref ScrollState scroll, UiContext ctx, Theme theme, bool horizontal, bool vertical)
    {
        var input = ctx.Input;
        bool shift = input.ShiftDown && horizontal;
        float notches = input.WheelNotches;
        if (horizontal && input.WheelPixelsX != 0f)
        {
            scroll.FollowX(-input.WheelPixelsX * theme.Metrics.ScrollPixelGain);
            scroll.InputAt = ctx.Now;
        }
        if (horizontal && (shift || !vertical) && notches != 0f)
        {
            scroll.ScrollByX(-notches * theme.Metrics.ScrollNotchPixels);
            scroll.InputAt = ctx.Now;
        }
        else if (vertical && notches != 0f)
        {
            scroll.ScrollBy(-notches * theme.Metrics.ScrollNotchPixels);
            scroll.InputAt = ctx.Now;
        }
        if (vertical && input.WheelPixelsY != 0f)
        {
            // 触摸板给的就是逐帧点数：乘上增益跟手直达，不再二次平滑或补惯性
            scroll.Follow(-input.WheelPixelsY * theme.Metrics.ScrollPixelGain);
            scroll.InputAt = ctx.Now;
        }
        else if (horizontal && !vertical && input.WheelPixelsY != 0f)
        {
            scroll.FollowX(-input.WheelPixelsY * theme.Metrics.ScrollPixelGain);
            scroll.InputAt = ctx.Now;
        }
        // 手感排查：每帧实际放出去多少位移、落在哪
        if (WheelTrace.Enabled)
            WheelTrace.Log($"[scroll] now={ctx.Now:F4} px=({input.WheelPixelsX:F2},{input.WheelPixelsY:F2}) " +
                           $"notches={notches:F2} gain={theme.Metrics.ScrollPixelGain:F2} x={scroll.X:F1} y={scroll.Y:F1}");
    }

    public static float FrameDelta(UiContext ctx)
    {
        float dt = (float)(ctx.Now - ctx.PrevNow);
        return dt < 0f || dt > 0.1f ? 1f / 60f : dt;
    }

    extension(ref Ui ui)
    {
        public void ForwardWheel(TableView view, in Rect region, in Rect own)
        {
            if (!ui.Hit(region) || own.Contains(ui.Context.Input.MouseX, ui.Context.Input.MouseY)) return;
            Apply(ref view.Scroll, ui.Context, ui.Theme);
        }
    }
}
