using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public struct Toast
{
    public string? Message;
    public char[]? Buffer;
    public int Length;
    public double ShownAt;
    public Color Color;
    public bool IsActive;
}

public sealed class ToastQueue
{
    private readonly Toast[] _items = new Toast[8];
    private readonly char[]?[] _buffers = new char[]?[8];

    public void Show(string message, double now, in Color color)
    {
        int slot = Take();
        _items[slot] = new Toast { Message = message, ShownAt = now, Color = color, IsActive = true };
    }

    // 帧内文本活不过这一帧，拷进槽位自己的缓冲
    public void Show(ReadOnlySpan<char> message, double now, in Color color)
    {
        int slot = Take();
        char[]? buffer = _buffers[slot];
        if (buffer is null || buffer.Length < message.Length)
        {
            buffer = new char[Math.Max(32, message.Length * 2)];
            _buffers[slot] = buffer;
        }
        message.CopyTo(buffer);
        _items[slot] = new Toast
        {
            Buffer = buffer,
            Length = message.Length,
            ShownAt = now,
            Color = color,
            IsActive = true,
        };
    }

    public void Advance(double now, double lifetime)
    {
        for (int i = 0; i < _items.Length; i++)
        {
            if (!_items[i].IsActive || now - _items[i].ShownAt <= lifetime) continue;
            _items[i].IsActive = false;
            _items[i].Message = null;
        }
    }

    public ReadOnlySpan<Toast> Items => _items;

    public static ReadOnlySpan<char> TextOf(in Toast toast)
        => toast.Message is not null ? toast.Message.AsSpan()
            : toast.Buffer is null ? default : toast.Buffer.AsSpan(0, toast.Length);

    private int Take()
    {
        for (int i = 0; i < _items.Length; i++)
        {
            if (!_items[i].IsActive) return i;
        }
        int oldest = 0;
        for (int i = 1; i < _items.Length; i++)
            if (_items[i].ShownAt < _items[oldest].ShownAt) oldest = i;
        return oldest;
    }
}
