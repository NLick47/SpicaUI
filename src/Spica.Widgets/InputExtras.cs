using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class InputExtras
{
    extension(ref Ui ui)
    {
        public int FitLength([InterpolatedStringHandlerArgument("ui")] TextHandler h, float maxWidth,
            float scale = 1f, float letterSpacing = 0f, bool bold = false)
            => ui.FitLength(h.Text, maxWidth, scale, letterSpacing, bold);

        public int FitLength(ReadOnlySpan<char> text, float maxWidth,
            float scale = 1f, float letterSpacing = 0f, bool bold = false)
        {
            if (text.IsEmpty) return 0;
            float s = scale <= 0f ? 1f : scale;
            var g = ui.Context.ResolveFont(ui.Theme.Metrics.FontSize * s, bold, out float residual);
            if (g is null) return text.Length;
            return FitPrefix(g, residual, text, maxWidth, letterSpacing);
        }

        public void TextFit([InterpolatedStringHandlerArgument("ui")] TextHandler h, float maxWidth,
            TextStyle style = default)
            => ui.TextFit(h.Text, maxWidth, style);

        public void TextFit([InterpolatedStringHandlerArgument("ui")] TextHandler h, Rect rect,
            TextStyle style = default)
            => ui.TextFit(h.Text, rect, style);

        public void TextFit(ReadOnlySpan<char> text, float maxWidth, TextStyle style = default)
        {
            if (text.IsEmpty) return;
            int fit = FitCount(ref ui, text, maxWidth, style);
            if (fit >= text.Length) { ui.Text(text, style); return; }

            var tmp = ui.Context.RentText(fit + 1);
            text[..fit].CopyTo(tmp);
            tmp[fit] = '…';
            ui.Text(tmp[..(fit + 1)], style);
        }

        public void TextFit(ReadOnlySpan<char> text, Rect rect, TextStyle style = default)
        {
            if (text.IsEmpty || rect.IsEmpty) return;
            // 整块在裁剪区外，连量都省掉
            var clip = ui.Context.VisibleRect;
            if (rect.Bottom + 24f < clip.Y || rect.Y - 24f > clip.Bottom) return;

            int fit = FitCount(ref ui, text, rect.W, style);
            if (fit >= text.Length)
            {
                ui.Text(text, rect, style with { AlignY = style.AlignY > 0f ? style.AlignY : 0.5f });
                return;
            }

            // 省略号改变字符偏移，登记会让拖选复制错范围
            var tmp = ui.Context.RentText(fit + 1);
            text[..fit].CopyTo(tmp);
            tmp[fit] = '…';
            ui.Text(tmp[..(fit + 1)], rect, style with { AlignY = style.AlignY > 0f ? style.AlignY : 0.5f });
        }

        public void TextLine(ReadOnlySpan<char> text, float height, TextStyle style = default)
        {
            var ctx = ui.Context;
            bool inRow = ctx.LayoutDepth > 0 && ctx.LayoutStack[ctx.LayoutDepth - 1].IsRow;
            if (inRow)
            {
                float scale = style.Scale <= 0f ? 1f : style.Scale;
                float width = ui.MeasureText(text, scale, style.LetterSpacing, style.Bold) + 1f;
                Rect slot = ctx.Allocate(width, height);
                ui.TextFit(text, slot, style);
                return;
            }
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            Rect line = ctx.Allocate(w, height, stretchWidth: true);
            ui.TextFit(text, line, style);
        }

        public void TextLine([InterpolatedStringHandlerArgument("ui")] TextHandler h, float height,
            TextStyle style = default)
            => ui.TextLine(h.Text, height, style);

        public void ComboBox(string id, ref string value, ReadOnlyMemory<string> options,
            float width = 200f, string placeholder = "", bool enabled = true)
        {
            var ctx = ui.Context;
            var m = ui.Theme.Metrics;
            ref readonly var fieldSkin = ref ctx.Styles.Field();
            Rect r = ctx.Allocate(width + m.ControlHeight, m.ControlHeight);
            int wid = ctx.ScopedHash(id);
            bool open = ctx.ComboOpenId == wid;

            var field = new Rect(r.X, r.Y, width - 2f, r.H);
            var st = Interaction.Update(ctx, wid, field, focusable: enabled);
            var fieldState = new VisualState { Hovered = st.Hovered, Focused = st.Focused, Disabled = !enabled };
            ui.Surface(field, Interaction.ResolveAnimated(fieldSkin.Box, fieldState, st.HoverT, st.PressT),
                SurfaceLevel.Sunken);
            var fieldText = Interaction.ResolveAnimated(fieldSkin.Text, fieldState, st.HoverT, st.PressT);
            if (string.IsNullOrEmpty(value))
            {
                fieldText = fieldText with
                {
                    Color = Interaction.ResolveAnimated(fieldSkin.Placeholder, fieldState, st.HoverT, st.PressT),
                };
            }
            ui.Text(string.IsNullOrEmpty(value) ? placeholder : value, field, fieldText with { AlignY = 0.5f });

            float bx = field.Right + 2f;
            var btn = new Rect(bx, r.Y, m.ControlHeight, r.H);
            var bst = Interaction.Update(ctx, wid ^ 0x71, btn, focusable: false);
            if (enabled && bst.Clicked) { ctx.ComboOpenId = open ? 0 : wid; open = !open; }
            ref readonly var buttonSkin = ref ctx.Styles.Button();
            var buttonState = new VisualState { Hovered = bst.Hovered, Pressed = bst.Held, Disabled = !enabled };
            ui.Surface(btn, Interaction.ResolveAnimated(buttonSkin.Body, buttonState, bst.HoverT, bst.PressT),
                SurfaceLevel.Raised, bst.HoverT, bst.PressT);
            var caretColor = open
                ? fieldSkin.Caret.Focused
                : Interaction.ResolveAnimated(buttonSkin.Label, buttonState, bst.HoverT, bst.PressT).Color;
            ui.CaretDown(btn.CenterX, btn.CenterY, 8f, 1.5f, caretColor);

            if (!open)
            {
                ctx.Values.Set(wid, 0f);
                return;
            }

            // 选项只在帧末画：弹层底板要先于选项，否则会把它们盖住
            float itemH = m.ControlHeight * 0.9f;
            var popup = new Rect(r.X, r.Bottom + 2f, r.W, itemH * options.Length + m.Padding);
            ref var ov = ref ctx.Overlays.Push();
            ov.Variant = ctx.CurrentVariant;
            ov.Kind = OverlayKind.Popup;
            ov.Bounds = popup;
            ov.Key = wid;
            ov.Options = options;
            ov.Int0 = -1;
            ov.Int1 = -1;

            var list = options.Span;
            for (int i = 0; i < list.Length; i++)
            {
                var ir = new Rect(popup.X + m.Padding * 0.5f, popup.Y + m.Padding * 0.5f + itemH * i,
                    popup.W - m.Padding, itemH);
                var ist = Interaction.Update(ctx, Interaction.Mix(wid, i), ir, focusable: false);
                if (list[i] == value) ov.Int0 = i;
                if (ist.Hovered)
                {
                    Interaction.SetCursor(ctx, CursorShape.Hand);
                    ov.Int1 = i;
                }
                if (enabled && ist.Clicked) { value = list[i]; ctx.ComboOpenId = 0; }
            }

            if (ctx.Input.LeftPressed && !popup.Contains(ctx.Input.MouseX, ctx.Input.MouseY)
                && !btn.Contains(ctx.Input.MouseX, ctx.Input.MouseY))
                ctx.ComboOpenId = 0;
        }

        public void NumberInput(string id, ref float value, float min, float max, float step = 1f,
            float width = 140f, string? format = null, bool enabled = true)
        {
            var ctx = ui.Context;
            var m = ui.Theme.Metrics;
            ref readonly var fieldSkin = ref ctx.Styles.Field();
            ref readonly var buttonSkin = ref ctx.Styles.Button();
            Rect r = ctx.Allocate(width + m.ControlHeight, m.ControlHeight);
            int wid = ctx.ScopedHash(id);

            if (enabled && ctx.FocusedId == wid)
            {
                if (ctx.Input.UpPressedKey) value += step;
                if (ctx.Input.DownPressedKey) value -= step;
            }
            value = Math.Clamp(value, min, max);

            var text = FormatNumber(ctx, value, format);
            var field = new Rect(r.X, r.Y, width - 2f, r.H);
            var st = Interaction.Update(ctx, wid, field, focusable: enabled);
            var fieldState = new VisualState { Hovered = st.Hovered, Focused = st.Focused, Disabled = !enabled };
            ui.Surface(field, Interaction.ResolveAnimated(fieldSkin.Box, fieldState, st.HoverT, st.PressT),
                SurfaceLevel.Sunken);
            ui.Text(text, field,
                Interaction.ResolveAnimated(fieldSkin.Text, fieldState, st.HoverT, st.PressT)
                    with { AlignX = 0.5f, AlignY = 0.5f });

            float bx = field.Right + 2f;
            float bh = (r.H - 2f) * 0.5f;
            var up = new Rect(bx, r.Y, m.ControlHeight, bh);
            var dn = new Rect(bx, r.Y + bh + 2f, m.ControlHeight, bh);
            var ust = Interaction.Update(ctx, wid ^ 0x51, up, focusable: false);
            var dst = Interaction.Update(ctx, wid ^ 0x52, dn, focusable: false);
            if (enabled && ust.Clicked) value = Math.Clamp(value + step, min, max);
            if (enabled && dst.Clicked) value = Math.Clamp(value - step, min, max);

            var upState = new VisualState { Hovered = ust.Hovered, Pressed = ust.Held, Disabled = !enabled };
            var dnState = new VisualState { Hovered = dst.Hovered, Pressed = dst.Held, Disabled = !enabled };
            ui.Surface(up, Interaction.ResolveAnimated(buttonSkin.Body, upState, ust.HoverT, ust.PressT),
                SurfaceLevel.Raised, ust.HoverT, ust.PressT);
            ui.Surface(dn, Interaction.ResolveAnimated(buttonSkin.Body, dnState, dst.HoverT, dst.PressT),
                SurfaceLevel.Raised, dst.HoverT, dst.PressT);
            var upInk = Interaction.ResolveAnimated(buttonSkin.Label, upState, ust.HoverT, ust.PressT).Color;
            var dnInk = Interaction.ResolveAnimated(buttonSkin.Label, dnState, dst.HoverT, dst.PressT).Color;
            ui.CaretUp(up.CenterX, up.CenterY, 7f, 1.5f, upInk);
            ui.CaretDown(dn.CenterX, dn.CenterY, 7f, 1.5f, dnInk);
        }

    private static ReadOnlySpan<char> FormatNumber(UiContext ctx, float value, string? format)
    {
        ReadOnlySpan<char> fmt = format ?? "0.##";
        var buffer = ctx.RentText(64);
        if (value.TryFormat(buffer, out int written, fmt, null)) return buffer[..written];
        buffer = ctx.RentText(160);
        return value.TryFormat(buffer, out written, fmt, null) ? buffer[..written] : default;
    }

    private static int FitCount(ref Ui view, ReadOnlySpan<char> text, float maxWidth, TextStyle style)
    {
        if (text.IsEmpty) return 0;
        var g = view.Context.ResolveFont(
            view.Theme.Metrics.FontSize * (style.Scale <= 0f ? 1f : style.Scale), style.Bold, out float scale);
        if (g is null) return text.Length;

        if (FitPrefix(g, scale, text, maxWidth, style.LetterSpacing) >= text.Length) return text.Length;
        float ellipsisW = g.Measure("…".AsSpan(), style.LetterSpacing) * scale;
        return FitPrefix(g, scale, text, MathF.Max(0f, maxWidth - ellipsisW), style.LetterSpacing);
    }

    private static int FitPrefix(GlyphTable g, float scale, ReadOnlySpan<char> text, float maxWidth, float letterSpacing)
    {
        float used = 0f;
        int prev = 0;
        for (int i = 0; i < text.Length;)
        {
            int cp = text[i];
            int length = 1;
            // 代理对不能被截断，否则省略号前面会留下半个码位
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                cp = char.ConvertToUtf32(text[i], text[i + 1]);
                length = 2;
            }
            float adv = g.ResolveAdvance(cp) * scale;
            if (prev != 0) adv += g.GetKern(prev, cp) * scale;
            if (i > 0) adv += letterSpacing;
            if (used + adv > maxWidth) return i;
            used += adv;
            prev = cp;
            i += length;
        }
        return text.Length;
    }
    }
}
