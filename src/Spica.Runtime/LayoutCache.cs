using System;
using System.Runtime.CompilerServices;

namespace Spica.Runtime;

public sealed class LayoutCache
{
    private const int StartCapacity = 512;
    private const int MaxCapacity = 8192;

    private long[] _keys = new long[StartCapacity];
    private int[] _versions = new int[StartCapacity];
    private int[] _gens = new int[StartCapacity];
    private float[] _constraintW = new float[StartCapacity];
    private float[] _constraintH = new float[StartCapacity];
    private float[] _w = new float[StartCapacity];
    private float[] _h = new float[StartCapacity];
    private byte[] _flags = new byte[StartCapacity];
    private int[] _slots = new int[StartCapacity];
    private int _count;

    public const byte FlagMeasured = 1;
    public const byte FlagOverflowed = 2;

    public int Count => _count;

    public int Capacity => _keys.Length;

    public int LastProbes { get; private set; }

    public long ProbeTotal { get; private set; }
    public long ProbeLookups { get; private set; }

    public static long KeyFor(long parentKey, int ordinal, int widgetId)
    {
        ulong x = (ulong)parentKey;
        x ^= (ulong)(uint)ordinal * 0x9E3779B97F4A7C15UL;
        x ^= (ulong)(uint)widgetId * 0xC2B2AE3D27D4EB4FUL;
        x ^= x >> 30;
        x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 27;
        x *= 0x94D049BB133111EBUL;
        x ^= x >> 31;
        return (long)x;
    }

    public bool TryHit(long key, int version, float constraintW, float constraintH, int gen,
        out float w, out float h, out byte flags)
    {
        w = 0f;
        h = 0f;
        flags = 0;
        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        int probes = 0;
        for (int i = 0; i < _keys.Length; i++)
        {
            probes++;
            int index = _slots[slot] - 1;
            if (index < 0) break;
            if (_keys[index] == key)
            {
                RecordProbes(probes);
                if (_versions[index] != version) return false;
                if (_constraintW[index] != constraintW || _constraintH[index] != constraintH) return false;
                _gens[index] = gen;
                w = _w[index];
                h = _h[index];
                flags = _flags[index];
                return true;
            }
            slot = (slot + 1) & mask;
        }
        RecordProbes(probes);
        return false;
    }

    public void Store(long key, int version, float constraintW, float constraintH,
        float w, float h, byte flags, int gen)
    {
        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        for (int i = 0; i < _keys.Length; i++)
        {
            int index = _slots[slot] - 1;
            if (index < 0)
            {
                if (_count >= _keys.Length * 3 / 4) Grow(gen);
                Insert(key, version, constraintW, constraintH, w, h, flags, gen);
                return;
            }
            if (_keys[index] == key)
            {
                _versions[index] = version;
                _gens[index] = gen;
                _constraintW[index] = constraintW;
                _constraintH[index] = constraintH;
                _w[index] = w;
                _h[index] = h;
                _flags[index] = flags;
                return;
            }
            slot = (slot + 1) & mask;
        }
        Grow(gen);
        Insert(key, version, constraintW, constraintH, w, h, flags, gen);
    }

    public void MarkOverflow(long key)
    {
        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        for (int i = 0; i < _keys.Length; i++)
        {
            int index = _slots[slot] - 1;
            if (index < 0) return;
            if (_keys[index] == key)
            {
                _flags[index] |= FlagOverflowed;
                return;
            }
            slot = (slot + 1) & mask;
        }
    }

    public bool TryGetSize(long key, out float w, out float h, out int version, out byte flags)
    {
        w = 0f;
        h = 0f;
        version = 0;
        flags = 0;
        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        for (int i = 0; i < _keys.Length; i++)
        {
            int index = _slots[slot] - 1;
            if (index < 0) return false;
            if (_keys[index] == key)
            {
                w = _w[index];
                h = _h[index];
                version = _versions[index];
                flags = _flags[index];
                return true;
            }
            slot = (slot + 1) & mask;
        }
        return false;
    }

    public int MeasuredGen(long key)
    {
        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        for (int i = 0; i < _keys.Length; i++)
        {
            int index = _slots[slot] - 1;
            if (index < 0) return -1;
            if (_keys[index] == key) return _gens[index];
            slot = (slot + 1) & mask;
        }
        return -1;
    }

    public void Clear()
    {
        Array.Clear(_slots);
        _count = 0;
        ProbeTotal = 0;
        ProbeLookups = 0;
    }

    private void Grow(int gen)
    {
        if (_keys.Length >= MaxCapacity)
        {
            EvictBatch(gen);
            return;
        }
        int size = _keys.Length * 2;
        Array.Resize(ref _keys, size);
        Array.Resize(ref _versions, size);
        Array.Resize(ref _gens, size);
        Array.Resize(ref _constraintW, size);
        Array.Resize(ref _constraintH, size);
        Array.Resize(ref _w, size);
        Array.Resize(ref _h, size);
        Array.Resize(ref _flags, size);
        _slots = new int[size];
        RebuildSlots();
    }

    // 满容量整批淘汰，避免每插一个节点都重排整张哈希表
    private void EvictBatch(int gen)
    {
        int cutoff = gen - 120;
        int kept = 0;
        for (int i = 0; i < _count; i++)
        {
            if (_gens[i] < cutoff) continue;
            MoveEntry(i, kept++);
        }
        _count = kept;
        if (_count >= _keys.Length * 3 / 4)
        {
            kept = 0;
            for (int i = 0; i < _count; i += 2) MoveEntry(i, kept++);
            _count = kept;
        }
        RebuildSlots();
    }

    private void MoveEntry(int from, int to)
    {
        if (from == to) return;
        _keys[to] = _keys[from];
        _versions[to] = _versions[from];
        _gens[to] = _gens[from];
        _constraintW[to] = _constraintW[from];
        _constraintH[to] = _constraintH[from];
        _w[to] = _w[from];
        _h[to] = _h[from];
        _flags[to] = _flags[from];
    }

    private void RebuildSlots()
    {
        Array.Clear(_slots);
        int mask = _keys.Length - 1;
        for (int i = 0; i < _count; i++)
        {
            int slot = SlotOf(_keys[i], mask);
            while (_slots[slot] != 0) slot = (slot + 1) & mask;
            _slots[slot] = i + 1;
        }
    }

    private void Insert(long key, int version, float constraintW, float constraintH,
        float w, float h, byte flags, int gen)
    {
        int index = _count++;
        _keys[index] = key;
        _versions[index] = version;
        _gens[index] = gen;
        _constraintW[index] = constraintW;
        _constraintH[index] = constraintH;
        _w[index] = w;
        _h[index] = h;
        _flags[index] = flags;

        int mask = _keys.Length - 1;
        int slot = SlotOf(key, mask);
        while (_slots[slot] != 0) slot = (slot + 1) & mask;
        _slots[slot] = index + 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SlotOf(long key, int mask)
    {
        ulong x = (ulong)key;
        x ^= x >> 33;
        x *= 0xff51afd7ed558ccdUL;
        x ^= x >> 33;
        return (int)x & mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RecordProbes(int probes)
    {
        ProbeTotal += probes;
        ProbeLookups++;
    }
}
