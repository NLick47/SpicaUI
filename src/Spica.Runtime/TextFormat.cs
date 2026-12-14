using System;

namespace Spica.Runtime;

public static class TextFormat
{
    public static ReadOnlySpan<char> Time(UiContext ctx, float seconds)
    {
        int total = seconds > 0f ? (int)MathF.Min(seconds, 359999f) : 0;
        int hours = total / 3600;
        int minutes = total / 60 % 60;
        Span<char> buffer = ctx.RentText(hours > 0 ? 12 : 5);
        int n = 0;
        if (hours > 0)
        {
            WriteLong(buffer, ref n, hours);
            buffer[n++] = ':';
            WriteTwo(buffer, ref n, minutes);
        }
        else WriteLong(buffer, ref n, minutes);
        buffer[n++] = ':';
        WriteTwo(buffer, ref n, total % 60);
        return buffer[..n];
    }

    public static ReadOnlySpan<char> Number(UiContext ctx, long value)
    {
        Span<char> buffer = ctx.RentText(20);
        value.TryFormat(buffer, out int n);
        return buffer[..n];
    }

    public static ReadOnlySpan<char> Number(UiContext ctx, double value, string? format = null)
    {
        Span<char> buffer = ctx.RentText(40);
        if (!value.TryFormat(buffer, out int n, format))
        {
            buffer = ctx.RentText(128);
            if (!value.TryFormat(buffer, out n, format)) return default;
        }
        return buffer[..n];
    }

    public static ReadOnlySpan<char> Percent(UiContext ctx, float value01)
    {
        int value = (int)MathF.Round(Math.Clamp(value01, 0f, 1f) * 100f);
        Span<char> buffer = ctx.RentText(8);
        int n = 0;
        WriteLong(buffer, ref n, value);
        buffer[n++] = '%';
        return buffer[..n];
    }

    public static ReadOnlySpan<char> Index(UiContext ctx, int index)
    {
        Span<char> buffer = ctx.RentText(12);
        int n = 0;
        WriteLong(buffer, ref n, (long)index + 1);
        return buffer[..n];
    }

    private static void WriteLong(Span<char> buffer, ref int n, long value)
    {
        if (value.TryFormat(buffer[n..], out int written)) n += written;
    }

    private static void WriteTwo(Span<char> buffer, ref int n, int value)
    {
        buffer[n++] = (char)('0' + value / 10 % 10);
        buffer[n++] = (char)('0' + value % 10);
    }
}
