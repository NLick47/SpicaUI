using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Render;

public sealed class Atlas : IDisposable
{
    private readonly int _size;
    private readonly byte[] _pixels;
    private readonly IRenderBackend _backend;
    private TextureHandle _texture;
    private int _cursorX;
    private int _cursorY;
    private int _rowHeight;

    private int _reservedBottom;
    private int _glyphCursorX;
    private int _glyphCursorY;
    private int _glyphRowHeight;

    private int _imageEnd;

    private struct ImageBlock
    {
        public int X, Y, W, H;
        public int RectW, RectH;
        public bool Alive;
        public bool Movable;
    }

    private struct FreeRect
    {
        public int X, Y, W, H;
    }

    private const int BlockSlotBits = 20;
    private const int BlockSlotMask = (1 << BlockSlotBits) - 1;
    private const int BlockGenMask = 0x7FF;

    private ImageBlock[] _blocks = new ImageBlock[16];
    private int[] _blockGens = new int[16];
    private int[] _freeBlockSlots = new int[16];
    private int _freeBlockSlotCount;
    private int _blockHighWater;
    private int _blockCount;
    private FreeRect[] _freeRects = new FreeRect[16];
    private int _freeRectCount;
    private long _imageAllocatedBytes;
    private int _imageEpoch;
    private int _imageCompactionCount;

    private int _iconStart = -1;
    private int _iconCursorX;
    private int _iconCursorY;
    private int _iconRowHeight;

    // 图片等非字形分配通过 PinGlyphs 抬高回收下限
    private bool _hasGlyphMark;
    private int _markX, _markY, _markRow;
    private int _pinX, _pinY, _pinRow;

    // 启动字形定稿后的按需字形走可回收块分配，空间不足时按块回收复用
    private bool _demandGlyphActive;
    private bool _demandGlyphUsed;
    private int _dynTopY;
    private FreeRect[] _dynFreeRects = new FreeRect[32];
    private int _dynFreeRectCount;

    public int Size => _size;
    public TextureHandle Texture => _texture;
    public bool Dirty { get; private set; }

    // 脏区按行带记，合成大包围盒会把整块字形区都传一遍
    private const int MaxDirtyBands = 16;
    private readonly int[] _dirtyBands = new int[MaxDirtyBands * 2];
    private int _dirtyBandCount;

    public long UploadCount { get; private set; }
    public long UploadedBytes { get; private set; }
    public long FullUploads { get; private set; }
    public long PartialUploads { get; private set; }

