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
    {
        int n = Math.Clamp(sampleGrid, 2, 64);
        int count = n * n;
        float[] px = new float[count * 3];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int sx = Math.Min(Width - 1, (x * 2 + 1) * Width / (n * 2));
                int sy = Math.Min(Height - 1, (y * 2 + 1) * Height / (n * 2));
                int o = (sy * Width + sx) * 4;
                int d = (y * n + x) * 3;
                px[d] = Rgba[o + 3];
                px[d + 1] = Rgba[o + 2];
                px[d + 2] = Rgba[o + 1];
            }
        }

        float[] center = new float[6];
        Array.Copy(px, center, 3);
        int far = 0;
        float farD = -1f;
        for (int i = 0; i < count; i++)
        {
            float dr = px[i * 3] - center[0], dg = px[i * 3 + 1] - center[1], db = px[i * 3 + 2] - center[2];
            float d = dr * dr + dg * dg + db * db;
            if (d > farD) { farD = d; far = i; }
        }
        center[3] = px[far * 3];
        center[4] = px[far * 3 + 1];
        center[5] = px[far * 3 + 2];

        float[] sum = new float[6];
        int[] hits = new int[2];
        for (int iter = 0; iter < iterations; iter++)
        {
            Array.Clear(sum);
            Array.Clear(hits);
            for (int i = 0; i < count; i++)
            {
                float dr0 = px[i * 3] - center[0], dg0 = px[i * 3 + 1] - center[1], db0 = px[i * 3 + 2] - center[2];
                float dr1 = px[i * 3] - center[3], dg1 = px[i * 3 + 1] - center[4], db1 = px[i * 3 + 2] - center[5];
                int k = dr0 * dr0 + dg0 * dg0 + db0 * db0 <= dr1 * dr1 + dg1 * dg1 + db1 * db1 ? 0 : 1;
                sum[k * 3] += px[i * 3];
                sum[k * 3 + 1] += px[i * 3 + 1];
                sum[k * 3 + 2] += px[i * 3 + 2];
                hits[k]++;
            }
            for (int k = 0; k < 2; k++)
            {
                if (hits[k] == 0) continue;
                center[k * 3] = sum[k * 3] / hits[k];
                center[k * 3 + 1] = sum[k * 3 + 1] / hits[k];
                center[k * 3 + 2] = sum[k * 3 + 2] / hits[k];
            }
        }

        Color a = Vivid(center[0], center[1], center[2]);
        Color b = Vivid(center[3], center[4], center[5]);
        return Luma(a) >= Luma(b) ? (a, b) : (b, a);
    }

    private static Color Vivid(float r, float g, float b)
    {
        float mean = (r + g + b) / 3f;
        return new Color(
            (byte)Math.Clamp(mean + (r - mean) * 1.5f, 0f, 255f),
            (byte)Math.Clamp(mean + (g - mean) * 1.5f, 0f, 255f),
            (byte)Math.Clamp(mean + (b - mean) * 1.5f, 0f, 255f));
    }

    private static float Luma(in Color c) => c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;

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
    private readonly System.Collections.Generic.Dictionary<string, float> _roundedRatio = new(StringComparer.Ordinal);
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
        _roundedRatio.Clear();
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
        float shortSide = MathF.Min(img.Width, img.Height);
        if (shortSide > 0f) _roundedRatio[name] = radius * 0.5f / shortSide;
        return rect;
    }

    private static void ReportFull(string name, int width, int height)
    {
        if (_fullReported) return;
        _fullReported = true;
        Console.WriteLine($"[ImageAtlas] image region full; {name} ({width}x{height}) and later images will be missing.");
    }
}

