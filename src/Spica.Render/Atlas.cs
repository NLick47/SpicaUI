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
    private int _imageCursorX;
    private int _imageCursorY;
    private int _imageRowHeight;

    private int _iconStart = -1;
    private int _iconCursorX;
    private int _iconCursorY;
    private int _iconRowHeight;

    // 图片等非字形分配通过 PinGlyphs 抬高回收下限
    private bool _hasGlyphMark;
    private int _markX, _markY, _markRow;
    private int _pinX, _pinY, _pinRow;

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
        _imageCursorX = 0;
        _imageCursorY = _reservedBottom;
        _imageRowHeight = 0;
    }

    // 图片区满了返回 false，调用方可回卷或放弃
    public bool TryAllocateImage(int w, int h, out AtlasRect rect)
    {
        if (_imageEnd == 0) return TryAllocate(w, h, out rect);

        rect = default;
        if (w <= 0 || h <= 0) return false;
        if (w > _size) w = _size;

        if (_imageCursorX + w > _size)
        {
            _imageCursorX = 0;
            _imageCursorY += _imageRowHeight + 1;
            _imageRowHeight = 0;
        }
        if (_imageCursorY + h > _imageEnd) return false;

        rect = new AtlasRect(_imageCursorX, _imageCursorY, w, h, _size, _size);
        _imageCursorX += w + 1;
        if (h > _imageRowHeight) _imageRowHeight = h;
        return true;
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
        if (_pinY == _glyphCursorY && _pinX == _glyphCursorX && _pinRow == _glyphRowHeight) return false;

        int endY = Math.Min(_size, _glyphCursorY + _glyphRowHeight + 1);
        int startY = Math.Max(_imageEnd > 0 ? _imageEnd : _reservedBottom, _pinY);
        for (int y = startY; y < endY; y++)
        {
            int rowStart = y * _size * 4;
            // pin 行带里 x < _pinX 的启动字形不可回收，只能清它之后的
            int from = y < _pinY + _pinRow ? _pinX * 4 : 0;
            Array.Clear(_pixels, rowStart + from, _size * 4 - from);
        }
        MarkDirty(0, startY, _size, Math.Max(0, endY - startY));

        _glyphCursorX = _pinX;
        _glyphCursorY = _pinY;
        _glyphRowHeight = _pinRow;
        return true;
    }

    public int GlyphRegionUsedHeight => _glyphCursorY + _glyphRowHeight - (_imageEnd > 0 ? _imageEnd : _reservedBottom);

    public int ImageRegionUsedHeight => _imageEnd > 0 ? _imageCursorY + _imageRowHeight - _reservedBottom : 0;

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
