using System;
using System.Collections.Generic;
using Spica.Abstractions;

namespace Spica.Render;

public sealed class IconAtlas : IIconAtlas
{
    public const int MaxPixels = 256;

    private readonly Atlas _atlas;
    private readonly Dictionary<int, AtlasRect> _rects = new();
    private byte[] _mask = new byte[64 * 64];
    private byte[] _rgba = new byte[66 * 66 * 4];

    public IconAtlas(Atlas atlas) => _atlas = atlas;

    public int Count => _rects.Count;

    // DPI 变了丢掉缓存，下次按新尺寸重烘
    public void Clear() => _rects.Clear();

    public bool TryGet(IconId id, int pixels, out AtlasRect rect)
    {
        pixels = Math.Clamp(pixels, 4, MaxPixels);
        int key = ((int)id << 16) | pixels;
        if (_rects.TryGetValue(key, out rect)) return true;

        // 四周留透明边，线性采样不会串进邻居图标
        int size = pixels + 2;
        if (!_atlas.TryAllocateIcon(size, size, out rect)) return false;

        int maskLen = pixels * pixels;
        if (_mask.Length < maskLen) _mask = new byte[maskLen];
        IconGeometry.Rasterize(id, pixels, _mask.AsSpan(0, maskLen));

        int rgbaLen = size * size * 4;
        if (_rgba.Length < rgbaLen) _rgba = new byte[rgbaLen];
        Array.Clear(_rgba, 0, rgbaLen);
        for (int y = 0; y < pixels; y++)
        {
            int row = ((y + 1) * size + 1) * 4;
            for (int x = 0; x < pixels; x++)
            {
                int o = row + x * 4;
                _rgba[o + 0] = _mask[y * pixels + x];
                _rgba[o + 1] = 255;
                _rgba[o + 2] = 255;
                _rgba[o + 3] = 255;
            }
        }
        _atlas.Blit(rect, _rgba.AsSpan(0, rgbaLen), size, size);

        _rects[key] = rect;
        return true;
    }
}
