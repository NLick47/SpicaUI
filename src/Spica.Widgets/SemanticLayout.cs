using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public readonly struct HeaderStyle
{
    public readonly float Height;

    public readonly float Band;

    public readonly float Gap;

    public readonly float Pad;

    public HeaderStyle(float height, float band, float gap, float pad)
    {
        Height = height;
        Band = band;
        Gap = gap;
        Pad = pad;
    }
}

public readonly struct PillStyle
{
    public readonly TextStyle Text;
    public readonly BoxStyle Box;

    public readonly float Height;

    public readonly float PadX;

    public PillStyle(in TextStyle text, in BoxStyle box, float height, float padX)
    {
        Text = text;
        Box = box;
        Height = height;
        PadX = padX;
    }
}

public static class SemanticLayout
{
    extension(ref Ui ui)
    {
        public LayoutScope Header(in HeaderStyle style)
        {
            var ctx = ui.Context;
            if (ctx.LayoutDepth == 0)
                return ui.Row(new Rect(0f, 0f, ctx.ViewportW, style.Band), style.Gap, advanceParent: false);

            Rect line = ctx.Allocate(-1f, style.Height, stretchWidth: true);
            var band = new Rect(line.X + style.Pad, line.Y, line.W - style.Pad * 2f, style.Band);
            return ui.Row(band, style.Gap, advanceParent: false);
        }

        public Rect Title(string text, in TextStyle style) => ui.Title(text.AsSpan(), style);

        public Rect Title([InterpolatedStringHandlerArgument("ui")] TextHandler h, in TextStyle style)
            => ui.Title(h.Text, style);

        public Rect Title(ReadOnlySpan<char> label, in TextStyle style)
        {
            Rect slot = ui.Context.Allocate(
                ui.MeasureText(label, style.Scale, style.LetterSpacing, style.Bold), Band(ref ui).H);
            ui.Text(label, slot, style);
            return slot;
        }

        public Rect Pill(string label, in PillStyle style) => ui.Pill(label.AsSpan(), style);

        public Rect Pill([InterpolatedStringHandlerArgument("ui")] TextHandler h, in PillStyle style)
            => ui.Pill(h.Text, style);

        public Rect Pill(ReadOnlySpan<char> label, in PillStyle style)
        {
            float w = ui.MeasureText(label, style.Text.Scale, style.Text.LetterSpacing, false)
                + style.PadX * 2f;
            Rect slot = ui.Context.Allocate(w, Band(ref ui).H);
            var r = new Rect(slot.X, slot.CenterY - style.Height * 0.5f, w, style.Height);
            ui.Box(r, style.Box);
            ui.Text(label, r, style.Text);
            return r;
        }

        public Rect Trailing(float width, float height)
        {
            Rect band = Band(ref ui);
            return new Rect(band.Right - width, band.CenterY - height * 0.5f, width, height);
        }
    }

    // 内容带高度，Header 里是 style.Band
    private static Rect Band(ref Ui ui)
    {
        var ctx = ui.Context;
        return ctx.LayoutDepth > 0
            ? ctx.LayoutStack[ctx.LayoutDepth - 1].Content
            : new Rect(0f, 0f, ctx.ViewportW, 0f);
    }
}
