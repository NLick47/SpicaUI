using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class TextEditing
{
    public static int SelStart(UiContext ctx) => Math.Min(ctx.CaretPos, ctx.SelectionStart);
    public static int SelEnd(UiContext ctx) => Math.Max(ctx.CaretPos, ctx.SelectionStart);
    public static bool HasSelection(UiContext ctx) => ctx.CaretPos != ctx.SelectionStart;

    public static void SelectAll(UiContext ctx, string text)
    {
        ctx.SelectionStart = 0;
        ctx.CaretPos = text.Length;
    }

    public static void ClearSelection(UiContext ctx) => ctx.SelectionStart = ctx.CaretPos;

    public static string DeleteSelection(UiContext ctx, string text)
    {
        if (!HasSelection(ctx)) return text;
        int a = SelStart(ctx), b = SelEnd(ctx);
        var result = string.Concat(text.AsSpan(0, a), text.AsSpan(b));
        ctx.CaretPos = a;
        ctx.SelectionStart = a;
        return result;
    }

    public static string InsertAtCaret(UiContext ctx, string text, ReadOnlySpan<char> insert)
    {
        text = DeleteSelection(ctx, text);
        int at = ctx.CaretPos;
        var result = string.Concat(text.AsSpan(0, at), insert, text.AsSpan(at));
        ctx.CaretPos = at + insert.Length;
        ctx.SelectionStart = ctx.CaretPos;
        return result;
    }

    public static void SelectWordAt(UiContext ctx, string text, int index)
    {
        if (text.Length == 0) return;
        if (index < 0) index = 0;
        if (index > text.Length) index = text.Length;

        int a = index, b = index;
        while (a > 0 && !IsWordBreak(text[a - 1])) a--;
        while (b < text.Length && !IsWordBreak(text[b])) b++;

        if (a == b) { ctx.CaretPos = index; ctx.SelectionStart = index; return; }
        ctx.SelectionStart = a;
        ctx.CaretPos = b;
    }

    private static bool IsWordBreak(char c)
        => char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c);

    public static int IndexAtX(GlyphTable? glyphs, ReadOnlySpan<char> text, float px)
    {
        if (glyphs is null || px <= 0f) return 0;
        float acc = 0f;
        int i = 0;
        while (i < text.Length)
        {
            int start = i;
            int cp = TextLayout.NextCodepoint(text, i, out int step);
            float adv = glyphs.ResolveAdvance(cp);
            if (acc + adv * 0.5f >= px) return start;
            acc += adv;
            i += step;
        }
        return text.Length;
    }

    public static void LineCol(ReadOnlySpan<char> text, int caret, out int line, out int col)
    {
        line = 0; col = 0;
        int limit = Math.Min(caret, text.Length);
        for (int i = 0; i < limit; i++)
        {
            if (text[i] == '\n') { line++; col = 0; }
            else col++;
        }
    }

    public static int LineStart(ReadOnlySpan<char> text, int caret)
    {
        int i = Math.Min(caret, text.Length) - 1;
        while (i >= 0 && text[i] != '\n') i--;
        return i + 1;
    }

    public static int LineEnd(ReadOnlySpan<char> text, int caret)
    {
        int i = Math.Min(caret, text.Length);
        while (i < text.Length && text[i] != '\n') i++;
        return i;
    }
}
