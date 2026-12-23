using System;
using System.IO;
using Spica.Abstractions;
using Spica.Render;
using StbImageSharp;

using Spica.Runtime;
namespace Spica.Render;

public sealed class PngImage
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>图集上传用的像素缓冲，小端机器上的字节顺序是 A,B,G,R；取色请用 Pixel/ToRgba</summary>
    public byte[] Rgba { get; }

    private PngImage(int width, int height, byte[] rgba)
    {
        Width = width;
        Height = height;
        Rgba = rgba;
    }

    /// <summary>从标准 R,G,B,A 顺序的像素创建（内部转成图集缓冲顺序）</summary>
    public static PngImage FromRgba(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (rgba.Length != width * height * 4) throw new ArgumentException("rgba length mismatch", nameof(rgba));
        var pixels = new byte[rgba.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            pixels[i] = rgba[i + 3];
            pixels[i + 1] = rgba[i + 2];
            pixels[i + 2] = rgba[i + 1];
            pixels[i + 3] = rgba[i];
        }
        return new PngImage(width, height, pixels);
    }

    public Color Pixel(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            throw new ArgumentOutOfRangeException(nameof(x));
        int o = (y * Width + x) * 4;
        return new Color(Rgba[o + 3], Rgba[o + 2], Rgba[o + 1], Rgba[o]);
    }

    public byte[] ToRgba()
    {
        var pixels = new byte[Rgba.Length];
        for (int i = 0; i < Rgba.Length; i += 4)
        {
            pixels[i] = Rgba[i + 3];
            pixels[i + 1] = Rgba[i + 2];
            pixels[i + 2] = Rgba[i + 1];
            pixels[i + 3] = Rgba[i];
        }
        return pixels;
    }

    /// <summary>按真实 R,G,B 聚类出两个主色：Top 较亮、Bottom 较暗，都已拉高饱和度</summary>
    public (Color Top, Color Bottom) DominantColors(int sampleGrid = 24, int iterations = 6)
        => ImagePalette.DominantColors(Rgba, Width, Height, sampleGrid, iterations);

    public static PngImage Load(string path) => Load(File.ReadAllBytes(path), path);

    public static PngImage Load(byte[] data, string? name = null)
    {
        string label = name ?? "memory";
        if (data.Length < 8 || data[0] != 0x89 || data[1] != (byte)'P' || data[2] != (byte)'N' ||
            data[3] != (byte)'G' || data[4] != 0x0D || data[5] != 0x0A || data[6] != 0x1A || data[7] != 0x0A)
            throw new InvalidDataException("Not a PNG file: " + label);

        ImageResult decoded;
        try
        {
            decoded = ImageResult.FromMemory(data, ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("Invalid PNG file: " + label, ex);
        }
        if (decoded.Width <= 0 || decoded.Height <= 0 || decoded.Data is null)
            throw new InvalidDataException("Invalid PNG file: " + label);
        int length = decoded.Width * decoded.Height * 4;
        if (decoded.Data.Length < length)
            throw new InvalidDataException("Invalid PNG file: " + label);

        // PNG 是 RGBA，Atlas.Blit 期望小端 ABGR，加载时转换一次
        var rgba = new byte[length];
        for (int i = 0; i < length; i += 4)
        {
            rgba[i] = decoded.Data[i + 3];
            rgba[i + 1] = decoded.Data[i + 2];
            rgba[i + 2] = decoded.Data[i + 1];
            rgba[i + 3] = decoded.Data[i];
        }
        return new PngImage(decoded.Width, decoded.Height, rgba);
    }

    public static PngImage Load(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Load(memory.ToArray());
    }

    public void RoundCorners(float radius)
    {
        float r = Math.Clamp(radius, 0f, MathF.Min(Width, Height) * 0.5f);
        if (r <= 0f || Width <= 0 || Height <= 0) return;
        ImagePalette.RoundCorners(Rgba, Width, Height, r / MathF.Min(Width, Height));
    }

    public PngImage CornerMasked(float ratio)
    {
        var copy = new byte[Rgba.Length];
        Buffer.BlockCopy(Rgba, 0, copy, 0, Rgba.Length);
        ImagePalette.RoundCorners(copy, Width, Height, ratio);
        return new PngImage(Width, Height, copy);
    }

    public PngImage Blurred(float radius)
    {
        var copy = new byte[Rgba.Length];
        Buffer.BlockCopy(Rgba, 0, copy, 0, Rgba.Length);
        ImagePalette.Blur(copy, Width, Height, radius);
        return new PngImage(Width, Height, copy);
    }

    public PngImage CropCenter(int w, int h)
    {
        w = Math.Min(w, Width);
        h = Math.Min(h, Height);
        if (w == Width && h == Height) return this;

        int x0 = (Width - w) / 2, y0 = (Height - h) / 2;
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            Buffer.BlockCopy(Rgba, ((y0 + y) * Width + x0) * 4, rgba, y * w * 4, w * 4);
        return new PngImage(w, h, rgba);
    }
}

