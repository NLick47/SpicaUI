using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class NumberWidgets
{
    extension(ref Ui ui)
    {
        public void TextTime(float seconds, in Rect r, TextStyle style = default)
            => ui.Text(TextFormat.Time(ui.Context, seconds), r, style);

        public void TextNumber(long value, in Rect r, TextStyle style = default)
            => ui.Text(TextFormat.Number(ui.Context, value), r, style);

        public void TextNumber(double value, in Rect r, TextStyle style = default, string? format = null)
            => ui.Text(TextFormat.Number(ui.Context, value, format), r, style);

        public void TextPercent(float value01, in Rect r, TextStyle style = default)
            => ui.Text(TextFormat.Percent(ui.Context, value01), r, style);

        public void TextIndex(int index, in Rect r, TextStyle style = default)
            => ui.Text(TextFormat.Index(ui.Context, index), r, style);
    }
}
