using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public readonly struct TextEditSnapshot
{
    public TextEditSnapshot(string text, int caret, int anchor)
    {
        Text = text;
        Caret = caret;
        Anchor = anchor;
    }

    public string Text { get; }
    public int Caret { get; }
    public int Anchor { get; }
}

public sealed class TextEditHistory
{
    private const int Capacity = 64;
    private readonly TextEditSnapshot[] _undo = new TextEditSnapshot[Capacity];
    private readonly TextEditSnapshot[] _redo = new TextEditSnapshot[Capacity];
    private int _undoCount;
    private int _redoCount;

    public bool CanUndo => _undoCount > 0;
    public bool CanRedo => _redoCount > 0;
    public int UndoDepth => _undoCount;
    public int RedoDepth => _redoCount;

    public void Reset()
    {
        _undoCount = 0;
        _redoCount = 0;
    }

    public void Record(string text, int caret, int anchor)
    {
        if (_undoCount == Capacity)
        {
            Array.Copy(_undo, 1, _undo, 0, Capacity - 1);
            _undoCount--;
        }
        _undo[_undoCount++] = new TextEditSnapshot(text, caret, anchor);
        _redoCount = 0;
    }

    public bool Undo(ref string value, ref int caret, ref int anchor)
    {
        if (_undoCount == 0) return false;
        var previous = _undo[--_undoCount];
        PushRedo(value, caret, anchor);
        value = previous.Text;
        caret = previous.Caret;
        anchor = previous.Anchor;
        return true;
    }

    public bool Redo(ref string value, ref int caret, ref int anchor)
    {
        if (_redoCount == 0) return false;
        var next = _redo[--_redoCount];
        PushUndo(value, caret, anchor);
        value = next.Text;
        caret = next.Caret;
        anchor = next.Anchor;
        return true;
    }

    private void PushUndo(string text, int caret, int anchor)
    {
        if (_undoCount == Capacity)
        {
            Array.Copy(_undo, 1, _undo, 0, Capacity - 1);
            _undoCount--;
        }
        _undo[_undoCount++] = new TextEditSnapshot(text, caret, anchor);
    }

    private void PushRedo(string text, int caret, int anchor)
    {
        if (_redoCount == Capacity)
        {
            Array.Copy(_redo, 1, _redo, 0, Capacity - 1);
            _redoCount--;
        }
        _redo[_redoCount++] = new TextEditSnapshot(text, caret, anchor);
    }
}

public static class TextEditing
{
    public static int SelStart(UiContext ctx) => Math.Min(ctx.CaretPos, ctx.SelectionStart);
    public static int SelEnd(UiContext ctx) => Math.Max(ctx.CaretPos, ctx.SelectionStart);
    public static bool HasSelection(UiContext ctx) => ctx.CaretPos != ctx.SelectionStart;

    public static TextEditHistory History(UiContext ctx, int id)
    {
        if (!ctx.TextHistories.TryGetValue(id, out var history))
        {
            history = new TextEditHistory();
            ctx.TextHistories[id] = history;
        }
        return history;
    }

    public static bool CopyToClipboard(UiContext ctx, ReadOnlySpan<char> text)
    {
        if (ctx.Platform is null || text.IsEmpty) return false;
        ctx.Platform.SetClipboardText(text.ToString());
        return true;
    }

    public static bool CopySelection(UiContext ctx, ReadOnlySpan<char> text)
    {
        if (!HasSelection(ctx)) return false;
        int a = SelStart(ctx), b = SelEnd(ctx);
        if (b > text.Length) b = text.Length;
        if (a >= b) return false;
        return CopyToClipboard(ctx, text[a..b]);
    }

    public static bool CutSelection(UiContext ctx, ref string value)
    {
        if (!CopySelection(ctx, value)) return false;
        value = DeleteSelection(ctx, value);
        return true;
    }

    public static string Paste(UiContext ctx, string value, bool singleLine = false)
    {
        if (ctx.Platform is null || !ctx.Platform.TryGetClipboardText(out string clip) || clip.Length == 0)
            return value;

        if (singleLine)
        {
            var buffer = ctx.RentText(clip.Length);
            int n = 0;
            for (int i = 0; i < clip.Length; i++)
            {
                char c = clip[i];
                if (c == '\r')
                {
                    if (i + 1 < clip.Length && clip[i + 1] == '\n') i++;
                    c = ' ';
                }
                else if (c == '\n') c = ' ';
                buffer[n++] = c;
            }
            return InsertAtCaret(ctx, value, buffer[..n]);
        }

        if (clip.IndexOf('\r') < 0) return InsertAtCaret(ctx, value, clip.AsSpan());
        var normalized = ctx.RentText(clip.Length);
        int len = 0;
        for (int i = 0; i < clip.Length; i++)
        {
            char c = clip[i];
            if (c == '\r')
            {
                if (i + 1 < clip.Length && clip[i + 1] == '\n') continue;
                c = '\n';
            }
            normalized[len++] = c;
        }
        return InsertAtCaret(ctx, value, normalized[..len]);
    }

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