    public Atlas(IRenderBackend backend, int size = 1024)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _size = size;
        _pixels = new byte[size * size * 4];
        _texture = backend.CreateTexture(size, size, renderTarget: false);
        if (_texture.IsNull)
            throw new InvalidOperationException($"{backend.Name} failed to create atlas texture");
    }

    private void MarkDirty(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return;
        Dirty = true;
        int y1 = Math.Min(_size, y + h);

        for (int i = 0; i < _dirtyBandCount; i++)
        {
            int b0 = _dirtyBands[i * 2], b1 = _dirtyBands[i * 2 + 1];
            if (y > b1 || y1 < b0) continue;
            _dirtyBands[i * 2] = Math.Min(b0, y);
            _dirtyBands[i * 2 + 1] = Math.Max(b1, y1);
            return;
        }
        if (_dirtyBandCount < MaxDirtyBands)
        {
            _dirtyBands[_dirtyBandCount * 2] = y;
            _dirtyBands[_dirtyBandCount * 2 + 1] = y1;
            _dirtyBandCount++;
            return;
        }

        int min = y, max = y1;
        for (int i = 0; i < _dirtyBandCount; i++)
        {
            min = Math.Min(min, _dirtyBands[i * 2]);
            max = Math.Max(max, _dirtyBands[i * 2 + 1]);
        }
        _dirtyBands[0] = min;
        _dirtyBands[1] = max;
        _dirtyBandCount = 1;
    }

    public bool ReserveStyle(int height)
    {
        if (height <= 0 || height > _size) return false;
        if (_reservedBottom > 0) return false;
        _reservedBottom = height;
        _cursorX = 0;
        _cursorY = 0;
        _rowHeight = 0;
        _glyphCursorX = 0;
        _glyphCursorY = height;
        _glyphRowHeight = 0;
        return true;
    }

    public bool TryAllocateStyle(int w, int h, out AtlasRect rect)
    {
        rect = default;
        if (w <= 0 || h <= 0 || _reservedBottom <= 0) return false;
        if (w > _size) return false;
        if (h > _reservedBottom) return false;

        if (_cursorX + w > _size)
        {
            _cursorX = 0;
            _cursorY += _rowHeight + 1;
            _rowHeight = 0;
        }
        if (_cursorY + h > _reservedBottom) return false;

        rect = new AtlasRect(_cursorX, _cursorY, w, h, _size, _size);
        _cursorX += w + 1;
        if (h > _rowHeight) _rowHeight = h;
        return true;
    }

    public AtlasRect AllocateStyle(int w, int h)
    {
        if (!TryAllocateStyle(w, h, out var rect))
            throw new InvalidOperationException("Style atlas full");
        return rect;
    }

    // 必须在烘任何字形之前调用，分区后两边各用各的
    public void ReserveImages(int rows)
    {
        _imageEnd = Math.Clamp(_reservedBottom + rows, _reservedBottom, _size);
        RewindImages();
        if (_glyphCursorY < _imageEnd)
        {
            _glyphCursorX = 0;
            _glyphCursorY = _imageEnd;
            _glyphRowHeight = 0;
        }
    }

    // 图片区回卷后调用方必须清掉自己的缓存
    public void RewindImages()
    {
        for (int i = 0; i < _blocks.Length; i++) _blocks[i].Alive = false;
        _blockCount = 0;
        _freeBlockSlotCount = 0;
        _blockHighWater = 0;
        _imageAllocatedBytes = 0;
        _freeRectCount = 0;
        int regionHeight = ImageRegionHeight;
        if (regionHeight > 0)
        {
            _freeRects[0] = new FreeRect { X = 0, Y = _reservedBottom, W = _size, H = regionHeight };
            _freeRectCount = 1;
        }
        _imageEpoch++;
    }

    internal int ImageRegionEpoch => _imageEpoch;

    internal int ImageCompactionCount => _imageCompactionCount;

    internal long ImageRegionCapacityBytes => (long)_size * ImageRegionHeight * 4;

    internal long StyleAreaPixels => (long)_size * _reservedBottom;

    internal long ImageRegionUsedBytes => _imageAllocatedBytes;

    internal int ImageBlockCount => _blockCount;

    internal int BlockSlotCapacity => _blocks.Length;

    internal ReadOnlySpan<byte> Pixels => _pixels;

    private int ImageRegionHeight => _imageEnd > _reservedBottom ? _imageEnd - _reservedBottom : 0;

    // 图片区满了返回 false，调用方可回卷或放弃
    public bool TryAllocateImage(int w, int h, out AtlasRect rect)
    {
        if (_imageEnd == 0) return TryAllocate(w, h, out rect);

        rect = default;
        if (w <= 0 || h <= 0) return false;
        return AllocateImageBlock(w, h, movable: false, out rect) >= 0;
    }

    internal int AllocateImageBlock(int w, int h, bool movable, out AtlasRect rect)
    {
        rect = default;
        int regionHeight = ImageRegionHeight;
        if (regionHeight <= 0 || w <= 0 || h <= 0) return -1;
        if (w > _size) w = _size;
        if (h > regionHeight) return -1;

        int padW = w < _size ? w + 1 : w;
        int padH = h < regionHeight ? h + 1 : h;

        int freeIndex = FindFreeRect(padW, padH);
        if (freeIndex < 0 && CompactImageBlocks())
            freeIndex = FindFreeRect(padW, padH);
        if (freeIndex < 0) return -1;

        int slot;
        if (_freeBlockSlotCount > 0)
        {
            slot = _freeBlockSlots[--_freeBlockSlotCount];
        }
        else
        {
            if (_blockHighWater >= (1 << BlockSlotBits) - 1) return -1;
            if (_blockHighWater >= _blocks.Length)
            {
                int size = _blocks.Length * 2;
                Array.Resize(ref _blocks, size);
                Array.Resize(ref _blockGens, size);
            }
            slot = _blockHighWater++;
        }
        int gen = _blockGens[slot] % BlockGenMask + 1;
        _blockGens[slot] = gen;

        var free = _freeRects[freeIndex];
        RemoveFreeRect(freeIndex);
        SplitFreeRect(in free, padW, padH);

        _blocks[slot] = new ImageBlock
        {
            X = free.X,
            Y = free.Y,
            W = padW,
            H = padH,
            RectW = w,
            RectH = h,
            Alive = true,
            Movable = movable,
        };
        _blockCount++;
        _imageAllocatedBytes += (long)padW * padH * 4;
        rect = new AtlasRect(free.X, free.Y, w, h, _size, _size);
        return ((gen & BlockGenMask) << BlockSlotBits) | (slot + 1);
    }

    internal void FreeImageBlock(int blockId)
    {
        if (!TryResolveBlock(blockId, out int slot)) return;
        ref var block = ref _blocks[slot];
        int x = block.X, y = block.Y, w = block.W, h = block.H;
        block.Alive = false;
        if (_freeBlockSlotCount >= _freeBlockSlots.Length)
            Array.Resize(ref _freeBlockSlots, _freeBlockSlots.Length * 2);
        _freeBlockSlots[_freeBlockSlotCount++] = slot;
        _blockCount--;
        _imageAllocatedBytes -= (long)w * h * 4;
        AddFreeRect(x, y, w, h);
    }

    internal bool TryGetImageBlockRect(int blockId, out AtlasRect rect)
    {
        rect = default;
        if (!TryResolveBlock(blockId, out int slot)) return false;
        ref readonly var block = ref _blocks[slot];
        rect = new AtlasRect(block.X, block.Y, block.RectW, block.RectH, _size, _size);
        return true;
    }

    private bool TryResolveBlock(int blockId, out int slot)
    {
        slot = (blockId & BlockSlotMask) - 1;
        if (blockId <= 0 || (uint)slot >= (uint)_blocks.Length) return false;
        int gen = (blockId >> BlockSlotBits) & BlockGenMask;
        return _blockGens[slot] == gen && _blocks[slot].Alive;
    }

    private void SplitFreeRect(in FreeRect free, int usedW, int usedH)
    {
        int remW = free.W - usedW;
        int remH = free.H - usedH;
        if (remW <= 0 && remH <= 0) return;
        if (remW >= remH)
        {
            AddFreeRect(free.X + usedW, free.Y, remW, usedH);
            AddFreeRect(free.X, free.Y + usedH, free.W, remH);
        }
        else
        {
            AddFreeRect(free.X + usedW, free.Y, remW, free.H);
            AddFreeRect(free.X, free.Y + usedH, usedW, remH);
        }
    }

    private int FindFreeRect(int w, int h)
    {
        int best = -1;
        long bestArea = long.MaxValue;
        for (int i = 0; i < _freeRectCount; i++)
        {
            ref readonly var r = ref _freeRects[i];
            if (r.W < w || r.H < h) continue;
            long area = (long)r.W * r.H;
            if (area < bestArea
                || (area == bestArea && best >= 0
                    && (r.Y < _freeRects[best].Y || (r.Y == _freeRects[best].Y && r.X < _freeRects[best].X))))
            {
                best = i;
                bestArea = area;
            }
        }
        return best;
    }

    private void RemoveFreeRect(int index)
    {
        _freeRectCount--;
        if (index != _freeRectCount) _freeRects[index] = _freeRects[_freeRectCount];
    }

    private void AddFreeRect(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return;
        if (_freeRectCount >= _freeRects.Length)
            Array.Resize(ref _freeRects, _freeRects.Length * 2);
        _freeRects[_freeRectCount++] = new FreeRect { X = x, Y = y, W = w, H = h };
        MergeFreeRects();
    }

    private void MergeFreeRects()
    {
        bool merged = true;
        while (merged)
        {
            merged = false;
            for (int i = 0; i < _freeRectCount && !merged; i++)
            {
                for (int j = i + 1; j < _freeRectCount; j++)
                {
                    var a = _freeRects[i];
                    var b = _freeRects[j];
                    if (a.X == b.X && a.W == b.W && (a.Y + a.H == b.Y || b.Y + b.H == a.Y))
                    {
                        int top = a.Y < b.Y ? a.Y : b.Y;
                        int bottom = a.Y + a.H > b.Y + b.H ? a.Y + a.H : b.Y + b.H;
                        _freeRects[i] = new FreeRect { X = a.X, Y = top, W = a.W, H = bottom - top };
                        RemoveFreeRect(j);
                        merged = true;
                        break;
                    }
                    if (a.Y == b.Y && a.H == b.H && (a.X + a.W == b.X || b.X + b.W == a.X))
                    {
                        int left = a.X < b.X ? a.X : b.X;
                        int right = a.X + a.W > b.X + b.W ? a.X + a.W : b.X + b.W;
                        _freeRects[i] = new FreeRect { X = left, Y = a.Y, W = right - left, H = a.H };
                        RemoveFreeRect(j);
                        merged = true;
                        break;
                    }
                }
            }
        }
    }

    // 只把可移动块往更靠前的空洞里搬，目标区域本来就空闲，原地拷贝不会覆盖存活像素
    internal bool CompactImageBlocks()
    {
        bool anyMoved = false;
        for (int pass = 0; pass < 8; pass++)
        {
            bool moved = false;
            long lastKey = long.MinValue;
            for (;;)
            {
                int slot = -1;
                long nextKey = long.MaxValue;
                for (int i = 0; i < _blocks.Length; i++)
                {
                    ref readonly var b = ref _blocks[i];
                    if (!b.Alive || !b.Movable) continue;
                    long key = ((long)b.Y << 32) | (uint)b.X;
                    if (key > lastKey && key < nextKey) { nextKey = key; slot = i; }
                }
                if (slot < 0) break;
                lastKey = nextKey;

                ref var block = ref _blocks[slot];
                int best = -1;
                for (int i = 0; i < _freeRectCount; i++)
                {
                    ref readonly var r = ref _freeRects[i];
                    if (r.W < block.W || r.H < block.H) continue;
                    if (r.Y > block.Y || (r.Y == block.Y && r.X >= block.X)) continue;
                    if (best < 0
                        || r.Y < _freeRects[best].Y
                        || (r.Y == _freeRects[best].Y && r.X < _freeRects[best].X))
                        best = i;
                }
                if (best < 0) continue;

                var target = _freeRects[best];
                RemoveFreeRect(best);
                SplitFreeRect(in target, block.W, block.H);

                int srcX = block.X, srcY = block.Y;
                for (int y = 0; y < block.RectH; y++)
                {
                    int src = ((srcY + y) * _size + srcX) * 4;
                    int dst = ((target.Y + y) * _size + target.X) * 4;
                    Buffer.BlockCopy(_pixels, src, _pixels, dst, block.RectW * 4);
                }
                AddFreeRect(srcX, srcY, block.W, block.H);
                block.X = target.X;
                block.Y = target.Y;
                moved = true;
                anyMoved = true;
            }
            if (!moved) break;
        }
        if (anyMoved)
        {
            _imageCompactionCount++;
            MarkDirty(0, _reservedBottom, _size, ImageRegionHeight);
        }
        return anyMoved;
    }

    public AtlasRect Allocate(int w, int h)
    {
        if (!TryAllocate(w, h, out var rect))
            throw new InvalidOperationException("Glyph atlas full");
        return rect;
    }

    internal void ResetStyleRegion()
    {
        if (_reservedBottom <= 0) return;
        _cursorX = 0;
        _cursorY = 0;
        _rowHeight = 0;
        for (int y = 0; y < _reservedBottom; y++)
            Array.Clear(_pixels, y * _size * 4, _size * 4);
        MarkDirty(0, 0, _size, _reservedBottom);
    }

    internal void ResetIconRegion()
    {
        if (_iconStart < 0) return;
        _iconCursorX = 0;
        _iconCursorY = _iconStart;
        _iconRowHeight = 0;
        for (int y = _iconStart; y < _size; y++)
            Array.Clear(_pixels, y * _size * 4, _size * 4);
        MarkDirty(0, _iconStart, _size, _size - _iconStart);
    }

    // 图标区必须在烘任何字形之前划出
    public bool ReserveIcons(int rows)
    {
        if (rows <= 0 || _iconStart >= 0) return false;
        _iconStart = Math.Max(_reservedBottom, _size - rows);
        _iconCursorX = 0;
        _iconCursorY = _iconStart;
        _iconRowHeight = 0;
        return true;
    }

    // 图标区满了返回 false，等回卷或换 DPI 后重试
    public bool TryAllocateIcon(int w, int h, out AtlasRect rect)
    {
        rect = default;
        if (_iconStart < 0 || w <= 0 || h <= 0 || w > _size) return false;

        if (_iconCursorX + w > _size)
        {
            _iconCursorX = 0;
            _iconCursorY += _iconRowHeight + 1;
            _iconRowHeight = 0;
        }
        if (_iconCursorY + h > _size) return false;

        rect = new AtlasRect(_iconCursorX, _iconCursorY, w, h, _size, _size);
        _iconCursorX += w + 1;
        if (h > _iconRowHeight) _iconRowHeight = h;
        return true;
    }

    public void MarkGlyphEpoch()
    {
        _hasGlyphMark = true;
        _markX = _glyphCursorX;
        _markY = _glyphCursorY;
        _markRow = _glyphRowHeight;
        _pinX = _markX;
        _pinY = _markY;
        _pinRow = _markRow;

        _demandGlyphActive = _imageEnd > _reservedBottom;
        _demandGlyphUsed = false;
        _dynFreeRectCount = 0;
        _dynTopY = Math.Max(_pinY, _imageEnd);
        if (!_demandGlyphActive) return;

        int bottom = _iconStart >= 0 ? _iconStart : _size;
        int top = _dynTopY;
        if (top >= bottom) return;
        if (_pinRow > 0)
        {
            if (_pinX < _size) AddDynFreeRect(_pinX, top, _size - _pinX, _pinRow);
            top += _pinRow + 1;
        }
        if (top < bottom) AddDynFreeRect(0, top, _size, bottom - top);
    }

    public bool DemandGlyphRegionActive => _demandGlyphActive;

    public bool TryAllocateGlyph(int w, int h, out AtlasRect rect)
    {
        if (_demandGlyphActive) return TryAllocateDemandGlyph(w, h, out rect);
        return TryAllocate(w, h, out rect);
    }

    public void FreeGlyph(in AtlasRect rect)
    {
        if (!_demandGlyphActive || !rect.IsValid) return;
        if (rect.Y < _dynTopY) return;
        AddDynFreeRect(rect.X, rect.Y, PadGlyph(rect.W), PadGlyph(rect.H));
    }

    private int PadGlyph(int v) => v < _size ? v + 1 : v;

    private bool TryAllocateDemandGlyph(int w, int h, out AtlasRect rect)
    {
        rect = default;
        if (w <= 0 || h <= 0) return false;
        if (w > _size) w = _size;
        if (h > _size) h = _size;
        int padW = PadGlyph(w);
        int padH = PadGlyph(h);

        int best = -1;
        long bestArea = long.MaxValue;
        for (int i = 0; i < _dynFreeRectCount; i++)
        {
            ref readonly var r = ref _dynFreeRects[i];
            if (r.W < padW || r.H < padH) continue;
            long area = (long)r.W * r.H;
            if (area < bestArea || (area == bestArea && best >= 0
                && (r.Y < _dynFreeRects[best].Y
                    || (r.Y == _dynFreeRects[best].Y && r.X < _dynFreeRects[best].X))))
            {
                best = i;
                bestArea = area;
            }
        }
        if (best < 0) return false;

        var free = _dynFreeRects[best];
        RemoveDynFreeRect(best);
        SplitDynFreeRect(in free, padW, padH);
        rect = new AtlasRect(free.X, free.Y, w, h, _size, _size);
        _demandGlyphUsed = true;
        return true;
    }

    private void SplitDynFreeRect(in FreeRect free, int usedW, int usedH)
    {
        int remW = free.W - usedW;
        int remH = free.H - usedH;
        if (remW <= 0 && remH <= 0) return;
        if (remW > 0) AddDynFreeRect(free.X + usedW, free.Y, remW, free.H);
        if (remH > 0) AddDynFreeRect(free.X, free.Y + usedH, usedW, remH);
    }

    private void RemoveDynFreeRect(int index)
    {
        _dynFreeRectCount--;
        if (index != _dynFreeRectCount) _dynFreeRects[index] = _dynFreeRects[_dynFreeRectCount];
    }

    private void AddDynFreeRect(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return;
        if (_dynFreeRectCount >= _dynFreeRects.Length)
            Array.Resize(ref _dynFreeRects, _dynFreeRects.Length * 2);
        _dynFreeRects[_dynFreeRectCount++] = new FreeRect { X = x, Y = y, W = w, H = h };
        MergeDynFreeRects();
    }

    private void MergeDynFreeRects()
    {
        bool merged = true;
        while (merged)
        {
            merged = false;
            for (int i = 0; i < _dynFreeRectCount && !merged; i++)
            {
                for (int j = i + 1; j < _dynFreeRectCount; j++)
                {
                    var a = _dynFreeRects[i];
                    var b = _dynFreeRects[j];
                    if (a.X == b.X && a.W == b.W && (a.Y + a.H == b.Y || b.Y + b.H == a.Y))
                    {
                        int top = a.Y < b.Y ? a.Y : b.Y;
                        int bottom = a.Y + a.H > b.Y + b.H ? a.Y + a.H : b.Y + b.H;
                        _dynFreeRects[i] = new FreeRect { X = a.X, Y = top, W = a.W, H = bottom - top };
                        RemoveDynFreeRect(j);
                        merged = true;
                        break;
                    }
                    if (a.Y == b.Y && a.H == b.H && (a.X + a.W == b.X || b.X + b.W == a.X))
                    {
                        int left = a.X < b.X ? a.X : b.X;
                        int right = a.X + a.W > b.X + b.W ? a.X + a.W : b.X + b.W;
                        _dynFreeRects[i] = new FreeRect { X = left, Y = a.Y, W = right - left, H = a.H };
                        RemoveDynFreeRect(j);
                        merged = true;
                        break;
                    }
                }
            }
        }
    }

    // PinGlyphs 抬高回收下限，避免回卷覆盖图片
    public void PinGlyphs()
    {
        // 分区后图片不推进字形游标，再钉会把字形区钉死
        if (!_hasGlyphMark || _imageEnd > 0) return;
        _pinX = _glyphCursorX;
        _pinY = _glyphCursorY;
        _pinRow = _glyphRowHeight;
    }

    // 回卷时调用方必须先丢弃旧字形矩形的 GlyphTable
    public bool RewindGlyphs()
    {
        if (!_hasGlyphMark) return false;
        bool cursorMoved = _pinY != _glyphCursorY || _pinX != _glyphCursorX || _pinRow != _glyphRowHeight;
        if (!cursorMoved && !_demandGlyphUsed) return false;

        int endY = _demandGlyphActive
            ? (_iconStart >= 0 ? _iconStart : _size)
            : Math.Min(_size, _glyphCursorY + _glyphRowHeight + 1);
        int startY = Math.Max(_imageEnd > 0 ? _imageEnd : _reservedBottom, _pinY);
        for (int y = startY; y < endY; y++)
        {
            int rowStart = y * _size * 4;
            // pin 行带里 x < _pinX 的启动字形不可回收，只能清它之后的
            int from = y < _pinY + _pinRow ? Math.Clamp(_pinX, 0, _size) * 4 : 0;
            Array.Clear(_pixels, rowStart + from, _size * 4 - from);
        }
        MarkDirty(0, startY, _size, Math.Max(0, endY - startY));

        _glyphCursorX = _pinX;
        _glyphCursorY = _pinY;
        _glyphRowHeight = _pinRow;
        _demandGlyphActive = false;
        _demandGlyphUsed = false;
        _dynFreeRectCount = 0;
        return true;
    }

    public int GlyphRegionUsedHeight => _glyphCursorY + _glyphRowHeight - (_imageEnd > 0 ? _imageEnd : _reservedBottom);

    public int ImageRegionUsedHeight
    {
        get
        {
            if (_imageEnd <= _reservedBottom) return 0;
            int bottom = _reservedBottom;
            for (int i = 0; i < _blocks.Length; i++)
            {
                ref readonly var b = ref _blocks[i];
                if (b.Alive && b.Y + b.RectH > bottom) bottom = b.Y + b.RectH;
            }
            return bottom - _reservedBottom;
        }
    }

    // 图集满时降级为缺失，不抛异常拖垮宿主
    public bool TryAllocate(int w, int h, out AtlasRect rect)
    {
        rect = default;
        if (w <= 0 || h <= 0) return false;
        if (w > _size) w = _size;
        if (h > _size) h = _size;

        int startY = _imageEnd > 0 ? _imageEnd : _reservedBottom;
        if (_glyphCursorY < startY) _glyphCursorY = startY;

        if (_glyphCursorX + w > _size)
        {
            _glyphCursorX = 0;
            _glyphCursorY += _glyphRowHeight + 1;
            _glyphRowHeight = 0;
        }
        if (_glyphCursorY + h > (_iconStart >= 0 ? _iconStart : _size)) return false;

        rect = new AtlasRect(_glyphCursorX, _glyphCursorY, w, h, _size, _size);
        _glyphCursorX += w + 1;
        if (h > _glyphRowHeight) _glyphRowHeight = h;
        return true;
    }

    // RGBA8888 小端内存是 ABGR，按 RGBA 写会显示成蓝色
    public void Blit(in AtlasRect dst, ReadOnlySpan<byte> rgba, int srcW, int srcH)
    {
        int copyW = Math.Min(srcW, dst.W);
        int copyH = Math.Min(srcH, dst.H);
        for (int y = 0; y < copyH; y++)
        {
            int dstRow = ((dst.Y + y) * _size + dst.X) * 4;
            int srcRow = y * srcW * 4;
            int copy = copyW * 4;
            rgba.Slice(srcRow, copy).CopyTo(_pixels.AsSpan(dstRow, copy));
        }
        MarkDirty(dst.X, dst.Y, copyW, copyH);
    }

    public void FillSolid(in AtlasRect dst, byte r, byte g, byte b, byte a)
    {
        for (int y = 0; y < dst.H; y++)
        {
            int row = ((dst.Y + y) * _size + dst.X) * 4;
            for (int x = 0; x < dst.W; x++)
            {
                int o = row + x * 4;
                _pixels[o + 0] = a;
                _pixels[o + 1] = b;
                _pixels[o + 2] = g;
                _pixels[o + 3] = r;
            }
        }
        MarkDirty(dst.X, dst.Y, dst.W, dst.H);
    }




    public void DumpAlpha(int x0, int y0, int w, int h)
    {
        Console.WriteLine($"[Alpha] ({x0},{y0}) {w}x{h}");
        for (int y = 0; y < h; y++)
        {
            var line = new System.Text.StringBuilder("  ");
            for (int x = 0; x < w; x++)
            {
                int o = ((y0 + y) * _size + (x0 + x)) * 4;
                byte a = _pixels[o];
                line.Append(a > 200 ? '#' : a > 100 ? '+' : a > 30 ? '.' : ' ');
            }
            Console.WriteLine(line.ToString());
        }
    }

    public void Upload()
    {
        if (!Dirty || _texture.IsNull) return;

        // 一条行带一次上传，整行宽
        for (int i = 0; i < _dirtyBandCount; i++)
        {
            int y = _dirtyBands[i * 2], h = _dirtyBands[i * 2 + 1] - y;
            if (h <= 0) continue;

            _backend.UpdateTexture(_texture, 0, y, _size, h, _pixels.AsSpan(y * _size * 4), _size * 4);

            UploadCount++;
            UploadedBytes += (long)_size * h * 4;
            if (y == 0 && h == _size) FullUploads++;
            else PartialUploads++;
        }
        ClearDirty();
    }

    private void ClearDirty()
    {
        Dirty = false;
        _dirtyBandCount = 0;
    }


    public void Dispose()
    {
        if (!_texture.IsNull) { _backend.DestroyTexture(_texture); _texture = TextureHandle.Null; }
    }
}
