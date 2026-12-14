using System;
using System.IO;
using System.IO.Compression;
using Spica.Abstractions;
using Spica.Render;

using Spica.Runtime;
namespace Spica.Render;

public sealed class PngImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Rgba { get; }

    private PngImage(int width, int height, byte[] rgba)
    {
        Width = width;
        Height = height;
        Rgba = rgba;
    }

    public static PngImage Load(string path)
    {
        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);
        byte[] sig = br.ReadBytes(8);
        if (sig.Length != 8 || sig[0] != 0x89 || sig[1] != (byte)'P' || sig[2] != (byte)'N' ||
            sig[3] != (byte)'G' || sig[4] != 0x0D || sig[5] != 0x0A || sig[6] != 0x1A || sig[7] != 0x0A)
            throw new InvalidDataException("Not a PNG file: " + path);

        int width = 0, height = 0, bitDepth = 0, colorType = 0;
        var idat = new MemoryStream();
        while (fs.Position < fs.Length)
        {
            uint lenBE = br.ReadUInt32();
            int len = (int)((lenBE >> 24) | (lenBE << 24) |
                            ((lenBE & 0x0000FF00) << 8) | ((lenBE & 0x00FF0000) >> 8));
            string type = System.Text.Encoding.ASCII.GetString(br.ReadBytes(4));
            byte[] data = br.ReadBytes(len);
            br.ReadUInt32();

            if (type == "IHDR" && data.Length >= 13)
            {
                width = ReadBE32(data, 0);
                height = ReadBE32(data, 4);
                bitDepth = data[8];
                colorType = data[9];
                if (data[12] != 0) throw new InvalidDataException("Interlaced PNG is not supported");
            }
            else if (type == "IDAT")
            {
                idat.Write(data, 0, data.Length);
            }
            else if (type == "IEND")
            {
                break;
            }
        }

        if (width <= 0 || height <= 0) throw new InvalidDataException("Missing IHDR");
        if (bitDepth != 8) throw new InvalidDataException("Only 8-bit PNG is supported");
        if (colorType != 6) throw new InvalidDataException("Only RGBA PNG is supported");

        byte[] compressed = idat.ToArray();
        byte[] raw;
        using (var z = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress))
        using (var dst = new MemoryStream(width * height * 4 + height))
        {
            z.CopyTo(dst);
            raw = dst.ToArray();
        }

        int stride = width * 4;
        var rgba = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            int src = y * (stride + 1) + 1;
            int dst = y * stride;
            for (int x = 0; x < stride; x++)
            {
                byte value = raw[src + x];
                byte a = x >= 4 ? rgba[dst + x - 4] : (byte)0;
                byte b = y > 0 ? rgba[dst - stride + x] : (byte)0;
                byte c = (x >= 4 && y > 0) ? rgba[dst - stride + x - 4] : (byte)0;
                rgba[dst + x] = filter switch
                {
                    0 => value,
                    1 => (byte)(value + a),
                    2 => (byte)(value + b),
                    3 => (byte)(value + ((a + b) >> 1)),
                    4 => (byte)(value + Paeth(a, b, c)),
                    _ => value,
                };
            }
        }

        // PNG 是 RGBA，Atlas.Blit 期望小端 ABGR，加载时转换一次
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte r = rgba[i], g = rgba[i + 1], b = rgba[i + 2], a = rgba[i + 3];
            rgba[i] = a; rgba[i + 1] = b; rgba[i + 2] = g; rgba[i + 3] = r;
        }

        var image = new PngImage(width, height, rgba);
        return image;
    }

    public void RoundCorners(float radius)
    {
        float r = Math.Clamp(radius, 0f, MathF.Min(Width, Height) * 0.5f);
        if (r <= 0f) return;
        float cx0 = r, cy0 = r, cx1 = Width - r, cy1 = Height - r;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float dx, dy;
                if (x < cx0 && y < cy0) { dx = x - cx0; dy = y - cy0; }
                else if (x > cx1 && y < cy0) { dx = x - cx1; dy = y - cy0; }
                else if (x < cx0 && y > cy1) { dx = x - cx0; dy = y - cy1; }
                else if (x > cx1 && y > cy1) { dx = x - cx1; dy = y - cy1; }
                else continue;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                float cover = Math.Clamp(r - dist + 0.5f, 0f, 1f);
                int o = (y * Width + x) * 4;
                Rgba[o] = (byte)(Rgba[o] * cover);
            }
        }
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

    private static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static int ReadBE32(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}

public sealed class ImageAtlas
{
    private readonly Atlas _atlas;
    private readonly System.Collections.Generic.Dictionary<string, AtlasRect> _rects = new(StringComparer.Ordinal);

    // 圆角变体单独缓存，拼 key 每帧每次贴图都会分配 string
    private readonly System.Collections.Generic.Dictionary<(string Name, int Radius), AtlasRect> _rounded = new();
    private static bool _fullReported;

    public ImageAtlas(Atlas atlas)
    {
        _atlas = atlas;
    }

    public int UsedHeight => _atlas.ImageRegionUsedHeight;

    public void Clear()
    {
        _rects.Clear();
        _rounded.Clear();
    }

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
        if (_rects.TryGetValue(name, out var existing)) return existing;
        if (!_atlas.TryAllocateImage(img.Width, img.Height, out var rect))
        {
            ReportFull(name, img.Width, img.Height);
            return null;
        }
        _atlas.Blit(rect, img.Rgba, img.Width, img.Height);
        _atlas.PinGlyphs();
        _rects[name] = rect;
        return rect;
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
        if (_rounded.TryGetValue(key, out var existing)) return existing;
        img.RoundCorners(radius * 0.5f);
        if (!_atlas.TryAllocateImage(img.Width, img.Height, out var rect))
        {
            ReportFull(name, img.Width, img.Height);
            return null;
        }
        _atlas.Blit(rect, img.Rgba, img.Width, img.Height);
        _atlas.PinGlyphs();
        _rounded[key] = rect;
        return rect;
    }

    private static void ReportFull(string name, int width, int height)
    {
        if (_fullReported) return;
        _fullReported = true;
        Console.WriteLine($"[ImageAtlas] image region full; {name} ({width}x{height}) and later images will be missing.");
    }
}