public sealed class ImageAtlas
{
    private struct Entry
    {
        public AtlasRect Rect;
        public int BlockId;
        public long LastUsed;
        public long Bytes;
    }

    private readonly Atlas _atlas;
    private readonly System.Collections.Generic.Dictionary<string, Entry> _rects = new(StringComparer.Ordinal);

    // 圆角变体单独缓存，拼 key 每帧每次贴图都会分配 string
    private readonly System.Collections.Generic.Dictionary<(string Name, int Radius), Entry> _rounded = new();
    private readonly System.Collections.Generic.Dictionary<string, float> _roundedRatio = new(StringComparer.Ordinal);
    private static bool _fullReported;
    private long _tick;
    private long _bytes;
    private long _budgetOverride;

    public ImageAtlas(Atlas atlas)
    {
        _atlas = atlas;
    }

    public long Evictions { get; private set; }

    public long UsedBytes => _bytes;

    public int BudgetBytes
    {
        get => (int)Math.Min(int.MaxValue, EffectiveBudget);
        set
        {
            _budgetOverride = Math.Max(0, value);
            Trim();
        }
    }

    private long EffectiveBudget
        => _budgetOverride > 0 ? _budgetOverride : _atlas.ImageRegionCapacityBytes;

    public int UsedHeight => _atlas.ImageRegionUsedHeight;

    public void Clear()
    {
        _rects.Clear();
        _rounded.Clear();
        _roundedRatio.Clear();
        _bytes = 0;
    }

    /// <summary>圆角贴图烘进去的圆角半径占短边比例；没加载过返回 0</summary>
    public float RoundedRatio(string name)
        => _roundedRatio.TryGetValue(name, out float ratio) ? ratio : 0f;

    // 图片区回卷后调用方必须丢掉手里的矩形
    public void Rewind()
    {
        _atlas.RewindImages();
        Clear();
    }

    public AtlasRect? Load(string name, string path)
    {
        try { return Load(name, PngImage.Load(path)); }
        catch (Exception ex)
        {
            Console.WriteLine($"[ImageAtlas] failed to load {name} from {path}: {ex.Message}");
            return null;
        }
    }

    public AtlasRect? Load(string name, PngImage img)
    {
        if (_rects.TryGetValue(name, out var existing))
        {
            existing.LastUsed = ++_tick;
            _rects[name] = existing;
            return existing.Rect;
        }
        if (!TryBlit(img.Width, img.Height, img.Rgba, out var entry))
        {
            ReportFull(name, img.Width, img.Height);
            return null;
        }
        entry.LastUsed = ++_tick;
        _rects[name] = entry;
        return entry.Rect;
    }

