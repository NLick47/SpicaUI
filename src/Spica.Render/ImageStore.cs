using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using Spica.Abstractions;

namespace Spica.Render;

public enum ImageFit
{
    Cover,
    Contain,
    Stretch,
}

public enum ImageState
{
    None,
    Pending,
    Ready,
    Evicted,
    Failed,
}

public readonly record struct ImageOptions
{
    public ImageFit Fit { get; init; }
    public float CornerRatio { get; init; }
    public bool BakeCorners { get; init; }
    public float BlurRadius { get; init; }
    public float PixelRatio { get; init; }
}

public readonly struct ImageVariant
{
    public ImageVariant(string path, int width, int height)
    {
        Path = path;
        Width = width;
        Height = height;
    }

    public string Path { get; }
    public int Width { get; }
    public int Height { get; }
}

public readonly struct ImageHandle : IEquatable<ImageHandle>
{
    internal readonly int Value;

    internal ImageHandle(int value) => Value = value;

    public bool IsValid => Value != 0;

    public bool Equals(ImageHandle other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is ImageHandle h && h.Value == Value;

    public override int GetHashCode() => Value;

    public static bool operator ==(ImageHandle a, ImageHandle b) => a.Value == b.Value;

    public static bool operator !=(ImageHandle a, ImageHandle b) => a.Value != b.Value;
}

public readonly struct ImageStoreStats
{
    public readonly int Entries;
    public readonly int Ready;
    public readonly int Pending;
    public readonly int Evicted;
    public readonly int Failed;
    public readonly long LiveBytes;
    public readonly long BudgetBytes;
    public readonly long Evictions;
    public readonly long Uploads;
    public readonly long UploadBytes;
    public readonly long Decodes;
    public readonly int Compactions;
    public readonly int QueueDepth;

    internal ImageStoreStats(int entries, int ready, int pending, int evicted, int failed,
        long liveBytes, long budgetBytes, long evictions, long uploads, long uploadBytes,
        long decodes, int compactions, int queueDepth)
    {
        Entries = entries;
        Ready = ready;
        Pending = pending;
        Evicted = evicted;
        Failed = failed;
        LiveBytes = liveBytes;
        BudgetBytes = budgetBytes;
        Evictions = evictions;
        Uploads = uploads;
        UploadBytes = uploadBytes;
        Decodes = decodes;
        Compactions = compactions;
        QueueDepth = queueDepth;
    }
}

public sealed class ImageStore : IDisposable
{
    private const int SlotBits = 20;
    private const int SlotMask = (1 << SlotBits) - 1;
    private const int MaxGen = 4095;

    private sealed class Entry
    {
        public string Key = string.Empty;
        public string Path = string.Empty;
        public int W;
        public int H;
        public ImageFit Fit;
        public float CornerRatio;
        public bool BakeCorners;
        public float BlurRadius;
        public DecodeToken Token = new();
        public ImageState State;
        public int BlockId = -1;
        public AtlasRect Rect;
        public long LastUsedFrame;
        public int PinCount;
        public int Bytes;
        public int Gen;
        public Color Top;
        public Color Bottom;
        public bool HasPalette;
        public bool Logged;
    }

    private struct DecodeJob
    {
        public int Slot;
        public int Gen;
        public string Path;
        public DecodeSpec Spec;
        public DecodeToken Token;
    }

    private struct DecodeResult
    {
        public int Slot;
        public int Gen;
        public byte[]? Buffer;
        public int Width;
        public int Height;
        public Color Top;
        public Color Bottom;
        public bool HasPalette;
        public bool Failed;
        public bool Cancelled;
        public string? Error;
    }

    private readonly Atlas _atlas;
    private readonly ImageDecodeCache? _decodeCache;
    private readonly bool _synchronous;
    private readonly object _gate = new();
    private readonly Queue<DecodeJob> _jobs = new();
    private readonly Queue<DecodeResult> _results = new();
    private readonly Thread? _worker;
    private volatile bool _shutdown;
    private volatile bool _paused;
    private bool _disposed;

    private Entry?[] _entries = new Entry?[64];
    private int[] _slotGen = new int[64];
    private int[] _freeSlots = new int[64];
    private int _freeSlotCount;
    private int _entryCount;
    private readonly Dictionary<string, int> _byKey = new(StringComparer.Ordinal);

    private int _budgetBytes;
    private long _frameIndex;
    private long _liveBytes;
    private int _regionEpoch;
    private int _compactionCount;
    private long _evictions;
    private long _uploads;
    private long _uploadBytes;
    private long _decodes;

    public ImageStore(Atlas atlas, int budgetBytes = 0, bool synchronousDecode = false,
        ImageDecodeCache? decodeCache = null)
    {
        _atlas = atlas ?? throw new ArgumentNullException(nameof(atlas));
        _decodeCache = decodeCache;
        long capacity = atlas.ImageRegionCapacityBytes;
        if (capacity <= 0)
            throw new InvalidOperationException("Atlas image region is not reserved; call ReserveImages first");
        _synchronous = synchronousDecode;
        _budgetBytes = budgetBytes > 0
            ? budgetBytes
            : (int)Math.Min(int.MaxValue, capacity * 9 / 10);
        _regionEpoch = atlas.ImageRegionEpoch;
        _compactionCount = atlas.ImageCompactionCount;

        if (!synchronousDecode)
        {
            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "Spica.ImageDecode" };
            _worker.Start();
        }
    }

    public int BudgetBytes
    {
        get => _budgetBytes;
        set => _budgetBytes = Math.Max(0, value);
    }

    public int UploadBudgetBytes { get; set; } = 2 * 1024 * 1024;

    public ImageDecodeCache? DecodeCache => _decodeCache;

    public int Count => _entryCount;

    public bool Paused => _paused;

    // 最后完成 BeginFrame 的帧号；暂停期间不前进，供界面层按最近使用帧回收冷句柄。
    public long CurrentFrame => Volatile.Read(ref _frameIndex);

    public long LastUsedFrame(ImageHandle handle)
        => Resolve(handle, out _, out var entry) ? entry.LastUsedFrame : long.MinValue;

    public ImageHandle Request(string key, string path, int width, int height,
        ImageFit fit = ImageFit.Cover, float cornerRatio = 0f)
        => RequestCore(key, path, width, height, fit, cornerRatio, bakeCorners: true, blurRadius: 0f);

    public ImageHandle Request(string key, string path, int width, int height, in ImageOptions options)
        => RequestCore(key, path, width, height, options.Fit, options.CornerRatio,
            options.BakeCorners, options.BlurRadius);

    public static int SelectVariant(ReadOnlySpan<ImageVariant> variants, int targetWidth, int targetHeight,
        float pixelRatio = 1f)
    {
        if (variants.IsEmpty) return -1;
        float scale = pixelRatio <= 0f ? 1f : pixelRatio;
        int needW = Math.Max(1, (int)MathF.Ceiling(targetWidth * scale));
        int needH = Math.Max(1, (int)MathF.Ceiling(targetHeight * scale));

        int best = -1;
        long bestArea = long.MaxValue;
        int fallback = 0;
        long fallbackArea = -1;
        for (int i = 0; i < variants.Length; i++)
        {
            var v = variants[i];
            if (string.IsNullOrEmpty(v.Path) || v.Width <= 0 || v.Height <= 0) continue;
            long area = (long)v.Width * v.Height;
            if (area > fallbackArea)
            {
                fallbackArea = area;
                fallback = i;
            }
            if (v.Width >= needW && v.Height >= needH && area < bestArea)
            {
                bestArea = area;
                best = i;
            }
        }
        return best >= 0 ? best : fallback;
    }

    public ImageHandle RequestResponsive(string key, ReadOnlySpan<ImageVariant> variants,
        int targetWidth, int targetHeight, in ImageOptions options)
    {
        int index = SelectVariant(variants, targetWidth, targetHeight, options.PixelRatio);
        if (index < 0) return default;
        var v = variants[index];
        float scale = options.PixelRatio <= 0f ? 1f : options.PixelRatio;
        int w = Math.Max(1, (int)MathF.Ceiling(targetWidth * scale));
        int h = Math.Max(1, (int)MathF.Ceiling(targetHeight * scale));
        string variantKey = $"{key}#{v.Width}x{v.Height}@{w}x{h}";
        return RequestCore(variantKey, v.Path, w, h, options.Fit, options.CornerRatio,
            options.BakeCorners, options.BlurRadius);
    }

    private ImageHandle RequestCore(string key, string path, int width, int height,
        ImageFit fit, float cornerRatio, bool bakeCorners, float blurRadius)
    {
        if (_disposed || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(path) || width <= 0 || height <= 0)
            return default;
        if (width > ImageDecoder.MaxDimension || height > ImageDecoder.MaxDimension
            || (long)width * height > ImageDecoder.MaxPixels)
            return default;

        if (_byKey.TryGetValue(key, out int existing))
        {
            var old = _entries[existing];
            if (old is not null) return new ImageHandle(Pack(existing, old.Gen));
            _byKey.Remove(key);
        }

        int slot = RentSlot();
        if (slot < 0) return default;
        int gen = _slotGen[slot] % MaxGen + 1;
        _slotGen[slot] = gen;
        bool paused = _paused;
        var entry = new Entry
        {
            Key = key,
            Path = path,
            W = width,
            H = height,
            Fit = fit,
            CornerRatio = cornerRatio,
            BakeCorners = bakeCorners,
            BlurRadius = blurRadius,
            State = paused ? ImageState.Evicted : ImageState.Pending,
            LastUsedFrame = _frameIndex,
            Gen = gen,
        };
        _entries[slot] = entry;
        _byKey[key] = slot;
        _entryCount++;
        if (!paused)
        {
            EnqueueJob(new DecodeJob
            {
                Slot = slot,
                Gen = gen,
                Path = path,
                Spec = new DecodeSpec(width, height, fit, bakeCorners ? cornerRatio : 0f, blurRadius),
                Token = entry.Token,
            });
        }
        return new ImageHandle(Pack(slot, gen));
    }

    public bool TryGet(ImageHandle handle, out AtlasRect rect)
    {
        rect = default;
        if (!Resolve(handle, out int slot, out var entry)) return false;
        if (entry.State == ImageState.Ready)
        {
            entry.LastUsedFrame = _frameIndex;
            rect = entry.Rect;
            return true;
        }
        if (entry.State == ImageState.Evicted)
        {
            // 暂停期间只登记使用时间，等恢复后再发起解码，避免隐藏窗口里继续启用解码线程
            if (_paused)
            {
                entry.LastUsedFrame = _frameIndex;
                return false;
            }
            entry.Token.Cancelled = false;
            entry.State = ImageState.Pending;
            entry.LastUsedFrame = _frameIndex;
            EnqueueJob(new DecodeJob
            {
                Slot = slot,
                Gen = entry.Gen,
                Path = entry.Path,
                Spec = new DecodeSpec(entry.W, entry.H, entry.Fit,
                    entry.BakeCorners ? entry.CornerRatio : 0f, entry.BlurRadius),
                Token = entry.Token,
            });
        }
        return false;
    }

    public ImageState State(ImageHandle handle)
        => Resolve(handle, out _, out var entry) ? entry.State : ImageState.None;

    public bool TryGetPalette(ImageHandle handle, out Color top, out Color bottom)
    {
        top = default;
        bottom = default;
        if (!Resolve(handle, out _, out var entry) || !entry.HasPalette) return false;
        entry.LastUsedFrame = _frameIndex;
        top = entry.Top;
        bottom = entry.Bottom;
        return true;
    }

    public float CornerRatio(ImageHandle handle)
        => Resolve(handle, out _, out var entry) ? entry.CornerRatio : 0f;

    public void Pin(ImageHandle handle)
    {
        if (Resolve(handle, out _, out var entry)) entry.PinCount++;
    }

    public void Unpin(ImageHandle handle)
    {
        if (Resolve(handle, out _, out var entry) && entry.PinCount > 0) entry.PinCount--;
    }

    public void Release(ImageHandle handle)
    {
        if (!Resolve(handle, out int slot, out var entry)) return;
        entry.Token.Cancelled = true;
        if (entry.BlockId >= 0)
        {
            _atlas.FreeImageBlock(entry.BlockId);
            _liveBytes -= entry.Bytes;
            entry.BlockId = -1;
        }
        entry.State = ImageState.None;
        _byKey.Remove(entry.Key);
        _entries[slot] = null;
        _entryCount--;
        if (_freeSlotCount >= _freeSlots.Length) Array.Resize(ref _freeSlots, _freeSlots.Length * 2);
        _freeSlots[_freeSlotCount++] = slot;
    }

    public int LastFrameDecodes { get; private set; }
    public int LastFrameUploads { get; private set; }
    public int LastFrameUploadBytes { get; private set; }
    public int LastFrameEvictions { get; private set; }

    public void BeginFrame(long frameIndex)
    {
        if (_disposed) return;
        if (_paused)
        {
            LastFrameDecodes = 0;
            LastFrameUploads = 0;
            LastFrameUploadBytes = 0;
            LastFrameEvictions = 0;
            return;
        }
        _frameIndex = frameIndex;
        long decodes = _decodes, uploads = _uploads, uploadBytes = _uploadBytes, evictions = _evictions;
        SyncRegion();
        if (_synchronous) DrainJobsInline();
        SyncCompaction();
        PumpResults();
        SyncCompaction();
        LastFrameDecodes = (int)(_decodes - decodes);
        LastFrameUploads = (int)(_uploads - uploads);
        LastFrameUploadBytes = (int)Math.Min(int.MaxValue, _uploadBytes - uploadBytes);
        LastFrameEvictions = (int)(_evictions - evictions);
    }

    // 主窗口隐藏时暂停：保留已就绪的图集块，取消排队中的解码与未上传结果，避免后台继续占内存。
    public void Pause()
    {
        if (_disposed) return;
        lock (_gate)
        {
            if (_paused) return;
            _paused = true;
            _jobs.Clear();
            while (_results.Count > 0)
            {
                var res = _results.Dequeue();
                if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
            }
            Monitor.PulseAll(_gate);
        }
        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is null || e.State != ImageState.Pending) continue;
            e.Token.Cancelled = true;
            e.State = ImageState.Evicted;
        }
    }

    public void Resume()
    {
        if (_disposed) return;
        lock (_gate)
        {
            if (!_paused) return;
            _paused = false;
            Monitor.PulseAll(_gate);
        }
    }

    public ImageStoreStats Stats
    {
        get
        {
            int ready = 0, pending = 0, evicted = 0, failed = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                var e = _entries[i];
                if (e is null) continue;
                switch (e.State)
                {
                    case ImageState.Ready: ready++; break;
                    case ImageState.Pending: pending++; break;
                    case ImageState.Evicted: evicted++; break;
                    case ImageState.Failed: failed++; break;
                }
            }
            int depth;
            lock (_gate) depth = _jobs.Count + _results.Count;
            return new ImageStoreStats(_entryCount, ready, pending, evicted, failed, _liveBytes, _budgetBytes,
                _evictions, _uploads, _uploadBytes, _decodes, _compactionCount, depth);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is not null) e.Token.Cancelled = true;
        }
        lock (_gate)
        {
            _shutdown = true;
            Monitor.PulseAll(_gate);
        }
        if (_worker is not null && _worker != Thread.CurrentThread) _worker.Join(2000);

        lock (_gate)
        {
            while (_results.Count > 0)
            {
                var res = _results.Dequeue();
                if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
            }
            _jobs.Clear();
        }

        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is null) continue;
            if (e.BlockId >= 0)
            {
                _atlas.FreeImageBlock(e.BlockId);
                e.BlockId = -1;
            }
            _entries[i] = null;
        }
        _byKey.Clear();
        _entryCount = 0;
        _liveBytes = 0;
    }

    private int Pack(int slot, int gen) => ((gen & MaxGen) << SlotBits) | (slot + 1);

    private bool Resolve(ImageHandle handle, out int slot, out Entry entry)
    {
        slot = (handle.Value & SlotMask) - 1;
        entry = null!;
        if (!handle.IsValid || (uint)slot >= (uint)_entries.Length) return false;
        var e = _entries[slot];
        if (e is null) return false;
        int gen = (handle.Value >> SlotBits) & MaxGen;
        if (e.Gen != gen || _slotGen[slot] != gen) return false;
        entry = e;
        return true;
    }

    private int RentSlot()
    {
        if (_freeSlotCount > 0) return _freeSlots[--_freeSlotCount];
        for (int i = 0; i < _entries.Length; i++)
            if (_entries[i] is null) return i;
        if (_entries.Length > SlotMask) return -1;
        int old = _entries.Length;
        int size = Math.Min(SlotMask + 1, old * 2);
        Array.Resize(ref _entries, size);
        Array.Resize(ref _slotGen, size);
        return old;
    }

    private void EnqueueJob(DecodeJob job)
    {
        lock (_gate)
        {
            if (_shutdown) return;
            _jobs.Enqueue(job);
            if (_worker is not null) Monitor.Pulse(_gate);
        }
    }

    private void WorkerLoop()
    {
        for (;;)
        {
            DecodeJob job;
            lock (_gate)
            {
                while ((_jobs.Count == 0 || _paused) && !_shutdown) Monitor.Wait(_gate);
                if (_shutdown) return;
                job = _jobs.Dequeue();
            }
            var res = RunJob(in job);
            lock (_gate)
            {
                if (_shutdown || _paused)
                {
                    if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
                    if (_shutdown) return;
                    continue;
                }
                _results.Enqueue(res);
            }
        }
    }

    private void DrainJobsInline()
    {
        for (;;)
        {
            DecodeJob job;
            lock (_gate)
            {
                if (_jobs.Count == 0) break;
                job = _jobs.Dequeue();
            }
            var res = RunJob(in job);
            _results.Enqueue(res);
        }
    }

    private DecodeResult RunJob(in DecodeJob job)
    {
        if (job.Token.Cancelled)
            return new DecodeResult { Slot = job.Slot, Gen = job.Gen, Cancelled = true };
        try
        {
            DecodedImage img;
            if (_decodeCache is not null && _decodeCache.TryTake(job.Path, in job.Spec, out img))
            {
                return new DecodeResult
                {
                    Slot = job.Slot,
                    Gen = job.Gen,
                    Buffer = img.Buffer,
                    Width = img.Width,
                    Height = img.Height,
                    Top = img.Top,
                    Bottom = img.Bottom,
                    HasPalette = img.HasPalette,
                };
            }
            if (ImageDecoder.TryDecode(job.Path, in job.Spec, job.Token, out img))
            {
                _decodeCache?.Put(job.Path, in job.Spec, in img);
                return new DecodeResult
                {
                    Slot = job.Slot,
                    Gen = job.Gen,
                    Buffer = img.Buffer,
                    Width = img.Width,
                    Height = img.Height,
                    Top = img.Top,
                    Bottom = img.Bottom,
                    HasPalette = img.HasPalette,
                };
            }
            return new DecodeResult { Slot = job.Slot, Gen = job.Gen, Cancelled = true };
        }
        catch (Exception ex)
        {
            return new DecodeResult { Slot = job.Slot, Gen = job.Gen, Failed = true, Error = ex.Message };
        }
    }

    private void SyncRegion()
    {
        int epoch = _atlas.ImageRegionEpoch;
        if (epoch == _regionEpoch) return;
        _regionEpoch = epoch;
        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is null) continue;
            if (e.State == ImageState.Pending) e.Token.Cancelled = true;
            if (e.State == ImageState.Pending || e.State == ImageState.Ready)
            {
                e.State = ImageState.Evicted;
                e.BlockId = -1;
                e.Bytes = 0;
            }
        }
        _liveBytes = 0;
        _compactionCount = _atlas.ImageCompactionCount;
    }

    private void SyncCompaction()
    {
        int count = _atlas.ImageCompactionCount;
        if (count == _compactionCount) return;
        _compactionCount = count;
        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is null || e.State != ImageState.Ready || e.BlockId < 0) continue;
            if (_atlas.TryGetImageBlockRect(e.BlockId, out var rect)) e.Rect = rect;
        }
    }

    private void PumpResults()
    {
        long uploaded = 0;
        for (;;)
        {
            DecodeResult peek;
            lock (_gate)
            {
                if (_results.Count == 0) break;
                peek = _results.Peek();
            }

            int bytes = peek.Failed || peek.Cancelled || peek.Buffer is null ? 0 : peek.Width * peek.Height * 4;
            if (uploaded > 0 && uploaded + bytes > UploadBudgetBytes) break;

            DecodeResult res;
            lock (_gate) res = _results.Dequeue();
            ProcessResult(in res, ref uploaded);
        }
    }

    private void ProcessResult(in DecodeResult res, ref long uploaded)
    {
        if ((uint)res.Slot >= (uint)_entries.Length)
        {
            if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
            return;
        }
        var entry = _entries[res.Slot];
        if (entry is null || entry.Gen != res.Gen || entry.State != ImageState.Pending)
        {
            if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
            return;
        }
        if (res.Cancelled)
        {
            entry.State = ImageState.Evicted;
            return;
        }
        if (res.Failed || res.Buffer is null)
        {
            FailEntry(entry, res.Error ?? "decode failed");
            if (res.Buffer is not null) ArrayPool<byte>.Shared.Return(res.Buffer);
            return;
        }

        int bytes = res.Width * res.Height * 4;
        if (bytes > _budgetBytes)
        {
            FailEntry(entry, "image exceeds image budget");
            ArrayPool<byte>.Shared.Return(res.Buffer);
            return;
        }
        if (!MakeRoom(entry, bytes))
        {
            ParkEntry(entry);
            ArrayPool<byte>.Shared.Return(res.Buffer);
            return;
        }

        int block;
        AtlasRect rect;
        for (;;)
        {
            block = _atlas.AllocateImageBlock(res.Width, res.Height, movable: true, out rect);
            if (block >= 0) break;
            if (!EvictOne(entry))
            {
                ParkEntry(entry);
                ArrayPool<byte>.Shared.Return(res.Buffer);
                return;
            }
        }
        SyncCompaction();

        _atlas.Blit(rect, res.Buffer.AsSpan(0, bytes), res.Width, res.Height);
        ArrayPool<byte>.Shared.Return(res.Buffer);

        entry.State = ImageState.Ready;
        entry.BlockId = block;
        entry.Rect = rect;
        entry.Bytes = bytes;
        entry.LastUsedFrame = _frameIndex;
        entry.Top = res.Top;
        entry.Bottom = res.Bottom;
        entry.HasPalette = res.HasPalette;
        entry.Token.Cancelled = false;
        _liveBytes += bytes;
        _uploads++;
        _uploadBytes += bytes;
        _decodes++;
        uploaded += bytes;
    }

    private bool MakeRoom(Entry except, int bytes)
    {
        while (_liveBytes + bytes > _budgetBytes)
        {
            if (!EvictOne(except)) return false;
        }
        return true;
    }

    private bool EvictOne(Entry? except)
    {
        int bestSlot = -1;
        long bestFrame = long.MaxValue;
        for (int i = 0; i < _entries.Length; i++)
        {
            var e = _entries[i];
            if (e is null || ReferenceEquals(e, except)) continue;
            if (e.State != ImageState.Ready || e.PinCount > 0 || e.LastUsedFrame >= _frameIndex) continue;
            if (e.LastUsedFrame < bestFrame)
            {
                bestFrame = e.LastUsedFrame;
                bestSlot = i;
            }
        }
        if (bestSlot < 0) return false;
        var victim = _entries[bestSlot]!;
        if (victim.BlockId >= 0)
        {
            _atlas.FreeImageBlock(victim.BlockId);
            victim.BlockId = -1;
        }
        _liveBytes -= victim.Bytes;
        victim.Bytes = 0;
        victim.State = ImageState.Evicted;
        _evictions++;
        return true;
    }

    private static void ParkEntry(Entry entry)
    {
        entry.State = ImageState.Evicted;
        entry.BlockId = -1;
        entry.Bytes = 0;
        entry.Token.Cancelled = false;
    }

    private void FailEntry(Entry entry, string error)
    {
        entry.State = ImageState.Failed;
        if (entry.Logged) return;
        entry.Logged = true;
        Console.WriteLine($"[ImageStore] {entry.Path}: {error}");
    }
}
