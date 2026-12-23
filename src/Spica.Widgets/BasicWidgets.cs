using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class BasicWidgets
{
    extension(ref Ui ui)
    {
        public WidgetState Button(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            ButtonStyle style = default)
            => ui.Button(id, h.Text, style);

        public WidgetState Button(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            float width, ButtonStyle style = default)
            => ui.Button(id, h.Text, width, style);

        public WidgetState Button(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            Rect rect, ButtonStyle style = default)
            => ui.Button(id, h.Text, rect, style);

        public WidgetState IconButton(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            float size = 0f)
            => ui.IconButton(id, h.Text, size);

        public void Badge([InterpolatedStringHandlerArgument("ui")] TextHandler h, in Color color)
            => ui.Badge(h.Text, color);

        public WidgetState Button(string id, ReadOnlySpan<char> label, ButtonStyle style = default)
        {
            var m = ui.Theme.Metrics;
            if (style.Label.Normal.Color.A == 0) style = ui.Context.Styles.Button();

            float textW = ui.MeasureText(label);
            float w = textW + style.Body.Normal.Padding * 2f;
            return ButtonCore(ref ui, id, label, w, m.ControlHeight, style);
        }

        public WidgetState Button(string id, ReadOnlySpan<char> label, float width, ButtonStyle style = default)
        {
            var m = ui.Theme.Metrics;
            if (style.Label.Normal.Color.A == 0) style = ui.Context.Styles.Button();
            return ButtonCore(ref ui, id, label, width, m.ControlHeight, style);
        }

        public WidgetState Button(string id, ReadOnlySpan<char> label, Rect rect, ButtonStyle style = default)
        {
            if (style.Label.Normal.Color.A == 0) style = ui.Context.Styles.Button();
            return ButtonCoreRect(ref ui, id, label, rect, style);
        }

        public WidgetState Button(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            Rect rect, ButtonStyle style, ButtonOptions options)
            => ui.Button(id, h.Text, rect, style, options);

        public WidgetState Button(string id, ReadOnlySpan<char> label, Rect rect,
            in ButtonStyle style, in ButtonOptions options)
            => ButtonCoreRectOptions(ref ui, ui.Context.ScopedHash(id), label, rect, style, options);

        public WidgetState Button(int id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            Rect rect, in ButtonStyle style, in ButtonOptions options)
            => ButtonCoreRectOptions(ref ui, id, h.Text, rect, style, options);

        public WidgetState Button(int id, ReadOnlySpan<char> label, Rect rect,
            in ButtonStyle style, in ButtonOptions options)
            => ButtonCoreRectOptions(ref ui, id, label, rect, style, options);

        public float ButtonWidth([InterpolatedStringHandlerArgument("ui")] TextHandler h,
            ButtonOptions options = default, ButtonStyle? style = null)
            => ui.ButtonWidth(h.Text, options, style);

        public float ButtonWidth(ReadOnlySpan<char> label,
            ButtonOptions options = default, ButtonStyle? style = null)
        {
            var s = style ?? ui.Context.Styles.Button();
            return ButtonWidthCore(ref ui, label, options, in s);
        }

        public WidgetState IconButton(string id, ReadOnlySpan<char> glyph, float size = 0f)
        {
            var m = ui.Theme.Metrics;
            if (size <= 0f) size = m.ControlHeight;
            ref readonly var style = ref ui.Context.Styles.Button();
            return ButtonCore(ref ui, id, glyph, size, size, style);
        }

        public WidgetState Checkbox(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            ref bool value, bool enabled = true)
            => ui.Checkbox(id, h.Text, ref value, enabled);

        public WidgetState Checkbox(string id, ReadOnlySpan<char> label, ref bool value, bool enabled = true)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            float lineH = ui.Context.LineHeight();
            float boxSize = m.CheckboxSize > 0f ? m.CheckboxSize : lineH;
            float gap = m.Spacing * 0.75f;

            float textW = ui.MeasureText(label);
            Rect r = ctx.Allocate(boxSize + gap + textW, Math.Max(boxSize, m.ControlHeight * 0.8f));
            int wid = ctx.ScopedHash(id);
            var st = Interaction.Update(ctx, wid, r, focusable: enabled);

            if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            if (enabled && (st.Clicked || st.Activated)) value = !value;

            var boxRect = new Rect(r.X, r.Y + (r.H - boxSize) * 0.5f, boxSize, boxSize);
            float checkT = enabled
                ? ui.AnimValue(wid ^ 0x43484B, value ? 1f : 0f, (float)t.Motion.ToggleSeconds * 0.5f)
                : (value ? 1f : 0f);

            ref readonly var skin = ref ctx.Styles.Checkbox();
            var state = new VisualState
            {
                Hovered = st.Hovered,
                Pressed = st.Held,
                Focused = st.Focused,
                Selected = value,
                Disabled = !enabled,
            };
            var border = Interaction.ResolveAnimated(skin.Border, state, st.HoverT, st.PressT, checkT);
            var fill = Interaction.ResolveAnimated(skin.Fill, state, st.HoverT, st.PressT, checkT);

            ui.Box(boxRect, new BoxStyle
            {
                Fill = fill,
                Border = border,
                BorderWidth = m.BorderWidth,
                Radius = MathF.Max(4f, boxSize * 0.24f),
                Padding = 0,
            });

            var mark = Interaction.ResolveAnimated(skin.Mark, state, st.HoverT, st.PressT, checkT);
            if (mark.A > 1)
            {
                float x0 = boxRect.X + boxSize * 0.24f;
                float y0 = boxRect.Y + boxSize * 0.52f;
                float x1 = boxRect.X + boxSize * 0.43f;
                float y1 = boxRect.Y + boxSize * 0.70f;
                float x2 = boxRect.X + boxSize * 0.77f;
                float y2 = boxRect.Y + boxSize * 0.32f;
                float checkWidth = MathF.Max(1.5f, boxSize * 0.105f);
                // 先短边后长边，按进度描出来
                float first = Ease.Clamp01(checkT * 2f);
                float second = Ease.Clamp01(checkT * 2f - 1f);
                if (first > 0f)
                    ui.Line(x0, y0, x0 + (x1 - x0) * first, y0 + (y1 - y0) * first, checkWidth, mark);
                if (second > 0f)
                    ui.Line(x1, y1, x1 + (x2 - x1) * second, y1 + (y2 - y1) * second, checkWidth, mark);
            }

            if (!label.IsEmpty)
            {
                var labelStyle = Interaction.ResolveAnimated(skin.Label, state, st.HoverT, st.PressT);
                ui.Text(label, new Rect(boxRect.Right + gap, r.Y, textW, r.H), labelStyle);
            }

            if (st.Focused && enabled)
                Interaction.DrawFocusRing(ctx, ref ui, boxRect, boxSize * 0.28f);
            return st;
        }

        public WidgetState Radio(string id, [InterpolatedStringHandlerArgument("ui")] TextHandler h,
            ref int selected, int index, bool enabled = true)
            => ui.Radio(id, h.Text, ref selected, index, enabled);

        public WidgetState Radio(string id, ReadOnlySpan<char> label, ref int selected, int index, bool enabled = true)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;
            float lineH = ui.Context.LineHeight();
            float size = lineH;
            float gap = m.Spacing * 0.75f;

            float textW = ui.MeasureText(label);
            Rect r = ctx.Allocate(size + gap + textW, Math.Max(size, m.ControlHeight * 0.8f));
            int wid = ctx.ScopedHash(id);
            var st = Interaction.Update(ctx, wid, r, focusable: enabled);

            if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            if (enabled && (st.Clicked || st.Activated)) selected = index;

            bool on = selected == index;
            size = m.CheckboxSize > 0f ? m.CheckboxSize : size;
            var circle = new Rect(r.X, r.Y + (r.H - size) * 0.5f, size, size);
            float dotT = ui.AnimValue(wid ^ 0x52414449, on ? 1f : 0f, (float)t.Motion.ToggleSeconds * 0.5f);

            ref readonly var skin = ref ctx.Styles.Radio();
            var state = new VisualState
            {
                Hovered = st.Hovered,
                Pressed = st.Held,
                Focused = st.Focused,
                Selected = on,
                Disabled = !enabled,
            };
            var border = Interaction.ResolveAnimated(skin.Border, state, st.HoverT, st.PressT, dotT);
            var fill = Interaction.ResolveAnimated(skin.Fill, state, st.HoverT, st.PressT, dotT);

            float outerR = size * 0.5f;
            ui.FillCircle(circle.CenterX, circle.CenterY, outerR, border);
            ui.FillCircle(circle.CenterX, circle.CenterY, outerR - m.BorderWidth, fill);

            var dot = Interaction.ResolveAnimated(skin.Dot, state, st.HoverT, st.PressT, dotT);
            if (dot.A > 2)
            {
                float dotR = size * (0.17f + dotT * 0.06f);
                ui.FillCircle(circle.CenterX, circle.CenterY, dotR, dot);
            }

            if (!label.IsEmpty)
            {
                var labelStyle = Interaction.ResolveAnimated(skin.Label, state, st.HoverT, st.PressT);
                ui.Text(label, new Rect(circle.Right + gap, r.Y, textW, r.H), labelStyle);
            }

            if (st.Focused && enabled) Interaction.DrawFocusRing(ctx, ref ui, circle, size * 0.5f);
            return st;
        }

        public WidgetState Switch(string id, ref bool value, bool enabled = true)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;

            float h = m.ControlHeight * m.SwitchHeightRatio;
            float w = h * m.SwitchWidthRatio;
            Rect r = ctx.Allocate(w, m.ControlHeight);
            int wid = ctx.ScopedHash(id);
            var st = Interaction.Update(ctx, wid, r, focusable: enabled);

            if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);
            if (enabled && (st.Clicked || st.Activated)) value = !value;

            var track = new Rect(r.X, r.Y + (r.H - h) * 0.5f, w, h);

            float onT = ui.AnimValue(wid ^ 0x5EED, value ? 1f : 0f, (float)t.Motion.ToggleSeconds * 0.5f);
            ref readonly var skin = ref ctx.Styles.Switch();
            var state = new VisualState
            {
                Hovered = st.Hovered,
                Pressed = st.Held,
                Focused = st.Focused,
                Selected = value,
                Disabled = !enabled,
            };
            var trackBox = Interaction.ResolveAnimated(skin.Track, state, st.HoverT, st.PressT, onT);
            if (enabled && onT > 0.01f)
            {
                Color baseColor = Color.Lerp(trackBox.Fill, Color.White, st.HoverT * 0.10f + st.PressT * 0.04f);
                trackBox = trackBox with
                {
                    Fill = baseColor,
                    Gradient = Gradient.Horizontal(baseColor, Color.Lerp(baseColor, Color.White, 0.18f * onT)),
                };
            }
            ui.Box(track, trackBox with { Radius = h * 0.5f });

            float knobR = h * 0.5f - 3f + st.PressT * 0.5f;
            float travel = MathF.Max(0f, track.W - knobR * 2f - 6f);
            float knobX = track.X + 3f + travel * onT;
            var knob = new Rect(knobX, track.Y + (h - knobR * 2f) * 0.5f, knobR * 2, knobR * 2);

            if (st.PressT > 0.01f)
            {
                float stretch = st.PressT * 2.5f;
                float stretchX = onT < 0.5f ? stretch * 0.5f : 0f;
                knob = new Rect(knob.X - stretchX, knob.Y, knob.W + stretch, knob.H);
            }
            var shadow = Interaction.ResolveAnimated(skin.KnobShadow, state, st.HoverT, st.PressT, onT);
            var knobColor = Interaction.ResolveAnimated(skin.Knob, state, st.HoverT, st.PressT, onT);
            ui.Shadow(knob, knobR, shadow, 2f, 1f);
            ui.FillCircle(knob.CenterX, knob.CenterY, knobR, knobColor);

            if (st.Focused && enabled) Interaction.DrawFocusRing(ctx, ref ui, track, h * 0.5f);
            return st;
        }

        public WidgetState Slider(string id, ref float value, float min, float max, Rect rect, bool enabled = true)
        {
            var ctx = ui.Context;
            int idx = ctx.PushLayout(rect, 0f, isRow: false);
            var st = ui.Slider(id, ref value, min, max, rect.W, enabled);
            ctx.LayoutDepth = idx;
            return st;
        }

        public WidgetState SliderInput(string id, ref float value01, Rect hit, bool focusable = true,
            float step = 0.01f, CursorShape cursor = CursorShape.ResizeH, bool enabled = true)
            => SliderInputCore(ref ui, ui.Context.ScopedHash(id), ref value01, hit, focusable, step, cursor, enabled);

        public WidgetState SliderInput(int id, ref float value01, Rect hit, bool focusable = true,
            float step = 0.01f, CursorShape cursor = CursorShape.ResizeH, bool enabled = true)
            => SliderInputCore(ref ui, id, ref value01, hit, focusable, step, cursor, enabled);

        public WidgetState Slider(string id, ref float value, float min, float max, float width = 180f, bool enabled = true)
        {
            var ctx = ui.Context;
            var t = ui.Theme;
            var m = t.Metrics;

            Rect r = ctx.Allocate(width, m.ControlHeight);
            float t01 = max > min ? (value - min) / (max - min) : 0f;
            var st = ui.SliderInput(id, ref t01, r, focusable: enabled, step: 0.01f, enabled: enabled);
            if (enabled)
            {
                if (st.Held) value = min + (max - min) * t01;
                else if (st.Focused && (ctx.Input.LeftPressedKey || ctx.Input.RightPressedKey))
                    value = Math.Clamp(min + (max - min) * t01, min, max);
            }
            if (max > min) t01 = (value - min) / (max - min);

            ref readonly var skin = ref ctx.Styles.Slider();
            var state = new VisualState
            {
                Hovered = st.Hovered,
                Pressed = st.Held,
                Focused = st.Focused,
                Disabled = !enabled,
            };

            float trackH = m.SliderTrackHeight + MathF.Max(st.HoverT, st.PressT) * 1f;
            float trackY = r.Y + (r.H - trackH) * 0.5f;
            var track = new Rect(r.X, trackY, r.W, trackH);

            var trackBox = Interaction.ResolveAnimated(skin.Track, state, st.HoverT, st.PressT);
            ui.Box(track, trackBox with { Radius = trackH * 0.5f });

            if (t01 > 0f)
            {
                float fillW = t01 <= 0.001f ? 0f : MathF.Max(trackH, r.W * t01);
                var fill = new Rect(r.X, trackY, MathF.Min(r.W, fillW), trackH);
                var fillColor = Interaction.ResolveAnimated(skin.Fill, state, st.HoverT, st.PressT);
                Color fillTo = Color.Lerp(fillColor, Color.White, enabled ? 0.16f : 0f);
                ui.Box(fill, new BoxStyle
                {
                    Fill = fillColor,
                    Gradient = enabled ? Gradient.Horizontal(fillColor, fillTo) : null,
                    Border = Color.Transparent, BorderWidth = 0, Radius = trackH * 0.5f, Padding = 0,
                });
            }

            float knobR = m.SliderKnobRadius + st.HoverT * 1f + st.PressT * 1.5f;
            float centerX = r.X + r.W * t01;
            float knobX = centerX - knobR;
            var knob = new Rect(knobX, r.Y + (r.H - knobR * 2) * 0.5f, knobR * 2, knobR * 2);

            var halo = Interaction.ResolveAnimated(skin.Halo, state, st.HoverT, st.PressT);
            if (halo.A > 2)
                ui.FillCircle(centerX, knob.CenterY, knobR + 4f, halo);

            var thumbColor = Interaction.ResolveAnimated(skin.Thumb, state, st.HoverT, st.PressT);
            var thumbInner = Interaction.ResolveAnimated(skin.ThumbInner, state, st.HoverT, st.PressT);
            ui.Shadow(knob, knobR, t.Palette.Shadow.WithAlpha(0.4f), 2f, 1f);
            ui.FillCircle(centerX, knob.CenterY, knobR, thumbColor);
            ui.FillCircle(centerX, knob.CenterY, MathF.Max(0f, knobR - 1f), thumbInner);

            if (st.Focused && enabled)
                Interaction.DrawFocusRing(ctx, ref ui,
                    new Rect(r.X, r.Y + (r.H - 18f) * 0.5f, r.W, 18f), 9f, keyboardOnly: false);
            return st;
        }

        public void ProgressBar(float value01, float height = 8f, Rect? area = null,
            Color? color = null, int id = 0)
        {
            var ctx = ui.Context;
            ref readonly var skin = ref ctx.Styles.Progress();

            Rect r = area ?? ctx.Allocate(ctx.LayoutDepth > 0
                ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W
                : ctx.ViewportW, height, stretchWidth: true);

            int key = id != 0
                ? id
                : WidgetId.Mix(0x50524731, (int)r.X * 73856093 ^ (int)r.Y * 19349663);
            float v = ui.AnimValue(key, Ease.Clamp01(value01), (float)ui.Theme.Motion.ToggleSeconds * 0.5f);

            var trackBox = Interaction.ResolveAnimated(skin.Track, VisualState.Normal, 0f, 0f);
            ui.Surface(r, trackBox with { Radius = height * 0.5f }, SurfaceLevel.Sunken);

            if (v > 0.001f)
            {
                var fill = new Rect(r.X, r.Y, Math.Max(r.W * v, height), r.H);
                var fillColor = color ?? Interaction.ResolveAnimated(skin.Fill, VisualState.Normal, 0f, 0f);
                ui.Box(fill, new BoxStyle
                {
                    Fill = fillColor,
                    Border = Color.Transparent, BorderWidth = 0, Radius = height * 0.5f, Padding = 0,
                });
            }
        }

        public void Separator(float thickness = 1f)
        {
            var ctx = ui.Context;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : ctx.ViewportW;
            Rect r = ctx.Allocate(w, thickness + ui.Theme.Spacing);
            ui.Hairline(r.X, r.Y + ui.Theme.Spacing * 0.5f, r.W, false,
                ui.Theme.Palette.Border, thickness);
        }

        public void Spacer(float size = -1f)
        {
            if (size < 0f) size = ui.Theme.Spacing;
            ui.Context.Allocate(0, size);
        }

        public void Heading([InterpolatedStringHandlerArgument("ui")] TextHandler h)
            => ui.Heading(h.Text);

        public void Heading(ReadOnlySpan<char> text)
        {
            float scale = ui.Theme.SnapScale(1.35f);
            float lineH = ui.Context.LineHeight(scale);
            bool stretch = ui.Context.LayoutDepth == 0 || !ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].IsRow;
            var slot = ui.Context.Allocate(ui.MeasureText(text, scale), lineH, stretchWidth: stretch);
            ui.Text(text, slot, ui.Theme.TextStyle with { Scale = scale });
        }

        public void Label([InterpolatedStringHandlerArgument("ui")] TextHandler h, bool dim = false)
            => ui.Label(h.Text, dim);

        public void Label(ReadOnlySpan<char> text, bool dim = false)
        {
            float lineH = ui.Context.LineHeight();
            bool stretch = ui.Context.LayoutDepth == 0 || !ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].IsRow;
            var slot = ui.Context.Allocate(ui.MeasureText(text), lineH, stretchWidth: stretch);
            ui.Text(text, slot, dim ? ui.Theme.TextDimStyle : ui.Theme.TextStyle);
        }

        public void Badge(ReadOnlySpan<char> text, in Color color)
        {
            var m = ui.Theme.Metrics;
            float lineH = ui.Context.LineHeight();
            float scale = ui.Theme.SnapScale(0.92f);
            float padX = m.PaddingX * 0.6f;
            float h = lineH * scale;
            float w = ui.MeasureText(text, scale) + padX * 2f;

            Rect r = ui.Context.Allocate(w, h);
            ui.Box(r, new BoxStyle
            {
                Fill = color.WithAlpha(0.18f),
                Border = color.WithAlpha(0.5f),
                BorderWidth = 1f,
                Radius = h * 0.5f,
                Padding = 0,
            });
            ui.Text(text, new Rect(r.X, r.Y, r.W, r.H),
                new TextStyle { Color = color, Scale = scale, AlignX = 0.5f, AlignY = 0.5f });
        }

        public void FocusRing(in Rect r) => Interaction.DrawFocusRing(ui.Context, ref ui, r, ui.Theme.Metrics.Radius);
    }

    private static WidgetState SliderInputCore(ref Ui ui, int wid, ref float value01, Rect hit,
        bool focusable, float step, CursorShape cursor, bool enabled)
    {
        if (!enabled) return default;
        var ctx = ui.Context;
        var st = Interaction.Update(ctx, wid, hit, focusable: focusable);
        if (st.Hovered || st.Held) Interaction.SetCursor(ctx, cursor);
        if (st.Focused)
        {
            ctx.CaptureKey(KeyCode.Left);
            ctx.CaptureKey(KeyCode.Right);
        }
        if (st.Held && hit.W > 0f)
            value01 = Ease.Clamp01((ctx.Input.MouseX - hit.X) / hit.W);
        else if (st.Focused && step > 0f)
        {
            if (ctx.Input.LeftPressedKey) value01 -= step;
            if (ctx.Input.RightPressedKey) value01 += step;
            value01 = Ease.Clamp01(value01);
        }
        return st;
    }

    private static WidgetState ButtonCore(ref Ui ui, string id, ReadOnlySpan<char> label,
        float width, float height, in ButtonStyle style)
    {
        var ctx = ui.Context;

        Rect r = ctx.Allocate(width, height);
        int wid = ctx.ScopedHash(id);
        var st = Interaction.Update(ctx, wid, r, focusable: true);

        if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);

        var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
        var box = Interaction.ResolveAnimated(style.Body, state, st.HoverT, st.PressT);
        DrawButtonBody(ref ui, r, box, st.HoverT, st.PressT);

        float pressOffset = st.PressT * 1f;
        var textStyle = Interaction.ResolveAnimated(style.Label, state, st.HoverT, st.PressT);
        ui.Text(label, new Rect(r.X, r.Y + pressOffset, r.W, r.H),
            textStyle with { AlignX = 0.5f, AlignY = 0.5f });

        if (st.Focused) Interaction.DrawFocusRing(ctx, ref ui, r, box.Radius);
        return st;
    }

    // 没有底面的按钮（文字按钮）不该带浮起的阴影和高光
    internal static void DrawButtonBody(ref Ui ui, in Rect r, in BoxStyle box, float hoverT, float pressT)
    {
        if (box.Fill.A > 0 || box.Gradient is not null) ui.Surface(r, box, SurfaceLevel.Raised, hoverT, pressT);
        else ui.Box(r, box);
    }

    private static float ButtonWidthCore(ref Ui ui, ReadOnlySpan<char> label,
        in ButtonOptions options, in ButtonStyle style)
    {
        var labelStyle = style.Label.Normal;
        float scale = labelStyle.Scale <= 0f ? 1f : labelStyle.Scale;
        float textW = ui.MeasureText(label, scale, labelStyle.LetterSpacing, labelStyle.Bold);
        float iconW = 0f;
        if (options.Icon is not null)
            iconW = (options.IconSize > 0f ? options.IconSize : 16f)
                    + (options.IconGap > 0f ? options.IconGap : 6f);
        float padX = options.PadX > 0f ? options.PadX : ui.Theme.Metrics.PaddingX;
        return textW + iconW + padX * 2f;
    }

    private static WidgetState ButtonCoreRectOptions(ref Ui ui, int wid, ReadOnlySpan<char> label,
        Rect r, in ButtonStyle style, in ButtonOptions options)
    {
        var ctx = ui.Context;
        var st = Interaction.Update(ctx, wid, r, focusable: true);
        if (st.Hovered || st.Held) Interaction.SetCursor(ctx, CursorShape.Hand);

        var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
        var box = Interaction.ResolveAnimated(style.Body, state, st.HoverT, st.PressT);
        float scale = 1f + options.HoverScale * st.HoverT - options.PressScale * st.PressT;
        if (scale < 0.5f) scale = 0.5f;
        var draw = new Rect(r.CenterX - r.W * scale * 0.5f, r.CenterY - r.H * scale * 0.5f,
            r.W * scale, r.H * scale);
        float radius = options.Radius > 0f
            ? options.Radius * (draw.H / MathF.Max(1f, r.H))
            : box.Radius;
        if (radius > 0f && MathF.Abs(radius - box.Radius) > 0.001f)
            box = box with { Radius = radius };
        if (options.Elevated) BasicWidgets.DrawButtonBody(ref ui, draw, box, st.HoverT, st.PressT);
        else ui.Box(draw, box);

        var labelStyle = Interaction.ResolveAnimated(style.Label, state, st.HoverT, st.PressT);
        if (options.CenterLabel && options.Icon is null)
        {
            ui.Text(label, draw, labelStyle with { AlignX = 0.5f, AlignY = 0.5f });
        }
        else
        {
            float iconSize = options.IconSize > 0f ? options.IconSize : 16f;
            float iconGap = options.IconGap > 0f ? options.IconGap : 6f;
            float iconSlot = options.Icon is not null ? iconSize + iconGap : 0f;
            float labelScale = labelStyle.Scale <= 0f ? 1f : labelStyle.Scale;
            float textW = ui.MeasureText(label, labelScale, labelStyle.LetterSpacing, labelStyle.Bold);
            float x = draw.X + (draw.W - iconSlot - textW) * 0.5f;
            if (options.Icon is { } icon)
            {
                ui.Icon(icon, new Rect(x, draw.CenterY - iconSize * 0.5f, iconSize, iconSize), labelStyle.Color);
                x += iconSlot;
            }
            ui.Text(label, new Rect(x, draw.Y, textW, draw.H),
                labelStyle with { AlignX = 0f, AlignY = 0.5f });
        }

        if (st.Focused)
        {
            float focusRadius = options.Radius > 0f ? options.Radius : box.Radius;
            Interaction.DrawFocusRing(ctx, ref ui, r, focusRadius);
        }
        return st;
    }

    private static WidgetState ButtonCoreRect(ref Ui ui, string id, ReadOnlySpan<char> label,
        Rect r, in ButtonStyle style)
    {
        var ctx = ui.Context;
        int wid = ctx.ScopedHash(id);
        var st = Interaction.Update(ctx, wid, r, focusable: true);

        if (st.Hovered) Interaction.SetCursor(ctx, CursorShape.Hand);

        var state = new VisualState { Hovered = st.Hovered, Pressed = st.Held, Focused = st.Focused };
        var box = Interaction.ResolveAnimated(style.Body, state, st.HoverT, st.PressT);
        DrawButtonBody(ref ui, r, box, st.HoverT, st.PressT);

        float pressOffset = st.PressT * 1f;
        var textStyle = Interaction.ResolveAnimated(style.Label, state, st.HoverT, st.PressT);
        ui.Text(label, new Rect(r.X, r.Y + pressOffset, r.W, r.H),
            textStyle with { AlignX = 0.5f, AlignY = 0.5f });

        if (st.Focused) Interaction.DrawFocusRing(ctx, ref ui, r, box.Radius);
        return st;
    }
}
