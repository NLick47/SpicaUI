using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public enum OverlayKind
{
    Tooltip,
    Popup,
    Modal,
    Toast,
    Menu,
}

// 浮层必须晚于页面绘制，否则会被后续控件遮住
public struct OverlayItem
{
    public OverlayKind Kind;
    public Rect Anchor;
    public Rect Bounds;
    public int Key;
    public float Progress;
    public int Int0;
    public int Int1;

    public System.ReadOnlyMemory<MenuEntry> Entries;
    public System.ReadOnlyMemory<string> Options;
    public System.ReadOnlyMemory<char> Text;
    public int Selected;
    public int Depth;
    public Variant Variant;
}

public sealed class OverlayQueue
{
    private OverlayItem[] _items = new OverlayItem[64];
    private int _count;
    private OverlayItem _scratch;

    public bool MeasureOnly { get; set; }

    public int Count => _count;
    public int Capacity => _items.Length;

    public void Clear()
    {
        if (_count > 0) Array.Clear(_items, 0, _count);
        _count = 0;
    }

    public ref OverlayItem Push()
    {
        if (MeasureOnly)
        {
            _scratch = default;
            return ref _scratch;
        }

        if (_count >= _items.Length) Array.Resize(ref _items, _items.Length * 2);
        ref var item = ref _items[_count++];
        item = default;
        return ref item;
    }

    public ReadOnlySpan<OverlayItem> Items => _items.AsSpan(0, _count);
}
