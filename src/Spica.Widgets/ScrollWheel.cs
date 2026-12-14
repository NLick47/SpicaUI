using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public static class ScrollWheel
{
    public static void Apply(ref ScrollState scroll, UiContext ctx, Theme theme)
    {
        var input = ctx.Input;
        if (input.WheelNotches == 0f && input.WheelPixelsY == 0f) return;
        if (input.WheelNotches != 0f)
        {
            scroll.ScrollBy(-input.WheelNotches * theme.Metrics.ScrollNotchPixels);
            scroll.InputAt = ctx.Now;
        }
        if (input.WheelPixelsY != 0f)
        {
            // 触摸板给的就是逐帧点数：乘上增益跟手直达，不再二次平滑或补惯性
            scroll.Follow(-input.WheelPixelsY * theme.Metrics.ScrollPixelGain);
            scroll.InputAt = ctx.Now;
        }
        // 手感排查：每帧实际放出去多少位移、落在哪
        if (WheelTrace.Enabled)
            WheelTrace.Log($"[scroll] now={ctx.Now:F4} px={input.WheelPixelsY:F2} notches={input.WheelNotches:F2} " +
                           $"gain={theme.Metrics.ScrollPixelGain:F2} y={scroll.Y:F1}");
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
