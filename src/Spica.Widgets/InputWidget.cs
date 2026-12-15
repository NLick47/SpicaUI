using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class InputWidget
{
    extension(ref Ui ui)
    {
        public WidgetState Input(string id, ref string value, float width = 220f, string placeholder = "",
            bool enabled = true)
        {
            var ctx = ui.Context;
            var m = ui.Theme.Metrics;
            var g = ui.Glyphs;
            float lineH = g is null ? 16f : g.LineHeight;
            float h = m.ControlHeight;

            Rect r = ctx.Allocate(width, h);
            return InputCore(ref ui, id, ref value, r, placeholder, singleLine: true, enabled);
        }

        public WidgetState Input(string id, ref string value, Rect rect, string placeholder = "",
            bool enabled = true, BoxStyle? style = null, bool focusRing = true, bool password = false)
            => InputCore(ref ui, id, ref value, rect, placeholder, singleLine: true, enabled, style, focusRing, password);

        public WidgetState TextArea(string id, ref string value, Rect rect, string placeholder = "",
            bool enabled = true, BoxStyle? style = null, bool focusRing = true)
            => InputCore(ref ui, id, ref value, rect, placeholder, singleLine: false, enabled, style, focusRing);

        public WidgetState InputFill(string id, ref string value, string placeholder = "", bool enabled = true)
        {
            var ctx = ui.Context;
            var m = ui.Theme.Metrics;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : 200f;
            Rect r = ctx.Allocate(w, m.ControlHeight);
            return InputCore(ref ui, id, ref value, r, placeholder, singleLine: true, enabled);
        }

        public WidgetState TextArea(string id, ref string value, float height = 120f, string placeholder = "",
            bool enabled = true)
        {
            var ctx = ui.Context;
            float w = ctx.LayoutDepth > 0 ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content.W : 300f;
            Rect r = ctx.Allocate(w, height);
            return InputCore(ref ui, id, ref value, r, placeholder, singleLine: false, enabled);
        }
    }

    private static WidgetState InputCore(ref Ui ui, string id, ref string value, Rect r,
        string placeholder, bool singleLine, bool enabled, BoxStyle? styleOverride = null,
        bool focusRing = true, bool password = false)
    {
        var ctx = ui.Context;
        var t = ui.Theme;
        var m = t.Metrics;
        var g = ui.Glyphs;
        var input = ctx.Input;

        float lineH = g is null ? 16f : g.LineHeight;
        int wid = WidgetId.Hash(id);
        var st = Interaction.Update(ctx, wid, r, focusable: enabled);

        value ??= string.Empty;

        bool focused = st.Focused && enabled;

        if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.IBeam);

        if (focused)
        {
            ctx.CaretPos = Math.Clamp(ctx.CaretPos, 0, value.Length);
            ctx.SelectionStart = Math.Clamp(ctx.SelectionStart, 0, value.Length);

            if (input.Preedit.IsEmpty)
            {
                if (input.SelectAllPressed || input.CtrlAPressed) TextEditing.SelectAll(ctx, value);

                if ((input.CopyPressed || input.CutPressed) && !password)
                {
                    if (TextEditing.HasSelection(ctx))
                    {
                        int a = TextEditing.SelStart(ctx), b = TextEditing.SelEnd(ctx);
                        ctx.Platform?.SetClipboardText(value[a..b]);
                        if (input.CutPressed) value = TextEditing.DeleteSelection(ctx, value);
                    }
                }

                if (input.PastePressed && ctx.Platform is not null)
                {
                    if (ctx.Platform.TryGetClipboardText(out var clip) && clip.Length > 0)
                    {
                        var paste = singleLine ? clip.Replace("\r", "").Replace("\n", " ") : clip;
                        value = TextEditing.InsertAtCaret(ctx, value, paste);
                    }
                }

                if (input.BackspacePressed)
                {
                    if (TextEditing.HasSelection(ctx)) value = TextEditing.DeleteSelection(ctx, value);
                    else if (ctx.CaretPos > 0)
                    {
                        int start = ctx.CaretPos - 1;
                        if (start > 0 && char.IsLowSurrogate(value[start]) && char.IsHighSurrogate(value[start - 1]))
                            start--;
                        value = value.Remove(start, ctx.CaretPos - start);
                        ctx.CaretPos = start;
                        ctx.SelectionStart = start;
                    }
                }
                else if (input.DeletePressed)
                {
                    if (TextEditing.HasSelection(ctx)) value = TextEditing.DeleteSelection(ctx, value);
                    else if (ctx.CaretPos < value.Length)
                    {
                        int count = char.IsHighSurrogate(value[ctx.CaretPos])
                            && ctx.CaretPos + 1 < value.Length
                            && char.IsLowSurrogate(value[ctx.CaretPos + 1]) ? 2 : 1;
                        value = value.Remove(ctx.CaretPos, count);
                    }
                }
                else if (input.LeftPressedKey)
                {
                    if (input.ShiftDown)
                    {
                        if (ctx.CaretPos > 0)
                        {
                            ctx.CaretPos--;
                            if (ctx.CaretPos > 0 && char.IsLowSurrogate(value[ctx.CaretPos])
                                && char.IsHighSurrogate(value[ctx.CaretPos - 1])) ctx.CaretPos--;
                        }
                    }
                    else if (TextEditing.HasSelection(ctx)) ctx.CaretPos = TextEditing.SelStart(ctx);
                    else if (ctx.CaretPos > 0)
                    {
                        ctx.CaretPos--;
                        if (ctx.CaretPos > 0 && char.IsLowSurrogate(value[ctx.CaretPos])
                            && char.IsHighSurrogate(value[ctx.CaretPos - 1])) ctx.CaretPos--;
                    }
                    if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                }
                else if (input.RightPressedKey)
                {
                    if (input.ShiftDown)
                    {
                        if (ctx.CaretPos < value.Length)
                        {
                            ctx.CaretPos++;
                            if (ctx.CaretPos < value.Length && char.IsLowSurrogate(value[ctx.CaretPos])
                                && char.IsHighSurrogate(value[ctx.CaretPos - 1])) ctx.CaretPos++;
                        }
                    }
                    else if (TextEditing.HasSelection(ctx)) ctx.CaretPos = TextEditing.SelEnd(ctx);
                    else if (ctx.CaretPos < value.Length)
                    {
                        ctx.CaretPos++;
                        if (ctx.CaretPos < value.Length && char.IsLowSurrogate(value[ctx.CaretPos])
                            && char.IsHighSurrogate(value[ctx.CaretPos - 1])) ctx.CaretPos++;
                    }
                    if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                }
                else if (input.HomePressed)
                {
                    ctx.CaretPos = singleLine ? 0 : TextEditing.LineStart(value, ctx.CaretPos);
                    if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                }
                else if (input.EndPressed)
                {
                    ctx.CaretPos = singleLine ? value.Length : TextEditing.LineEnd(value, ctx.CaretPos);
                    if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                }
            }

            if (!input.TextInput.IsEmpty)
            {
                var insert = input.TextInput;
                if (singleLine)
                {
                    // ref struct 方法里 stackalloc 生命周期跨不了作用域
                    var tmp = ctx.RentText(insert.Length);
                    int n = 0;
                    for (int i = 0; i < insert.Length && n < tmp.Length; i++)
                    {
                        char c = insert[i];
                        if (c == '\n' || c == '\r') continue;
                        tmp[n++] = c;
                    }
                    insert = tmp[..n];
                }
                if (insert.Length > 0) value = TextEditing.InsertAtCaret(ctx, value, insert);
            }
        }

        var skin = ctx.Styles.Field();
        float focusT = enabled
            ? ui.AnimValue(wid ^ 0x494E50, focused ? 1f : 0f, 0.075f)
            : 0f;
        var state = new VisualState
        {
            Hovered = st.Hovered,
            Pressed = st.Held,
            Focused = focused,
            Disabled = !enabled,
        };
        var fieldBox = styleOverride ?? Interaction.ResolveAnimated(skin.Box, state, st.HoverT, st.PressT, 0f, focusT);
        ui.Surface(r, fieldBox, styleOverride is null ? SurfaceLevel.Sunken : SurfaceLevel.Base);

        float padX = m.PaddingX;
        var textArea = new Rect(r.X + padX, r.Y, r.W - padX * 2, r.H);

        var textStyle = Interaction.ResolveAnimated(skin.Text, state, st.HoverT, st.PressT);
        if (singleLine) textStyle = textStyle with { AlignY = 0.5f };

        float inkTop = singleLine ? (r.H - lineH) * 0.5f : 0f;

        string shown = password && value.Length > 0 ? new string('•', value.Length) : value;

        using (ui.Clip(textArea))
        {
            if (value.Length == 0 && input.Preedit.IsEmpty && placeholder.Length > 0)
            {
                var placeholderColor = Interaction.ResolveAnimated(skin.Placeholder, state, st.HoverT, st.PressT, 0f, focusT);
                ui.Text(placeholder, textArea, textStyle with { Color = placeholderColor });
            }
            else if (singleLine)
            {
                float caretPx = ui.MeasureText(shown.AsSpan(0, Math.Min(ctx.CaretPos, shown.Length)));
                float shift = 0f;
                if (focused && caretPx > textArea.W - 4f) shift = caretPx - (textArea.W - 4f);
                else if (focused && caretPx < shift) shift = Math.Max(0f, caretPx);

                var drawArea = textArea.Offset(-shift, 0f);
                DrawSelection(ref ui, ctx, shown, drawArea, lineH, inkTop, padX);
                ui.Text(shown, drawArea, textStyle);
                DrawCaret(ref ui, ctx, shown, drawArea, lineH, inkTop, focused, input, padX);
            }
            else
            {
                DrawSelection(ref ui, ctx, shown, textArea, lineH, 0f, padX);
                ui.Text(shown, textArea, textStyle);
                DrawCaret(ref ui, ctx, shown, textArea, lineH, 0f, focused, input, padX);
            }
        }

        if (focused)
        {
            input.TextInputArea = new Rect(
                r.X + padX + ui.MeasureText(shown.AsSpan(0, Math.Min(ctx.CaretPos, shown.Length))),
                r.Y + inkTop, 2f, lineH);        }

        if (st.Clicked && enabled)
        {
            float relX = input.MouseX - textArea.X;
            ctx.CaretPos = TextEditing.IndexAtX(g, shown, relX);
            ctx.SelectionStart = ctx.CaretPos;
            ctx.CaretBlinkAt = ctx.Now;
        }

        if (st.DoubleClicked && enabled)
        {
            float relX = input.MouseX - textArea.X;
            TextEditing.SelectWordAt(ctx, value, TextEditing.IndexAtX(g, shown, relX));
        }

        if (focused && (input.AnyKeyPressed || !input.TextInput.IsEmpty))
            ctx.CaretBlinkAt = ctx.Now;

        if (focusRing && focused)
            Interaction.DrawFocusRing(ctx, ref ui, r, fieldBox.Radius, keyboardOnly: false);

        return st;
    }

    private static void DrawSelection(ref Ui ui, UiContext ctx, string value, in Rect area, float lineH,
        float inkTop, float padX)
    {
        if (!TextEditing.HasSelection(ctx)) return;
        var glyphs = ui.Glyphs;
        if (glyphs is null) return;

        int a = TextEditing.SelStart(ctx), b = TextEditing.SelEnd(ctx);
        if (a >= b) return;

        int lineStart = 0;
        float y = area.Y + inkTop;
        int i = 0;
        while (i <= value.Length)
        {
            if (i == value.Length || value[i] == '\n')
            {
                int segA = Math.Max(a, lineStart);
                int segB = Math.Min(b, i);
                if (segA < segB)
                {
                    float x0 = area.X + glyphs.Measure(value.AsSpan(lineStart, segA - lineStart));
                    float x1 = area.X + glyphs.Measure(value.AsSpan(lineStart, segB - lineStart));
                    ui.Fill(new Rect(x0, y, x1 - x0, lineH), ctx.Styles.Field().Selection.Normal);
                }
                if (i == value.Length) break;
                lineStart = i + 1;
                y += lineH;
            }
            i++;
        }
    }

    private static void DrawCaret(ref Ui ui, UiContext ctx, string value, in Rect area, float lineH,
        float inkTop, bool focused, InputSnapshot input, float padX)
    {
        if (!focused) return;
        var glyphs = ui.Glyphs;
        if (glyphs is null) return;

        int caret = Math.Min(ctx.CaretPos, value.Length);
        int lineStart = TextEditing.LineStart(value, caret);
        int lineIdx = 0;
        for (int k = 0; k < lineStart; k++) if (value[k] == '\n') lineIdx++;

        float caretX = area.X + glyphs.Measure(value.AsSpan(lineStart, caret - lineStart));
        float caretY = area.Y + inkTop + lineIdx * lineH;

        if (!input.Preedit.IsEmpty)
        {
            var preedit = input.Preedit;
            ui.Text(preedit, new Rect(caretX, caretY, area.Right - caretX, lineH),
                ctx.Theme.TextStyle with { Color = ctx.Styles.Field().Caret.Normal });
            float pw = ui.MeasureText(preedit);
            ui.Hairline(caretX, caretY + lineH - 2f, pw, false, ctx.Styles.Field().Caret.Normal);

            float inner = caretX + ui.MeasureText(preedit[..Math.Min(input.PreeditCursor, preedit.Length)]);
            ui.Hairline(inner, caretY, lineH, true, ctx.Styles.Field().Caret.Normal);
            return;
        }

        bool on = ((ctx.Now - ctx.CaretBlinkAt) % 1.06) < 0.53;
        if (on) ui.Hairline(caretX, caretY, lineH, true, ctx.Styles.Field().Caret.Normal,
            thickness: ctx.Theme.Metrics.CaretWidth);

        double phase = (ctx.Now - ctx.CaretBlinkAt) % 1.06;
        ctx.RequestWake(ctx.Now + (phase < 0.53 ? 0.53 - phase : 1.06 - phase));
    }
}
