using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using Spica.Abstractions;

namespace Spica.Render;

public sealed class ImageDecodeCache
{
    private readonly struct CacheKey : IEquatable<CacheKey>
    {
        private readonly string _path;
        private readonly long _stamp;
        private readonly int _targetW;
        private readonly int _targetH;
        private readonly int _fit;
        private readonly int _cornerBits;
        private readonly int _blurBits;

        public CacheKey(string path, long stamp, in DecodeSpec spec)
        {
            _path = path;
            _stamp = stamp;
            _targetW = spec.TargetWidth;
            _targetH = spec.TargetHeight;
            _fit = (int)spec.Fit;
            _cornerBits = BitConverter.SingleToInt32Bits(spec.CornerRatio);
            _blurBits = BitConverter.SingleToInt32Bits(spec.BlurRadius);
        }

        public bool Equals(CacheKey other)
            => _targetW == other._targetW && _targetH == other._targetH && _fit == other._fit
               && _cornerBits == other._cornerBits && _blurBits == other._blurBits
               && _stamp == other._stamp && string.Equals(_path, other._path, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is CacheKey other && Equals(other);

        public override int GetHashCode()
            => HashCode.Combine(_path, _stamp, _targetW, _targetH, _fit, _cornerBits, _blurBits);
    }

    private sealed class Entry
    {
        public byte[] Data = Array.Empty<byte>();
        public int Width;
        public int Height;
        public Color Top;
        public Color Bottom;
        public bool HasPalette;
        public long LastUsed;
    }

    private readonly object _gate = new();
    private readonly Dictionary<CacheKey, Entry> _entries = new();
    private int _budgetBytes;
    private long _bytes;
    private long _tick;
    private long _hits;
    private long _misses;
    private long _evictions;

    public ImageDecodeCache(int budgetBytes = 32 * 1024 * 1024)
    {
        _budgetBytes = Math.Max(0, budgetBytes);
    }

    public int BudgetBytes
    {
        get => _budgetBytes;
        set
        {
            lock (_gate)
            {
                _budgetBytes = Math.Max(0, value);
                TrimLocked(null);
            }
        }
    }

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    public long Bytes
    {
        get { lock (_gate) return _bytes; }
    }

    public long Hits
    {
        get { lock (_gate) return _hits; }
    }

    public long Misses
    {
        get { lock (_gate) return _misses; }
    }

    public long Evictions
    {
        get { lock (_gate) return _evictions; }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _bytes = 0;
        }
    }

    // 按临时上限做 LRU 裁剪，但不改变 BudgetBytes；隐藏窗口时保留热集合，重新显示后仍按原预算增长。
    public void TrimTo(int bytes)
    {
        int target = Math.Max(0, bytes);
        lock (_gate)
        {
            if (target > _budgetBytes) target = _budgetBytes;
            TrimToBytesLocked(target, null);
        }
    }

    internal static long FileStamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.LastWriteTimeUtc.Ticks ^ info.Length : 0;
        }
        catch
        {
            return 0;
        }
    }

    internal bool TryTake(string path, in DecodeSpec spec, out DecodedImage result)
    {
        result = default;
        var key = new CacheKey(path, FileStamp(path), in spec);
        byte[]? data;
        int width, height;
        Color top, bottom;
        bool hasPalette;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                _misses++;
                return false;
            }
            _hits++;
            entry.LastUsed = ++_tick;
            data = entry.Data;
            width = entry.Width;
            height = entry.Height;
            top = entry.Top;
            bottom = entry.Bottom;
            hasPalette = entry.HasPalette;
        }

        int length = width * height * 4;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
        Buffer.BlockCopy(data, 0, buffer, 0, length);
        result = new DecodedImage
        {
            Buffer = buffer,
            Width = width,
            Height = height,
            Top = top,
            Bottom = bottom,
            HasPalette = hasPalette,
        };
        return true;
    }

    internal void Put(string path, in DecodeSpec spec, in DecodedImage image)
    {
        int length = image.Width * image.Height * 4;
        if (length <= 0 || image.Buffer.Length < length || length > _budgetBytes) return;

        var key = new CacheKey(path, FileStamp(path), in spec);
        lock (_gate)
        {
            if (_entries.ContainsKey(key)) return;
            var data = new byte[length];
            Buffer.BlockCopy(image.Buffer, 0, data, 0, length);
            _entries[key] = new Entry
            {
                Data = data,
                Width = image.Width,
                Height = image.Height,
                Top = image.Top,
                Bottom = image.Bottom,
                HasPalette = image.HasPalette,
                LastUsed = ++_tick,
            };
            _bytes += length;
            TrimLocked(key);
        }
    }

    private void TrimLocked(CacheKey? keep) => TrimToBytesLocked(_budgetBytes, keep);

    private void TrimToBytesLocked(int targetBytes, CacheKey? keep)
    {
        while (_bytes > targetBytes && _entries.Count > 0)
        {
            bool removed = false;
            CacheKey oldestKey = default;
            long oldestUse = long.MaxValue;
            foreach (var pair in _entries)
            {
                if (keep is { } k && pair.Key.Equals(k)) continue;
                if (pair.Value.LastUsed >= oldestUse) continue;
                oldestUse = pair.Value.LastUsed;
                oldestKey = pair.Key;
                removed = true;
            }
            if (!removed) return;
            if (_entries.Remove(oldestKey, out var victim))
            {
                _bytes -= victim.Data.Length;
                _evictions++;
            }
        }
    }
}
