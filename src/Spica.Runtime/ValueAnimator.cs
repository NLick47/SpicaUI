using System;

namespace Spica.Runtime;

public sealed class ValueAnimator
{
    private struct Entry
    {
        public int Key;
        public byte State;
        public float Current;
        public float Target;
        public float Velocity;
        public double LastUsed;
    }

    private const byte SlotEmpty = 0;
    private const byte SlotUsed = 1;
    private const byte SlotTombstone = 2;

    private Entry[] _entries;
    private int _count;
    private int _tombstones;

    public ValueAnimator(int capacity = 128)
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
        uint h = (uint)key * 2654431611u;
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

    public float Advance(UiContext ctx, int key, float target, float halfLife)
    {
        // 推进两次会让动画跑得比实际快一倍
        if (ctx.MeasureOnly) return Get(key, target);

        int slot = InsertSlot(key);
        if (slot < 0) return target;

        ref var e = ref _entries[slot];
        e.LastUsed = ctx.Now;

        // 墓碑槽也要初始化，否则这个 id 的动画值永远停在 0
        if (e.State != SlotUsed)
        {
            if (e.State == SlotTombstone) _tombstones--;
            e.Key = key;
            e.State = SlotUsed;
            e.Current = target;
            e.Target = target;
            _count++;
            return target;
        }

        if (e.Key == key && MathF.Abs(e.Target - target) > 0.0005f)
        {
            e.Target = target;
        }

        if (!ctx.AnimationsEnabled)
        {
            e.Target = target;
            e.Current = target;
            return target;
        }

        float dt = (float)(ctx.Now - ctx.PrevNow);
        e.Current = Ease.Exp(e.Current, e.Target, dt, halfLife);

        // 未收敛要登记唤醒，否则空闲休眠会停在中途
        if (MathF.Abs(e.Current - e.Target) > 0.0005f)
            ctx.RequestWake(ctx.Now + 1.0 / 120.0);
        else
            e.Current = e.Target;

        return e.Current;
    }

    // 阻尼比小于 1 会回弹，固定小步长积分防止低帧率发散
    public float AdvanceSpring(UiContext ctx, int key, float target, float stiffness, float damping)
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
            e.Current = target;
            e.Target = target;
            e.Velocity = 0f;
            _count++;
            return target;
        }
        e.Target = target;
        if (!ctx.AnimationsEnabled)
        {
            e.Current = target;
            e.Velocity = 0f;
            return target;
        }

        float dt = (float)(ctx.Now - ctx.PrevNow);
        if (dt > 0f)
        {
            const float maxStep = 1f / 240f;
            int steps = Math.Clamp((int)MathF.Ceiling(dt / maxStep), 1, 64);
            float h = MathF.Min(dt, 64 * maxStep) / steps;
            for (int i = 0; i < steps; i++)
            {
                e.Velocity += (-stiffness * (e.Current - target) - damping * e.Velocity) * h;
                e.Current += e.Velocity * h;
            }
        }

        // 没稳住要登记唤醒，否则空闲休眠会停在半路
        if (MathF.Abs(e.Current - target) > 0.0005f || MathF.Abs(e.Velocity) > 0.0005f)
            ctx.RequestWake(ctx.Now + 1.0 / 120.0);
        else
        {
            e.Current = target;
            e.Velocity = 0f;
        }

        return e.Current;
    }

    public float Get(int key, float defaultValue = 0f)
    {
        int slot = FindSlot(key);
        if (slot < 0 || _entries[slot].State != SlotUsed || _entries[slot].Key != key) return defaultValue;
        return _entries[slot].Current;
    }

    public void Set(int key, float value)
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
        e.Current = value;
        e.Target = value;
        e.Velocity = 0f;
    }

    public int SweepExpired(double now, double seconds = 10.0)
    {
        if (seconds <= 0) return 0;
        int removed = 0;
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var e = ref _entries[i];
            if (e.State != SlotUsed) continue;
            if (now - e.LastUsed <= seconds) continue;
            e.State = SlotTombstone;
            e.Current = 0f;
            e.Target = 0f;
            e.Velocity = 0f;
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
