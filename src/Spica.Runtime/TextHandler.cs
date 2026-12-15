using System;
using System.Runtime.CompilerServices;

namespace Spica.Runtime;

// 没有预留空间就租一段并拷贝，否则长文本会悄悄丢字
[InterpolatedStringHandler]
public ref struct TextHandler
{
    // 超过这个量级只能是自定义类型，不让文本区无限增长
    private const int MaxGrow = 4096;

    private readonly UiContext _ctx;
    private Span<char> _buffer;
    private int _written;

    public TextHandler(int literalLength, int formattedCount, scoped ref Ui ui, out bool ok)
    {
        _ctx = ui.Context;
        _buffer = _ctx.RentText(literalLength + formattedCount * 12 + 8);
        _written = 0;
        ok = _buffer.Length > 0;
    }

    public readonly ReadOnlySpan<char> Text => _buffer[.._written];

    public void AppendLiteral(string s) => Append(s.AsSpan());

    public void AppendFormatted(ReadOnlySpan<char> v) => Append(v);

    public void AppendFormatted(string? v)
    {
        if (!string.IsNullOrEmpty(v)) Append(v.AsSpan());
    }

    public void AppendFormatted(int v) => AppendSpanFormattable(v);

    public void AppendFormatted(long v) => AppendSpanFormattable(v);

    public void AppendFormatted(float v) => AppendSpanFormattable(v, "0.##");

    public void AppendFormatted(double v) => AppendSpanFormattable(v, "0.##");

    public void AppendFormatted<T>(T v) where T : ISpanFormattable => AppendSpanFormattable(v);

    public void AppendFormatted<T>(T v, string? format) where T : ISpanFormattable
        => AppendSpanFormattable(v, format);

    public void AppendFormatted<T>(T v, int alignment) where T : ISpanFormattable
        => AppendAligned(v, alignment, null);

    public void AppendFormatted<T>(T v, int alignment, string? format) where T : ISpanFormattable
        => AppendAligned(v, alignment, format);

    public void AppendFormatted(string? v, int alignment) => AppendAligned(v.AsSpan(), alignment);

    public void AppendFormatted(ReadOnlySpan<char> v, int alignment) => AppendAligned(v, alignment);

    private void Append(ReadOnlySpan<char> s)
    {
        if (s.IsEmpty) return;
        Ensure(s.Length);
        s.CopyTo(_buffer[_written..]);
        _written += s.Length;
    }

    private void AppendSpanFormattable<T>(T v, string? format = null) where T : ISpanFormattable
    {
        if (v.TryFormat(_buffer[_written..], out int written, format, null))
        {
            _written += written;
            return;
        }
        // 翻倍扩容重试，扩到上限仍失败就停手
        for (int extra = 64; extra <= MaxGrow; extra *= 2)
        {
            if (!Ensure(extra)) return;
            if (v.TryFormat(_buffer[_written..], out written, format, null))
            {
                _written += written;
                return;
            }
        }
    }

    private void AppendAligned<T>(T v, int alignment, string? format) where T : ISpanFormattable
    {
        int start = _written;
        AppendSpanFormattable(v, format);
        Pad(start, alignment);
    }

    private void AppendAligned(ReadOnlySpan<char> v, int alignment)
    {
        int start = _written;
        Append(v);
        Pad(start, alignment);
    }

    private void Pad(int start, int alignment)
    {
        int pad = Math.Abs(alignment) - (_written - start);
        if (pad <= 0) return;
        Ensure(pad);
        var span = _buffer;
        int length = _written - start;
        if (alignment > 0)
        {
            span.Slice(start, length).CopyTo(span.Slice(start + pad, length));
            span.Slice(start, pad).Fill(' ');
        }
        else span.Slice(_written, pad).Fill(' ');
        _written += pad;
    }

    // 文本区只涨不回收扩容浪费旧段，但保证不丢字
    private bool Ensure(int extra)
    {
        if (_written + extra <= _buffer.Length) return true;
        int size = Math.Max(_written + extra, _buffer.Length * 2);
        var next = _ctx.RentText(size);
        if (next.Length < _written + extra) return false;
        _buffer[.._written].CopyTo(next);
        _buffer = next;
        return true;
    }
}

// 可分段拼接的帧内文本缓冲：给自定义控件和条件文案用，避免落到 string
public ref struct TextBuffer
{
    private readonly UiContext _ctx;
    private Span<char> _buffer;
    private int _length;

    public TextBuffer(UiContext ctx, int capacity = 64)
    {
        _ctx = ctx;
        _buffer = ctx.RentText(Math.Max(0, capacity));
        _length = 0;
    }

    public readonly int Length => _length;

    public readonly ReadOnlySpan<char> Text => _buffer[.._length];

    public void Clear() => _length = 0;

    public void Append(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return;
        if (!Ensure(value.Length)) return;
        value.CopyTo(_buffer[_length..]);
        _length += value.Length;
    }

    public void Append(string? value)
    {
        if (!string.IsNullOrEmpty(value)) Append(value.AsSpan());
    }

    public void Append(char value)
    {
        if (!Ensure(1)) return;
        _buffer[_length++] = value;
    }

    public void Append(int value) => AppendFormatted(value);

    public void Append(long value) => AppendFormatted(value);

    public void Append(float value) => AppendFormatted(value, "0.##");

    public void Append(double value) => AppendFormatted(value, "0.##");

    public void AppendFormatted<T>(T value, string? format = null) where T : System.ISpanFormattable
    {
        if (value.TryFormat(_buffer[_length..], out int written, format, null))
        {
            _length += written;
            return;
        }
        for (int extra = 64; extra <= 4096; extra *= 2)
        {
            if (!Ensure(extra)) return;
            if (value.TryFormat(_buffer[_length..], out written, format, null))
            {
                _length += written;
                return;
            }
        }
    }

    private bool Ensure(int extra)
    {
        if (_length + extra <= _buffer.Length) return true;
        int size = Math.Max(_length + extra, _buffer.Length * 2);
        var next = _ctx.RentText(size);
        if (next.Length < _length + extra) return false;
        _buffer[.._length].CopyTo(next);
        _buffer = next;
        return true;
    }
}
