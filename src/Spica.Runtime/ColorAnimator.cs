using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class ColorAnimator
{
    private struct Entry
    {
        public int Key;
        public byte State;
        public float R, G, B, A;
        public float TR, TG, TB, TA;
        public double LastUsed;
    }

    private const byte SlotEmpty = 0;
    private const byte SlotUsed = 1;
    private const byte SlotTombstone = 2;

    private Entry[] _entries;
    private int _count;
    private int _tombstones;

    public ColorAnimator(int capacity = 64)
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
        uint h = (uint)key * 2654431601u;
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

    public Color Advance(UiContext ctx, int key, Color target, float halfLife)
    {
        if (ctx.MeasureOnly) return Get(key, target);

        int slot = InsertSlot(key);
        if (slot < 0) return target;

        ref var e = ref _entries[slot];
        e.LastUsed = ctx.Now;

        if (e.State != SlotUsed)
        {
            if (e.State == SlotTombstone) _tombstones--;
            e.Key = key;
            e.State = SlotUsed;
            e.R = e.TR = target.R;
            e.G = e.TG = target.G;
            e.B = e.TB = target.B;
            e.A = e.TA = target.A;
            _count++;
            return target;
        }

        e.TR = target.R;
        e.TG = target.G;
        e.TB = target.B;
        e.TA = target.A;
        if (!ctx.AnimationsEnabled)
        {
            e.R = e.TR;
            e.G = e.TG;
            e.B = e.TB;
            e.A = e.TA;
            return target;
        }

        float dt = (float)(ctx.Now - ctx.PrevNow);
        e.R = Ease.Exp(e.R, e.TR, dt, halfLife);
        e.G = Ease.Exp(e.G, e.TG, dt, halfLife);
        e.B = Ease.Exp(e.B, e.TB, dt, halfLife);
        e.A = Ease.Exp(e.A, e.TA, dt, halfLife);

        if (MathF.Abs(e.R - e.TR) > 0.0005f || MathF.Abs(e.G - e.TG) > 0.0005f
            || MathF.Abs(e.B - e.TB) > 0.0005f || MathF.Abs(e.A - e.TA) > 0.0005f)
            ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
        else
        {
            e.R = e.TR;
            e.G = e.TG;
            e.B = e.TB;
            e.A = e.TA;
        }

        return new Color(ToByte(e.R), ToByte(e.G), ToByte(e.B), ToByte(e.A));
    }

    public Color Get(int key, Color defaultValue = default)
    {
        int slot = FindSlot(key);
        if (slot < 0 || _entries[slot].State != SlotUsed || _entries[slot].Key != key) return defaultValue;
        ref var e = ref _entries[slot];
        return new Color(ToByte(e.R), ToByte(e.G), ToByte(e.B), ToByte(e.A));
    }

    public void Set(int key, Color value)
    {
        int slot = InsertSlot(key);
        if (slot < 0) return;
        ref var e = ref _entries[slot];
        e.LastUsed = 0;
        if (e.State != SlotUsed)
        {
            if (e.State == SlotTombstone) _tombstones--;
            e.Key = key;
            e.State = SlotUsed;
            _count++;
        }
        e.R = e.TR = value.R;
        e.G = e.TG = value.G;
        e.B = e.TB = value.B;
        e.A = e.TA = value.A;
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
            e.R = e.G = e.B = e.A = 0f;
            e.TR = e.TG = e.TB = e.TA = 0f;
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

    private static byte ToByte(float v)
    {
        int i = (int)(v + 0.5f);
        if (i < 0) return 0;
        if (i > 255) return 255;
        return (byte)i;
    }
}
