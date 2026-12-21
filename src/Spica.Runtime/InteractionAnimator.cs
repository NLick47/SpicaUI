using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public ref struct ThemeScope
{
    private readonly UiContext _ctx;
    private readonly Theme _saved;

    public ThemeScope(UiContext ctx, Theme theme)
    {
        _ctx = ctx;
        _saved = ctx.Theme;
        ctx.Theme = theme;
    }

    public readonly void Dispose() => _ctx.Theme = _saved;
}

// 动态 id 会让动画表无限增长
public sealed class InteractionAnimator
{
    private struct Entry
    {
        public int Key;
        public byte State;
        public float Hover;
        public float Press;
        public double LastUsed;
    }

    private const byte SlotEmpty = 0;
    private const byte SlotUsed = 1;
    private const byte SlotTombstone = 2;

    private Entry[] _entries;
    private int _count;
    private int _tombstones;

    public InteractionAnimator(int capacity = 512)
    {
        int size = 1;
        while (size < Math.Max(4, capacity)) size <<= 1;
        _entries = new Entry[size];
    }

    public int Count => _count;
    public int Capacity => _entries.Length;

    private int FindSlot(int key)
    {
        int mask = _entries.Length - 1;
        uint h = (uint)key * 2654435761u;
        int i = (int)(h & (uint)mask);
        int tombstone = -1;
        for (int probe = 0; probe < _entries.Length; probe++)
        {
            int idx = (i + probe) & mask;
            ref readonly var e = ref _entries[idx];
            if (e.State == SlotEmpty) return tombstone >= 0 ? tombstone : idx;
            if (e.State == SlotTombstone) { if (tombstone < 0) tombstone = idx; continue; }
            if (e.Key == key) return idx;
        }
        return tombstone;
    }

    public void Advance(UiContext ctx, int key, bool hovered, bool pressed, float dt, in Motion motion)
        => Advance(ctx, key, hovered, pressed, dt, in motion, out _, out _);

    private int InsertSlot(int key)
    {
        int slot = FindSlot(key);
        if (slot < 0)
        {
            Rehash(_entries.Length * 2);
            return FindSlot(key);
        }
        if (_entries[slot].State == SlotUsed && _entries[slot].Key == key) return slot;
        if (_count * 2 >= _entries.Length)
        {
            Rehash(_entries.Length * 2);
            return FindSlot(key);
        }
        if (_tombstones > 0 && _count + _tombstones >= _entries.Length * 3 / 4)
        {
            Rehash(_entries.Length);
            return FindSlot(key);
        }
        return slot;
    }

    internal void Advance(UiContext ctx, int key, bool hovered, bool pressed, float dt, in Motion motion,
        out float hover, out float press)
    {
        hover = 0f;
        press = 0f;
        if (ctx.MeasureOnly) return;

        int slot = InsertSlot(key);
        if (slot < 0) return;

        ref var e = ref _entries[slot];
        e.LastUsed = ctx.Now;
        if (e.State != SlotUsed)
        {
            if (e.State == SlotTombstone) _tombstones--;
            e.Key = key;
            e.State = SlotUsed;
            e.Hover = hovered ? 1f : 0f;
            e.Press = pressed ? 1f : 0f;
            _count++;
            hover = e.Hover;
            press = e.Press;
            return;
        }

        float hoverHalf = (float)motion.HoverSeconds * 0.5f;
        float pressHalf = (float)motion.PressSeconds * 0.5f;

        e.Hover = Ease.Exp(e.Hover, hovered ? 1f : 0f, dt, hoverHalf);
        e.Press = Ease.Exp(e.Press, pressed ? 1f : 0f, dt, pressHalf);
        hover = e.Hover;
        press = e.Press;

        if (MathF.Abs(e.Hover - (hovered ? 1f : 0f)) > 0.001f ||
            MathF.Abs(e.Press - (pressed ? 1f : 0f)) > 0.001f)
        {
            ctx.RequestWake(ctx.Now + 1.0 / 120.0);
        }
    }

    public void Get(int key, out float hover, out float press)
    {
        int slot = FindSlot(key);
        if (slot < 0 || _entries[slot].State != SlotUsed || _entries[slot].Key != key) { hover = 0f; press = 0f; return; }
        hover = _entries[slot].Hover;
        press = _entries[slot].Press;
    }

    public int SweepExpired(double now, double seconds = 10.0)
    {
        if (seconds <= 0 || _count == 0) return 0;
        int removed = 0;
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var e = ref _entries[i];
            if (e.State != SlotUsed) continue;
            if (now - e.LastUsed <= seconds) continue;
            e.State = SlotTombstone;
            e.Hover = 0f;
            e.Press = 0f;
            removed++;
        }
        _count -= removed;
        _tombstones += removed;
        if (_count < 0) _count = 0;
        return removed;
    }

    private void Rehash(int size)
    {
        var old = _entries;
        _entries = new Entry[size];
        _count = 0;
        _tombstones = 0;
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i].State != SlotUsed) continue;
            int slot = FindSlot(old[i].Key);
            if (slot < 0) continue;
            _entries[slot] = old[i];
            _count++;
        }
    }
}