    public AtlasRect? LoadRounded(string name, string path, float sourceRadius)
    {
        try { return LoadRounded(name, PngImage.Load(path), sourceRadius); }
        catch (Exception ex)
        {
            Console.WriteLine($"[ImageAtlas] failed to load rounded {name}: {ex.Message}");
            return null;
        }
    }

    public AtlasRect? LoadRounded(string name, PngImage img, float sourceRadius)
    {
        int radius = (int)MathF.Round(sourceRadius * 2f);
        var key = (name, radius);
        if (_rounded.TryGetValue(key, out var existing))
        {
            existing.LastUsed = ++_tick;
            _rounded[key] = existing;
            return existing.Rect;
        }
        float shortSide = MathF.Min(img.Width, img.Height);
        float cornerRadius = radius * 0.5f;
        var pixels = img.Rgba;
        if (shortSide > 0f && cornerRadius > 0f)
            pixels = img.CornerMasked(cornerRadius / shortSide).Rgba;
        if (!TryBlit(img.Width, img.Height, pixels, out var entry))
        {
            ReportFull(name, img.Width, img.Height);
            return null;
        }
        entry.LastUsed = ++_tick;
        _rounded[key] = entry;
        if (shortSide > 0f) _roundedRatio[name] = cornerRadius / shortSide;
        return entry.Rect;
    }

    private bool TryBlit(int w, int h, byte[] rgba, out Entry entry)
    {
        entry = default;
        long bytes = (long)w * h * 4;
        bool hasRegion = _atlas.ImageRegionCapacityBytes > 0;
        for (;;)
        {
            if (hasRegion && _bytes + bytes > EffectiveBudget)
            {
                if (!EvictOldest()) return false;
                continue;
            }
            if (hasRegion)
            {
                int block = _atlas.AllocateImageBlock(w, h, movable: false, out var rect);
                if (block < 0)
                {
                    if (!EvictOldest()) return false;
                    continue;
                }
                _atlas.Blit(rect, rgba, w, h);
                _atlas.PinGlyphs();
                entry = new Entry { Rect = rect, BlockId = block, Bytes = bytes };
                _bytes += bytes;
                return true;
            }

            if (!_atlas.TryAllocateImage(w, h, out var legacyRect)) return false;
            _atlas.Blit(legacyRect, rgba, w, h);
            _atlas.PinGlyphs();
            entry = new Entry { Rect = legacyRect, BlockId = -1, Bytes = bytes };
            _bytes += bytes;
            return true;
        }
    }

    private void Trim()
    {
        while (_bytes > EffectiveBudget && EvictOldest()) { }
    }

    private bool EvictOldest()
    {
        bool found = false;
        bool isRounded = false;
        long oldest = long.MaxValue;
        string? name = null;
        (string Name, int Radius) roundedKey = default;

        foreach (var pair in _rects)
        {
            if (pair.Value.BlockId < 0) continue;
            if (pair.Value.LastUsed < oldest)
            {
                oldest = pair.Value.LastUsed;
                name = pair.Key;
                found = true;
                isRounded = false;
            }
        }
        foreach (var pair in _rounded)
        {
            if (pair.Value.BlockId < 0) continue;
            if (pair.Value.LastUsed < oldest)
            {
                oldest = pair.Value.LastUsed;
                roundedKey = pair.Key;
                found = true;
                isRounded = true;
            }
        }
        if (!found) return false;

        Entry victim;
        if (isRounded) victim = _rounded[roundedKey];
        else victim = _rects[name!];
        if (victim.BlockId >= 0) _atlas.FreeImageBlock(victim.BlockId);
        _bytes -= victim.Bytes;
        if (isRounded) _rounded.Remove(roundedKey);
        else _rects.Remove(name!);
        Evictions++;
        return true;
    }

    private static void ReportFull(string name, int width, int height)
    {
        if (_fullReported) return;
        _fullReported = true;
        Console.WriteLine($"[ImageAtlas] image region full; {name} ({width}x{height}) and later images will be missing.");
    }
}

