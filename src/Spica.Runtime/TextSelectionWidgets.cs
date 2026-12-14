using System;
using System.Text;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class TextSelectionWidgets
{
    extension(ref Ui ui)
    {
        public void HandleTextSelection()
        {
            var ctx = ui.Context;
            var input = ctx.Input;
            var sel = ctx.TextSel;
            var runs = ctx.TextRuns;

            if (runs.Count == 0) return;

            bool pressedOnText = input.LeftPressed &&
                runs.HitTest(input.MouseX, input.MouseY, out _, out _);

            if (pressedOnText)
            {
                if (ctx.FocusedId != 0 && ctx.HotId == ctx.FocusedId) { }
                else
                {
                    runs.HitTest(input.MouseX, input.MouseY, out int run, out int ch);
                    sel.Begin(run, ch);
                    ctx.TextDragging = true;
                    ctx.TextDragRun = run;
                    Interaction.SetCursor(ctx, CursorShape.IBeam);
                }
            }

            if (ctx.TextDragging && input.LeftDown)
            {
                if (runs.HitTest(input.MouseX, input.MouseY, out int run, out int ch))
                {
                    sel.Extend(run, ch);
                }
            }

            if (input.LeftReleased) ctx.TextDragging = false;

            if (input.CopyPressed && sel.Active && ctx.Platform is not null)
            {
                string picked = ExtractSelected(runs, sel);
                if (picked.Length > 0) ctx.Platform.SetClipboardText(picked);
            }

            if (input.LeftPressed && !pressedOnText) sel.Clear();
        }
    }

    private static string ExtractSelected(TextLayer runs, TextSelectionState sel)
    {
        if (!sel.Active) return string.Empty;

        int a = sel.AnchorRun, b = sel.FocusRun;
        int ac = sel.AnchorChar, bc = sel.FocusChar;
        if (a > b || (a == b && ac > bc))
        {
            (a, b) = (b, a);
            (ac, bc) = (bc, ac);
        }

        var sb = new StringBuilder();
        for (int i = a; i <= b && i < runs.Count; i++)
        {
            ref readonly var run = ref runs.Runs[i];
            int start = i == a ? ac : 0;
            int end = i == b ? bc : run.Length;

            start = Math.Clamp(start, 0, run.Length);
            end = Math.Clamp(end, start, run.Length);
            if (end > start)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(run.Text, start, end - start);
            }
        }
        return sb.ToString();
    }
}
