using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class InputWidget
{
    // 视觉行缓存：控件按顺序绘制，一帧里复用这一份就够
    private static readonly TextLayout.Line[] Lines = new TextLayout.Line[256];

    extension(ref Ui ui)
    {
        public WidgetState Input(string id, ref string value, float width = 220f, string placeholder = "",
            bool enabled = true)
        {
            var ctx = ui.Context;
            var m = ui.Theme.Metrics;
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
        var m = ui.Theme.Metrics;
        var input = ctx.Input;

        int wid = ctx.ScopedHash(id);
        var st = Interaction.Update(ctx, wid, r, focusable: enabled);

        value ??= string.Empty;
        bool focused = st.Focused && enabled;

        if (enabled && st.Hovered) Interaction.SetCursor(ctx, CursorShape.IBeam);

        // 换到另一个输入框时，滚动位置和上下键的目标列作废
        if (focused && ctx.InputStateId != wid)
        {
            ctx.InputStateId = wid;
            ctx.InputScrollX = 0f;
            ctx.InputScrollY = 0f;
            ctx.InputGoalX = -1f;
            ctx.InputCaretLine = -1;
        }

        // 刚拿到焦点（点击、Tab、快捷键）：光标先收到末尾；点击定位会在下面覆盖成点击处
        if (focused && ctx.PrevFocusedId != wid)
        {
            ctx.CaretPos = value.Length;
            ctx.SelectionStart = value.Length;
            ctx.InputGoalX = -1f;
            ctx.InputCaretLine = -1;
        }

        float padX = m.PaddingX;
        var textArea = new Rect(r.X + padX, r.Y, MathF.Max(1f, r.W - padX * 2f), r.H);

        ref readonly var skin = ref ctx.Styles.Field();
        float focusT = enabled ? ui.AnimValue(wid ^ 0x494E50, focused ? 1f : 0f, 0.075f) : 0f;
        var state = new VisualState
        {
            Hovered = st.Hovered,
            Pressed = st.Held,
            Focused = focused,
            Disabled = !enabled,
        };

        // 文本对齐由控件自己按行算，样式里的对齐方式不能带进来
        var textStyle = Interaction.ResolveAnimated(skin.Text, state, st.HoverT, st.PressT)
            with { AlignX = 0f, AlignY = singleLine ? 0.5f : 0f };

        // 排版参数要和 ui.Text 完全一致，光标才会落在字上。
        // styleScale 是相对字号（给 ui.MeasureText），scale 是字形表到逻辑像素的残差倍率（直接乘字形 advance）。
        float styleScale = textStyle.Scale <= 0f ? 1f : textStyle.Scale;
        float requested = m.FontSize * styleScale;
        var glyphs = ctx.ResolveFont(requested, textStyle.Bold, out float scale);
        float spacing = textStyle.LetterSpacing;
        float lineStep = glyphs is null
            ? 16f
            : glyphs.LineHeight * scale * (textStyle.LineSpacing <= 0f ? 1f : textStyle.LineSpacing);

        if (focused)
        {
            ctx.CaretPos = Math.Clamp(ctx.CaretPos, 0, value.Length);
            ctx.SelectionStart = Math.Clamp(ctx.SelectionStart, 0, value.Length);

            string beforeValue = value;
            int beforeCaret = ctx.CaretPos;
            int beforeAnchor = ctx.SelectionStart;
            bool historyApplied = false;
            if (input.Preedit.IsEmpty && (input.UndoPressed || input.RedoPressed))
            {
                var history = TextEditing.History(ctx, wid);
                int caret = ctx.CaretPos, anchor = ctx.SelectionStart;
                string updated = value;
                bool applied = input.RedoPressed
                    ? history.Redo(ref updated, ref caret, ref anchor)
                    : history.Undo(ref updated, ref caret, ref anchor);
                if (applied)
                {
                    value = updated;
                    ctx.CaretPos = Math.Clamp(caret, 0, value.Length);
                    ctx.SelectionStart = Math.Clamp(anchor, 0, value.Length);
                    ctx.InputGoalX = -1f;
                    ctx.InputCaretLine = -1;
                    ctx.CaretBlinkAt = ctx.Now;
                    historyApplied = true;
                }
            }

            if (!historyApplied && input.Preedit.IsEmpty)
            {
                if (input.SelectAllPressed || input.CtrlAPressed) TextEditing.SelectAll(ctx, value);

                // 光标不再纵移，上下键的落点要重新量
                if (input.LeftPressedKey || input.RightPressedKey || input.BackspacePressed
                    || input.DeletePressed || input.PastePressed || input.CutPressed
                    || input.SelectAllPressed || input.CtrlAPressed)
                {
                    ctx.InputGoalX = -1f;
                    ctx.InputCaretLine = -1;
                }

                if ((input.CopyPressed || input.CutPressed) && !password)
                {
                    if (input.CutPressed) TextEditing.CutSelection(ctx, ref value);
                    else TextEditing.CopySelection(ctx, value);
                }

                if (input.PastePressed)
                    value = TextEditing.Paste(ctx, value, singleLine);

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
                else if (!singleLine && input.EnterPressed)
                {
                    value = TextEditing.InsertAtCaret(ctx, value, "\n".AsSpan());
                    ctx.InputGoalX = -1f;
                    ctx.InputCaretLine = -1;
                }
            }

            if (!historyApplied && !input.TextInput.IsEmpty)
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
                else insert = NormalizeNewlines(ctx, insert);

                if (insert.Length > 0)
                {
                    value = TextEditing.InsertAtCaret(ctx, value, insert);
                    // 上屏后组字结束；否则同一帧里预览会把刚上屏的字再叠一遍
                    input.ClearPreedit();
                    ctx.InputGoalX = -1f;
                    ctx.InputCaretLine = -1;
                }
            }

            if (!historyApplied && !ReferenceEquals(beforeValue, value))
                TextEditing.History(ctx, wid).Record(beforeValue, beforeCaret, beforeAnchor);
        }

        // 组字文本先当成临时插入的正文排版：后面的字要让位，折行、光标都按它算
        bool composing = focused && !input.Preedit.IsEmpty;
        ReadOnlySpan<char> shown = value;
        int preeditStart = 0;
        int preeditLength = 0;
        int composingCaretIndex = 0;
        if (composing)
        {
            int from = ctx.CaretPos, to = from;
            if (TextEditing.HasSelection(ctx))
            {
                from = TextEditing.SelStart(ctx);
                to = TextEditing.SelEnd(ctx);
            }

            var preedit = input.Preedit;
            var buffer = ctx.RentText(value.Length - (to - from) + preedit.Length);
            value.AsSpan(0, from).CopyTo(buffer);
            preedit.CopyTo(buffer[from..]);
            value.AsSpan(to).CopyTo(buffer[(from + preedit.Length)..]);
            shown = buffer[..(from + preedit.Length + value.Length - to)];

            preeditStart = from;
            preeditLength = preedit.Length;

            int cursor = Math.Clamp(input.PreeditCursor, 0, preedit.Length);
            if (cursor > 0 && cursor < preedit.Length && char.IsLowSurrogate(preedit[cursor])
                && char.IsHighSurrogate(preedit[cursor - 1])) cursor--;
            composingCaretIndex = from + cursor;
            if (password)
            {
                int prefixCount = CodepointCount(shown[..preeditStart]);
                int suffixStart = preeditStart + preeditLength;
                int suffixCount = suffixStart < shown.Length ? CodepointCount(shown[suffixStart..]) : 0;
                int maskLen = prefixCount + preeditLength + suffixCount;
                var mask = ctx.RentText(maskLen);
                int pos = 0;
                for (int k = 0; k < prefixCount; k++) mask[pos++] = '•';
                shown.Slice(preeditStart, preeditLength).CopyTo(mask[pos..]);
                pos += preeditLength;
                for (int k = 0; k < suffixCount; k++) mask[pos++] = '•';
                shown = mask[..maskLen];
                preeditStart = prefixCount;
                composingCaretIndex = prefixCount + cursor;
            }
        }
        else if (password && shown.Length > 0)
        {
            int cpCount = CodepointCount(shown);
            var mask = ctx.RentText(cpCount);
            for (int k = 0; k < cpCount; k++) mask[k] = '•';
            shown = mask[..cpCount];
        }

        int lineCount = glyphs is null
            ? 0
            : LayoutLines(ctx, ref ui, glyphs, shown, singleLine, textArea.W, scale, styleScale, spacing, textStyle.Bold);

        float contentH = lineCount * lineStep;
        // 内容不满一屏时整块居中（字段样式的既有观感），超出后从顶部排并滚动
        float centerOffset = singleLine ? 0f : MathF.Max(0f, (r.H - contentH) * 0.5f);
        float blockTop = textArea.Y + centerOffset
            - (singleLine ? 0f : (focused ? ctx.InputScrollY : 0f));

        // 点哪儿落哪儿：先按视觉行取行，再在行内按字宽取列；组字期间坐标属于临时串，先不动光标
        if (enabled && glyphs is not null && lineCount > 0 && !composing)
        {
            if (st.Held && focused)
            {
                float mx = input.MouseX - textArea.X;
                float my = input.MouseY - blockTop;
                if (singleLine) mx += ctx.InputScrollX;

                int at = IndexAtPoint(glyphs, scale, spacing, shown, lineCount, singleLine,
                    mx, my, lineStep, out int line);
                if (password) at = ValueIndexAtMask(value, at);
                if (input.LeftPressed && !input.ShiftDown) ctx.SelectionStart = at;
                ctx.CaretPos = at;
                // 点在折行接缝上时按点中的那一行画，别跳到上一行末尾
                ctx.InputCaretLine = line;
                if (input.LeftPressed)
                {
                    ctx.CaretBlinkAt = ctx.Now;
                    ctx.InputGoalX = -1f;
                }
            }
            else if (st.DoubleClicked)
            {
                float mx = input.MouseX - textArea.X;
                float my = input.MouseY - blockTop;
                if (singleLine) mx += ctx.InputScrollX;

                int at = IndexAtPoint(glyphs, scale, spacing, shown, lineCount, singleLine,
                    mx, my, lineStep, out _);
                if (password) at = ValueIndexAtMask(value, at);
                TextEditing.SelectWordAt(ctx, value, at);
                ctx.CaretBlinkAt = ctx.Now;
                ctx.InputGoalX = -1f;
                ctx.InputCaretLine = -1;
            }
        }

        if (focused && glyphs is not null && lineCount > 0 && input.Preedit.IsEmpty)
        {
            int layoutCaret = password ? MaskIndex(value, ctx.CaretPos) : ctx.CaretPos;
            CaretAt(Lines, lineCount, layoutCaret, ctx.InputCaretLine, out int line, out int inLine);

            if (!singleLine && (input.UpPressedKey || input.DownPressedKey))
            {
                float goal = ctx.InputGoalX;
                if (goal < 0f)
                    goal = ui.MeasureText(shown.Slice(Lines[line].Start, inLine), styleScale, spacing, textStyle.Bold);

                int target = input.UpPressedKey ? line - 1 : line + 1;
                if ((uint)target < (uint)lineCount)
                {
                    var targetLine = Lines[target];
                    int targetMask = targetLine.Start + IndexAtX(glyphs, scale, spacing,
                        shown.Slice(targetLine.Start, targetLine.Length), goal);
                    ctx.CaretPos = password ? ValueIndexAtMask(value, targetMask) : targetMask;
                    if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                    ctx.InputCaretLine = target;
                }

                // 行长短不一时按第一次的横坐标落，不要一格一格往左挤
                ctx.InputGoalX = goal;
            }
            else if (input.HomePressed || input.EndPressed)
            {
                int targetMask = input.HomePressed
                    ? Lines[line].Start
                    : Lines[line].Start + Lines[line].Length;
                ctx.CaretPos = password ? ValueIndexAtMask(value, targetMask) : targetMask;
                if (!input.ShiftDown) ctx.SelectionStart = ctx.CaretPos;
                ctx.InputGoalX = -1f;
                ctx.InputCaretLine = line;
            }
        }

        if (focused && (input.AnyKeyPressed || !input.TextInput.IsEmpty))
            ctx.CaretBlinkAt = ctx.Now;

        int caretIndex = composing
            ? composingCaretIndex
            : password ? MaskIndex(value, ctx.CaretPos) : ctx.CaretPos;
        if (caretIndex < 0) caretIndex = 0;
        else if (caretIndex > shown.Length) caretIndex = shown.Length;

        float caretX = 0f;
        int caretLine = 0;
        if (glyphs is not null && lineCount > 0)
        {
            CaretAt(Lines, lineCount, caretIndex, composing ? -1 : ctx.InputCaretLine,
                out caretLine, out int caretInLine);
            caretX = ui.MeasureText(shown.Slice(Lines[caretLine].Start, caretInLine), styleScale, spacing, textStyle.Bold);

            if (focused)
            {
                // 光标始终留在可视区里，超出就滚动
                if (singleLine)
                {
                    float max = MathF.Max(0f, Lines[0].Width - textArea.W + 2f);
                    if (caretX - ctx.InputScrollX > textArea.W - 2f)
                        ctx.InputScrollX = caretX - (textArea.W - 2f);
                    else if (caretX < ctx.InputScrollX)
                        ctx.InputScrollX = caretX;
                    ctx.InputScrollX = Math.Clamp(ctx.InputScrollX, 0f, max);
                }
                else
                {
                    float max = MathF.Max(0f, contentH - r.H);
                    float top = centerOffset + caretLine * lineStep;
                    if (top < ctx.InputScrollY) ctx.InputScrollY = top;
                    else if (top + lineStep > ctx.InputScrollY + r.H)
                        ctx.InputScrollY = top + lineStep - r.H;
                    ctx.InputScrollY = Math.Clamp(ctx.InputScrollY, 0f, max);
                }
            }
        }

        var fieldBox = styleOverride ?? Interaction.ResolveAnimated(skin.Box, state, st.HoverT, st.PressT, 0f, focusT);
        ui.Surface(r, fieldBox, styleOverride is null ? SurfaceLevel.Sunken : SurfaceLevel.Base);

        float scrollX = focused && ctx.InputStateId == wid ? ctx.InputScrollX : 0f;
        float scrollY = focused && ctx.InputStateId == wid ? ctx.InputScrollY : 0f;
        float contentW = lineCount > 0 ? Lines[0].Width : 0f;

        float lineTop = singleLine
            ? textArea.Y + (r.H - lineStep) * 0.5f
            : textArea.Y + MathF.Max(0f, (r.H - contentH) * 0.5f) - scrollY;

        // 单行不换行：给一个足够宽的排版区，靠裁剪截掉超出的部分
        var drawArea = singleLine
            ? new Rect(textArea.X - scrollX, textArea.Y, MathF.Max(textArea.W, contentW + 2f), r.H)
            : new Rect(textArea.X, lineTop, textArea.W, MathF.Max(r.H, contentH));

        using (ui.Clip(textArea))
        {
            if (value.Length == 0 && !composing && placeholder.Length > 0)
            {
                var placeholderColor = Interaction.ResolveAnimated(skin.Placeholder, state, st.HoverT, st.PressT, 0f, focusT);
                if (singleLine)
                {
                    ui.Text(placeholder, textArea, textStyle with { Color = placeholderColor });
                }
                else
                {
                    float phTop = textArea.Y + (r.H - lineStep) * 0.5f;
                    ui.Text(placeholder, new Rect(textArea.X, phTop, textArea.W, lineStep),
                        textStyle with { Color = placeholderColor });
                }
            }
            else
            {
                if (focused && glyphs is not null && !composing)
                {
                    DrawSelection(ref ui, ctx, glyphs, value, shown, drawArea, lineCount, lineStep, lineTop,
                        styleScale, spacing, textStyle.Bold, password);
                }
                ui.Text(shown, drawArea, textStyle);
            }

            if (focused && glyphs is not null)
            {
                float caretY = lineTop + caretLine * lineStep;
                if (composing)
                {
                    DrawComposition(ref ui, ctx, glyphs, shown, drawArea, lineTop, lineStep,
                        styleScale, spacing, preeditStart, preeditLength, caretX, caretY, lineCount, textStyle.Bold);
                }
                else
                {
                    DrawCaret(ref ui, ctx, drawArea.X + caretX, caretY, lineStep);
                }
            }
        }

        if (focused && glyphs is not null)
        {
            input.TextInputArea = new Rect(drawArea.X + caretX, lineTop + caretLine * lineStep,
                2f, lineStep);
            input.TextInputCursor = Math.Clamp(caretIndex, 0, shown.Length);
        }

        if (focusRing && focused)
            Interaction.DrawFocusRing(ctx, ref ui, r, fieldBox.Radius, keyboardOnly: false);

        return st;
    }

    private static ReadOnlySpan<char> NormalizeNewlines(UiContext ctx, ReadOnlySpan<char> text)
    {
        if (text.IndexOf('\r') < 0) return text;

        var buffer = ctx.RentText(text.Length);
        int n = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') continue;
                buffer[n++] = '\n';
            }
            else buffer[n++] = c;
        }
        return buffer[..n];
    }

    // 换行结果必须和 ui.Text 完全一致：末尾换行补空行，光标才能落到新行
    private static int LayoutLines(UiContext ctx, ref Ui ui, GlyphTable glyphs, ReadOnlySpan<char> text,
        bool singleLine, float maxWidth, float scale, float styleScale, float spacing, bool bold)
    {
        if (singleLine)
        {
            Lines[0] = new TextLayout.Line
            {
                Start = 0,
                Length = text.Length,
                Width = ui.MeasureText(text, styleScale, spacing, bold),
            };
            return 1;
        }

        int count = ctx.TextCache.Wrap(glyphs, text, maxWidth, scale, spacing, Lines);
        if (count == 0)
        {
            Lines[0] = default;
            return 1;
        }

        if (text.Length > 0 && text[^1] == '\n' && count < Lines.Length)
            Lines[count++] = new TextLayout.Line { Start = text.Length, Length = 0, Width = 0f };

        return count;
    }

    private static int IndexAtPoint(GlyphTable glyphs, float scale, float spacing,
        ReadOnlySpan<char> text, int lineCount, bool singleLine, float x, float y, float lineStep,
        out int line)
    {
        if (singleLine)
        {
            line = 0;
            return IndexAtX(glyphs, scale, spacing, text, x);
        }

        line = (int)MathF.Floor(MathF.Max(0f, y) / MathF.Max(1f, lineStep));
        if (line >= lineCount) line = lineCount - 1;
        if (line < 0) line = 0;

        return Lines[line].Start + IndexAtX(glyphs, scale, spacing,
            text.Slice(Lines[line].Start, Lines[line].Length), x);
    }

    // 软换行的接缝处，同一个下标既是上一行末尾也是下一行开头；有 hint 时按 hint 那行画
    private static void CaretAt(ReadOnlySpan<TextLayout.Line> lines, int count, int caret, int hint,
        out int line, out int inLine)
    {
        line = -1;
        if ((uint)hint < (uint)count)
        {
            int start = lines[hint].Start;
            if (caret >= start && caret <= start + lines[hint].Length) line = hint;
        }

        if (line < 0)
        {
            line = count > 0 ? count - 1 : 0;
            for (int i = 0; i < count; i++)
            {
                if (caret <= lines[i].Start + lines[i].Length)
                {
                    line = i;
                    break;
                }
            }
        }

        if (count <= 0) { inLine = 0; return; }
        inLine = Math.Clamp(caret - lines[line].Start, 0, lines[line].Length);
    }

    private static int IndexAtX(GlyphTable glyphs, float scale, float spacing,
        ReadOnlySpan<char> text, float px)
    {
        if (px <= 0f) return 0;

        float acc = 0f;
        int prev = 0;
        for (int i = 0; i < text.Length;)
        {
            int start = i;
            int cp = NextCodepoint(text, i, out int step);
            var font = glyphs.ResolveFor(cp);
            float advance = font.ResolveAdvance(cp) * scale;
            if (start > 0) advance += spacing;
            if (prev != 0) advance += font.GetKern(prev, cp) * scale;
            if (acc + advance * 0.5f >= px) return start;
            acc += advance;
            prev = cp;
            i += step;
        }
        return text.Length;
    }

    private static int CodepointCount(ReadOnlySpan<char> text)
    {
        int count = 0;
        for (int i = 0; i < text.Length;)
        {
            NextCodepoint(text, i, out int step);
            i += step;
            count++;
        }
        return count;
    }

    private static int MaskIndex(string value, int valueIndex)
    {
        if (valueIndex <= 0 || value.Length == 0) return 0;
        if (valueIndex >= value.Length) return CodepointCount(value.AsSpan());
        int count = 0;
        int i = 0;
        var span = value.AsSpan();
        while (i < valueIndex && i < span.Length)
        {
            NextCodepoint(span, i, out int step);
            i += step;
            count++;
        }
        return count;
    }

    private static int ValueIndexAtMask(string value, int maskIndex)
    {
        if (maskIndex <= 0) return 0;
        int count = 0;
        int i = 0;
        var span = value.AsSpan();
        while (i < span.Length && count < maskIndex)
        {
            NextCodepoint(span, i, out int step);
            i += step;
            count++;
        }
        return i;
    }

    private static int NextCodepoint(ReadOnlySpan<char> text, int index, out int step)
    {
        char c = text[index];
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            step = 2;
            return char.ConvertToUtf32(c, text[index + 1]);
        }
        step = 1;
        return c;
    }

    private static void DrawSelection(ref Ui ui, UiContext ctx, GlyphTable glyphs,
        string value, ReadOnlySpan<char> text, in Rect area, int lineCount, float lineStep, float lineTop,
        float styleScale, float spacing, bool bold, bool password)
    {
        if (!TextEditing.HasSelection(ctx)) return;

        int a = TextEditing.SelStart(ctx), b = TextEditing.SelEnd(ctx);
        if (password)
        {
            a = MaskIndex(value, a);
            b = MaskIndex(value, b);
        }
        if (a >= b) return;

        var color = ctx.Styles.Field().Selection.Normal;
        for (int i = 0; i < lineCount; i++)
        {
            var line = Lines[i];
            int start = line.Start, end = line.Start + line.Length;
            int segA = Math.Max(a, start), segB = Math.Min(b, end);
            if (segA >= segB) continue;

            float x0 = area.X + ui.MeasureText(text.Slice(start, segA - start), styleScale, spacing, bold);
            float x1 = area.X + ui.MeasureText(text.Slice(start, segB - start), styleScale, spacing, bold);
            ui.Fill(new Rect(x0, lineTop + i * lineStep, x1 - x0, lineStep), color);
        }
    }

    // 组字文本按普通文字排好了，这里只补下划线和实心组字光标；跨行时逐行画
    private static void DrawComposition(ref Ui ui, UiContext ctx, GlyphTable glyphs,
        ReadOnlySpan<char> text, in Rect area, float lineTop, float lineStep,
        float styleScale, float spacing, int start, int length, float caretX, float caretY, int lineCount, bool bold)
    {
        var color = ctx.Styles.Field().Caret.Normal;
        int end = start + length;

        for (int i = 0; i < lineCount; i++)
        {
            var line = Lines[i];
            int lineEnd = line.Start + line.Length;
            int a = Math.Max(start, line.Start), b = Math.Min(end, lineEnd);
            if (a >= b) continue;

            float x0 = area.X + ui.MeasureText(text.Slice(line.Start, a - line.Start), styleScale, spacing, bold);
            float x1 = area.X + ui.MeasureText(text.Slice(line.Start, b - line.Start), styleScale, spacing, bold);
            ui.Hairline(x0, lineTop + i * lineStep + lineStep - 2f, x1 - x0, false, color);
        }

        ui.Hairline(area.X + caretX, caretY, lineStep, true, color);
    }

    private static void DrawCaret(ref Ui ui, UiContext ctx, float x, float y, float lineStep)
    {
        var caretColor = ctx.Styles.Field().Caret.Normal;
        bool on = ((ctx.Now - ctx.CaretBlinkAt) % 1.06) < 0.53;
        if (on)
        {
            ui.Hairline(x, y, lineStep, true, caretColor,
                thickness: ctx.Theme.Metrics.CaretWidth);
        }

        double phase = (ctx.Now - ctx.CaretBlinkAt) % 1.06;
        ctx.RequestWake(ctx.Now + (phase < 0.53 ? 0.53 - phase : 1.06 - phase));
    }
}
