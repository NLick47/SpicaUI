using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using Spica.Abstractions;
using Spica.Render;

namespace Spica.Tests;

internal static partial class Program
{
    private sealed class FakeBackend : IRenderBackend
    {
        public int DestroyedTextures;
        public int Updates;

        public BackendCaps Caps => BackendCaps.Standard;
        public string Name => "fake";
        public string? LastError => null;
        public bool SupportsStencil => false;
        public bool SupportsShaderBlur => false;

        public TextureHandle CreateTexture(int width, int height, bool renderTarget = false)
            => new(new IntPtr(1));

        public void DestroyTexture(TextureHandle texture) => DestroyedTextures++;

        public void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
            ReadOnlySpan<byte> pixels, int pitch) => Updates++;

        public bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
            ReadOnlySpan<int> indices, Rect? clip) => true;

        public void BeginFrame(in Color clear) { }
        public void EndFrame() { }

        public bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height)
        {
            width = 0;
            height = 0;
            return false;
        }

        public bool Capture(string path, int width, int height) => false;
        public void Dispose() { }
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte v in a) crc = CrcTable[(crc ^ v) & 0xFF] ^ (crc >> 8);
        foreach (byte v in b) crc = CrcTable[(crc ^ v) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    private static void WriteBE32(Stream s, uint v)
    {
        s.WriteByte((byte)(v >> 24));
        s.WriteByte((byte)(v >> 16));
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)v);
    }

    private static void WritePngChunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> t = stackalloc byte[4];
        for (int i = 0; i < 4; i++) t[i] = (byte)type[i];
        WriteBE32(s, (uint)data.Length);
        s.Write(t);
        s.Write(data);
        WriteBE32(s, Crc32(t, data));
    }

    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static void WritePng(string path, int width, int height, byte[] rgba,
        bool cycleFilters = false, int idatSplit = 0)
    {
        int stride = width * 4;
        byte[] raw = new byte[(stride + 1) * height];
        for (int y = 0; y < height; y++)
        {
            int filter = cycleFilters ? y % 5 : 0;
            int dst = y * (stride + 1);
            raw[dst] = (byte)filter;
            for (int x = 0; x < stride; x++)
            {
                byte orig = rgba[y * stride + x];
                byte a = x >= 4 ? rgba[y * stride + x - 4] : (byte)0;
                byte b = y > 0 ? rgba[(y - 1) * stride + x] : (byte)0;
                byte c = x >= 4 && y > 0 ? rgba[(y - 1) * stride + x - 4] : (byte)0;
                byte pred = filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (byte)((a + b) >> 1),
                    4 => PaethPredictor(a, b, c),
                    _ => 0,
                };
                raw[dst + 1 + x] = (byte)(orig - pred);
            }
        }

        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                z.Write(raw, 0, raw.Length);
            compressed = ms.ToArray();
        }

        using var fs = File.Create(path);
        fs.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A });
        Span<byte> ihdr = stackalloc byte[13];
        ihdr[0] = (byte)(width >> 24); ihdr[1] = (byte)(width >> 16);
        ihdr[2] = (byte)(width >> 8); ihdr[3] = (byte)width;
        ihdr[4] = (byte)(height >> 24); ihdr[5] = (byte)(height >> 16);
        ihdr[6] = (byte)(height >> 8); ihdr[7] = (byte)height;
        ihdr[8] = 8;
        ihdr[9] = 6;
        WritePngChunk(fs, "IHDR", ihdr);
        if (idatSplit > 0 && idatSplit < compressed.Length)
        {
            WritePngChunk(fs, "IDAT", compressed.AsSpan(0, idatSplit));
            WritePngChunk(fs, "IDAT", compressed.AsSpan(idatSplit));
        }
        else
        {
            WritePngChunk(fs, "IDAT", compressed);
        }
        WritePngChunk(fs, "IEND", ReadOnlySpan<byte>.Empty);
    }

    private static byte[] SolidRgba(int w, int h, byte r, byte g, byte b, byte a = 255)
    {
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            px[i * 4] = r;
            px[i * 4 + 1] = g;
            px[i * 4 + 2] = b;
            px[i * 4 + 3] = a;
        }
        return px;
    }

    private static byte[] ReadAtlasRgba(Atlas atlas, AtlasRect rect)
    {
        var pixels = atlas.Pixels;
        var rgba = new byte[rect.W * rect.H * 4];
        for (int y = 0; y < rect.H; y++)
        {
            for (int x = 0; x < rect.W; x++)
            {
                int o = ((rect.Y + y) * atlas.Size + rect.X + x) * 4;
                int d = (y * rect.W + x) * 4;
                rgba[d] = pixels[o + 3];
                rgba[d + 1] = pixels[o + 2];
                rgba[d + 2] = pixels[o + 1];
                rgba[d + 3] = pixels[o];
            }
        }
        return rgba;
    }

    private static bool BytesEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static void ImageStoreChecks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "spica-image-store-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            DecoderChecks(dir);
            PngFormatChecks(dir);
            JpegDecoderChecks(dir);
            AllocatorChecks(dir);
            AllocatorStressChecks();
            StoreBudgetChecks(dir);
            StoreUploadAndLifecycleChecks(dir);
            StaleBlockIdChecks(dir);
            StoreAsyncChecks(dir);
            StorePauseAndHotSetChecks(dir);
            StoreSteadyAllocChecks(dir);
            SharedDecodeCacheChecks(dir);
            LegacyImageAtlasBudgetChecks(dir);
            DemandGlyphAllocatorChecks();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void DecoderChecks(string dir)
    {
        const int w = 12, h = 8;
        var source = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                source[o] = (byte)(x * 19 + 3);
                source[o + 1] = (byte)(y * 29 + 5);
                source[o + 2] = (byte)((x + y) * 11 + 7);
                source[o + 3] = 255;
            }
        }
        string filterPath = Path.Combine(dir, "filters.png");
        WritePng(filterPath, w, h, source, cycleFilters: true, idatSplit: 17);

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(48);
        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var handle = store.Request("gradient", filterPath, w, h, ImageFit.Contain);
            Check("image store returns valid handle", handle.IsValid);
            Check("new handle starts pending", store.State(handle) == ImageState.Pending);
            store.BeginFrame(1);
            bool ready = store.TryGet(handle, out var rect);
            Check("decoded PNG becomes ready", ready && store.State(handle) == ImageState.Ready,
                $"state={store.State(handle)}");
            Check("decoded PNG keeps source dimensions", rect.W == w && rect.H == h, $"{rect.W}x{rect.H}");
            var got = ReadAtlasRgba(atlas, rect);
            int diffAt = -1;
            for (int i = 0; i < Math.Min(got.Length, source.Length); i++)
                if (got[i] != source[i]) { diffAt = i; break; }
            string diffDetail = diffAt < 0 ? "same" :
                $"at {diffAt} got={got[diffAt]} want={source[diffAt]} gotPx=({got[diffAt / 4 * 4]},{got[diffAt / 4 * 4 + 1]},{got[diffAt / 4 * 4 + 2]},{got[diffAt / 4 * 4 + 3]}) wantPx=({source[diffAt / 4 * 4]},{source[diffAt / 4 * 4 + 1]},{source[diffAt / 4 * 4 + 2]},{source[diffAt / 4 * 4 + 3]})";
            Check("PNG unfilter matches source pixels (all filters + split IDAT)", diffAt < 0, diffDetail);
            Check("palette computed during decode", store.TryGetPalette(handle, out _, out _));
        }

        string tonePath = Path.Combine(dir, "tone.png");
        var tone = new byte[16 * 16 * 4];
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int o = (y * 16 + x) * 4;
                if (x < 8) { tone[o] = 240; tone[o + 1] = 50; tone[o + 2] = 40; }
                else { tone[o] = 30; tone[o + 1] = 70; tone[o + 2] = 230; }
                tone[o + 3] = 255;
            }
        }
        WritePng(tonePath, 16, 16, tone);

        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var handle = store.Request("tone", tonePath, 16, 16, ImageFit.Cover);
            store.BeginFrame(1);
            Check("tone image ready", store.TryGet(handle, out _));
            bool palette = store.TryGetPalette(handle, out var top, out var bottom);
            bool hasRed = top.R > 180 || bottom.R > 180;
            bool hasBlue = top.B > 180 || bottom.B > 180;
            Check("decoded palette separates two-tone image", palette && hasRed && hasBlue, $"{top}/{bottom}");
        }

        string halfPath = Path.Combine(dir, "halves.png");
        var halves = new byte[8 * 8 * 4];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int o = (y * 8 + x) * 4;
                if (y < 4) { halves[o] = 240; halves[o + 1] = 10; halves[o + 2] = 10; }
                else { halves[o] = 10; halves[o + 1] = 10; halves[o + 2] = 240; }
                halves[o + 3] = 255;
            }
        }
        WritePng(halfPath, 8, 8, halves);

        string widePath = Path.Combine(dir, "wide.png");
        WritePng(widePath, 8, 4, SolidRgba(8, 4, 90, 180, 60));

        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var h1 = store.Request("cover", halfPath, 4, 4, ImageFit.Cover);
            store.BeginFrame(1);
            bool ok1 = store.TryGet(h1, out var r1);
            var got = ReadAtlasRgba(atlas, r1);
            int topRedOff = (1 * 4 + 1) * 4;
            int bottomBlueOff = (3 * 4 + 2) * 4;
            bool topRed = got[topRedOff] > 200 && got[topRedOff + 1] < 60 && got[topRedOff + 2] < 60;
            bool bottomBlue = got[bottomBlueOff + 2] > 200 && got[bottomBlueOff] < 60;
            Check("cover downscale produces exact output box", ok1 && r1.W == 4 && r1.H == 4, $"{r1.W}x{r1.H}");
            Check("cover downscale averages halves correctly", topRed && bottomBlue);

            var h2 = store.Request("contain", widePath, 4, 4, ImageFit.Contain);
            store.BeginFrame(2);
            bool ok2 = store.TryGet(h2, out var r2);
            Check("contain fits aspect without upscale", ok2 && r2.W == 4 && r2.H == 2, $"{r2.W}x{r2.H}");

            var h3 = store.Request("noupscale", tonePath, 64, 64, ImageFit.Cover);
            store.BeginFrame(3);
            bool ok3 = store.TryGet(h3, out var r3);
            Check("cover never upscales beyond source", ok3 && r3.W == 16 && r3.H == 16, $"{r3.W}x{r3.H}");
        }

        string whitePath = Path.Combine(dir, "white.png");
        WritePng(whitePath, 16, 16, SolidRgba(16, 16, 255, 255, 255));
        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var round = store.Request("round", whitePath, 16, 16, ImageFit.Contain, cornerRatio: 0.25f);
            store.BeginFrame(1);
            bool ok = store.TryGet(round, out var r);
            var got = ReadAtlasRgba(atlas, r);
            byte cornerAlpha = got[0 * 4 + 3];
            byte centerAlpha = got[(8 * 16 + 8) * 4 + 3];
            Check("corner ratio stored and rounded corners clear corner alpha",
                ok && MathF.Abs(store.CornerRatio(round) - 0.25f) < 1e-4f && cornerAlpha < 8 && centerAlpha == 255,
                $"corner={cornerAlpha} center={centerAlpha} ratio={store.CornerRatio(round)}");
        }

        string solidPath = Path.Combine(dir, "solid.png");
        WritePng(solidPath, 4, 4, SolidRgba(4, 4, 180, 90, 45));
        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var stretch = store.Request("stretch", solidPath, 8, 8, ImageFit.Stretch);
            store.BeginFrame(1);
            bool ok = store.TryGet(stretch, out var r);
            var got = ReadAtlasRgba(atlas, r);
            bool uniform = got.Length == 8 * 8 * 4;
            for (int i = 0; uniform && i < 8 * 8; i++)
                uniform = got[i * 4] == 180 && got[i * 4 + 1] == 90 && got[i * 4 + 2] == 45 && got[i * 4 + 3] == 255;
            Check("stretch upscales to exact target box", ok && r.W == 8 && r.H == 8 && uniform,
                $"{r.W}x{r.H} uniform={uniform}");
        }

        string badPath = Path.Combine(dir, "bad.png");
        File.WriteAllText(badPath, "not a png");
        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var bad = store.Request("bad", badPath, 8, 8);
            store.BeginFrame(1);
            Check("invalid PNG ends failed without throwing", store.State(bad) == ImageState.Failed
                && !store.TryGet(bad, out _));
        }
    }

    private static void PngFormatChecks(string dir)
    {
        (string Name, string Base64, int Width, int Height, string ExpectedRgba)[] cases =
        [
            ("rgb8.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAE0lEQVR4nGP4z8DAAMIM/7lE5AAaWAM6VmOiPAAAAABJRU5ErkJggg==",
                2, 2, "FF0000FF00FF00FF0000FFFF0A141EFF"),
            ("palette8.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAMAAABFaP0WAAAACVBMVEX/AAAA/wAAAP8tSs2KAAAAAnRSTlP/gAgPs2oAAAAOSURBVHicY2BgZGBiAAAADgAExoh8+AAAAABJRU5ErkJggg==",
                2, 2, "FF0000FF00FF00800000FFFFFF0000FF"),
            ("gray4.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAQAAAABBAAAAAAZp70QAAAAAnRSTlMABQb5ObcAAAALSURBVHicY2BdDwAAvAC1gkGCnAAAAABJRU5ErkJggg==",
                4, 1, "000000FF55555500AAAAAAFFFFFFFFFF"),
            ("gray1.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAQAAAACAQAAAABX00DOAAAADElEQVR4nGNYwBAAAAI0APEWBLI/AAAAAElFTkSuQmCC",
                4, 2, "FFFFFFFF000000FFFFFFFFFF000000FF000000FFFFFFFFFF000000FFFFFFFFFF"),
            ("rgba16.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAYAAACksqPJAAAAGklEQVR4nGP4z9DAwMDw/7+QSVjFrD33PgAAN44HtiT/UaAAAAAASUVORK5CYII=",
                2, 1, "FF8000FF12569ADE"),
            ("interlaced.png",
                "iVBORw0KGgoAAAANSUhEUgAAAAUAAAAFCAIAAAF1CoEkAAAAOElEQVR4nBWJMREAMBDCkIMc5DBGClL7HbgQkIR20dhQruaokLAgi97o0G+j/zY2MTXzeXFJaVl5X1ocIVlXEoEAAAAASUVORK5CYII=",
                5, 5,
                "000080FF280080FF500080FF780080FFA00080FF" +
                "002880FF282880FF502880FF782880FFA02880FF" +
                "005080FF285080FF505080FF785080FFA05080FF" +
                "007880FF287880FF507880FF787880FFA07880FF" +
                "00A080FF28A080FF50A080FF78A080FFA0A080FF"),
        ];

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(48);
        using var store = new ImageStore(atlas, synchronousDecode: true);
        int frame = 0;
        foreach (var (name, base64, width, height, expectedRgba) in cases)
        {
            string path = System.IO.Path.Combine(dir, name);
            File.WriteAllBytes(path, Convert.FromBase64String(base64));
            var handle = store.Request(name, path, width, height, ImageFit.Contain);
            store.BeginFrame(++frame);
            bool ready = store.TryGet(handle, out var rect);
            string actual = ready ? Convert.ToHexString(ReadAtlasRgba(atlas, rect)) : "";
            Check($"PNG format {name} decodes", ready && rect.W == width && rect.H == height,
                $"ready={ready} rect={rect.W}x{rect.H}");
            Check($"PNG format {name} pixels match", actual == expectedRgba,
                $"actual={actual} expected={expectedRgba}");
        }

        string rgbPath = System.IO.Path.Combine(dir, "rgb8.png");
        var loaded = PngImage.Load(rgbPath);
        Check("PngImage.Load supports RGB PNG",
            loaded.Width == 2 && loaded.Height == 2
            && loaded.Pixel(0, 0).R == 255 && loaded.Pixel(0, 0).G == 0 && loaded.Pixel(0, 0).B == 0
            && loaded.Pixel(1, 0).G == 255 && loaded.Pixel(0, 1).B == 255);

        string gifPath = System.IO.Path.Combine(dir, "pixel.gif");
        File.WriteAllBytes(gifPath, Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"));
        var gifHandle = store.Request("pixel.gif", gifPath, 1, 1, ImageFit.Contain);
        store.BeginFrame(++frame);
        Check("fallback decodes non-PNG/JPEG image format", store.TryGet(gifHandle, out _));

        string unknownPath = System.IO.Path.Combine(dir, "unknown.webp");
        File.WriteAllBytes(unknownPath,
            [0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38, 0x00]);
        var unknownHandle = store.Request("unknown.webp", unknownPath, 1, 1, ImageFit.Contain);
        store.BeginFrame(++frame);
        Check("unsupported image fails gracefully",
            store.State(unknownHandle) == ImageState.Failed && !store.TryGet(unknownHandle, out _));
    }

    private const string QuadJpegBase64 =
        "/9j/4AAQSkZJRgABAQAASABIAAD/4QBMRXhpZgAATU0AKgAAAAgAAYdpAAQAAAABAAAAGgAAAAAAA6ABAAMAAAABAAEAAKACAAQAAAABAAAAIKADAAQAAAABAAAAIAAAAAD/7QA4UGhvdG9zaG9wIDMuMAA4QklNBAQAAAAAAAA4QklNBCUAAAAAABDUHYzZjwCyBOmACZjs+EJ+/8AAEQgAIAAgAwEiAAIRAQMRAf/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQECAwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/EAB8BAAMBAQEBAQEBAQEAAAAAAAABAgMEBQYHCAkKC//EALURAAIBAgQEAwQHBQQEAAECdwABAgMRBAUhMQYSQVEHYXETIjKBCBRCkaGxwQkjM1LwFWJy0QoWJDThJfEXGBkaJicoKSo1Njc4OTpDREVGR0hJSlNUVVZXWFlaY2RlZmdoaWpzdHV2d3h5eoKDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uLj5OXm5+jp6vLz9PX29/j5+v/bAEMAAgICAgICAwICAwUDAwMFBgUFBQUGCAYGBgYGCAoICAgICAgKCgoKCgoKCgwMDAwMDA4ODg4ODw8PDw8PDw8PD//bAEMBAgICBAQEBwQEBxALCQsQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEP/dAAQAAv/aAAwDAQACEQMRAD8A+X6KKK/Ez/Xg+tKKKK+HP+V8/9D4fooor/Uw/Iz9+KKKK/5Zz+uD/9k=";

    private const string JpegVectorBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD5noor6Ar86bsf1D9In6RP/EA/7M/4TPrn1z23/L72PJ7H2X/Tqrzc3tf7tuXrfT//2Q==";

    private const string ProgressiveJpegVectorBase64 =
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wgARCAAQABADASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAABwj/xAAVAQEBAAAAAAAAAAAAAAAAAAAEBv/aAAwDAQACEAMQAAABL1oFvydV/8QAFBABAAAAAAAAAAAAAAAAAAAAIP/aAAgBAQABBQIf/8QAIBEAAgEBCQAAAAAAAAAAAAAAERIUAAQGExchQWFjcv/aAAgBAwEBPwG+9pzYj6RozdjYi+AE5J2Ff//EACARAAECBQUAAAAAAAAAAAAAABIREwACBQdhFBYjMUH/2gAIAQIBAT8BujQNg6Tkeec8BADMyqWOo//EABQQAQAAAAAAAAAAAAAAAAAAACD/2gAIAQEABj8CH//EABQQAQAAAAAAAAAAAAAAAAAAACD/2gAIAQEAAT8hH//aAAwDAQACAAMAAAAQA//EABcRAAMBAAAAAAAAAAAAAAAAACGhsfD/2gAIAQMBAT8QsSg3gX//xAAYEQACAwAAAAAAAAAAAAAAAAARIVHw8f/aAAgBAgEBPxC31MSkV//EABQQAQAAAAAAAAAAAAAAAAAAACD/2gAIAQEAAT8QH//Z";

    private static bool NearRgb(Atlas atlas, AtlasRect rect, int x, int y, int r, int g, int b, int tol = 16)
    {
        var px = ReadAtlasRgba(atlas, rect);
        int o = (y * rect.W + x) * 4;
        return Math.Abs(px[o] - r) <= tol && Math.Abs(px[o + 1] - g) <= tol
            && Math.Abs(px[o + 2] - b) <= tol;
    }

    private static void JpegDecoderChecks(string dir)
    {
        string jpegPath = Path.Combine(dir, "vector.jpg");
        File.WriteAllBytes(jpegPath, Convert.FromBase64String(JpegVectorBase64));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(48);
        using (var store = new ImageStore(atlas, synchronousDecode: true))
        {
            var handle = store.Request("jpeg", jpegPath, 16, 16, ImageFit.Contain);
            store.BeginFrame(1);
            bool ready = store.TryGet(handle, out var rect);
            Check("jpeg decodes through unified image decoder", ready && rect.W == 16 && rect.H == 16,
                $"ready={ready} rect={rect.W}x{rect.H}");
            if (ready)
            {
                Check("jpeg top-left color decoded", NearRgb(atlas, rect, 0, 0, 200, 40, 60));
                Check("jpeg bottom-right color decoded", NearRgb(atlas, rect, 15, 15, 20, 180, 90));
            }

            var scaled = store.Request("jpeg-scaled", jpegPath, 8, 8, ImageFit.Stretch);
            store.BeginFrame(2);
            bool scaledReady = store.TryGet(scaled, out var scaledRect);
            Check("jpeg scales through shared resample pipeline",
                scaledReady && scaledRect.W == 8 && scaledRect.H == 8
                && NearRgb(atlas, scaledRect, 0, 0, 200, 40, 60) && NearRgb(atlas, scaledRect, 7, 7, 20, 180, 90),
                $"ready={scaledReady} rect={scaledRect.W}x{scaledRect.H}");

            string quadPath = Path.Combine(dir, "quad.jpg");
            File.WriteAllBytes(quadPath, Convert.FromBase64String(QuadJpegBase64));
            var quad = store.Request("jpeg-quad", quadPath, 32, 32, ImageFit.Stretch);
            store.BeginFrame(3);
            bool quadReady = store.TryGet(quad, out var quadRect);
            Check("jpeg multi-block quadrants decode",
                quadReady && NearRgb(atlas, quadRect, 4, 4, 220, 30, 40, 30)
                && NearRgb(atlas, quadRect, 27, 4, 30, 200, 60, 30)
                && NearRgb(atlas, quadRect, 4, 27, 40, 60, 220, 30)
                && NearRgb(atlas, quadRect, 27, 27, 230, 210, 50, 30),
                $"ready={quadReady}");

            string progPath = Path.Combine(dir, "progressive.jpg");
            File.WriteAllBytes(progPath, Convert.FromBase64String(ProgressiveJpegVectorBase64));
            var prog = store.Request("jpeg-progressive", progPath, 16, 16, ImageFit.Stretch);
            store.BeginFrame(4);
            bool progReady = store.TryGet(prog, out var progRect);
            Check("progressive jpeg decodes through fallback decoder",
                progReady && progRect.W == 16 && progRect.H == 16,
                $"ready={progReady} rect={progRect.W}x{progRect.H}");
            if (progReady)
            {
                Check("progressive jpeg colors decoded",
                    NearRgb(atlas, progRect, 3, 3, 220, 30, 40, 30)
                    && NearRgb(atlas, progRect, 12, 3, 30, 200, 60, 30)
                    && NearRgb(atlas, progRect, 3, 12, 40, 60, 220, 30)
                    && NearRgb(atlas, progRect, 12, 12, 230, 210, 50, 30));
            }
        }
    }

    private static void AllocatorChecks(string dir)
    {
        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 32);
        atlas.ReserveImages(16);

        int b1 = atlas.AllocateImageBlock(8, 8, movable: true, out var r1);
        int b2 = atlas.AllocateImageBlock(8, 8, movable: true, out var r2);
        int b3 = atlas.AllocateImageBlock(8, 8, movable: true, out var r3);
        Check("free-list allocator packs row", b1 > 0 && b2 > 0 && b3 > 0
            && r1.X == 0 && r1.Y == 0 && r2.X == 9 && r3.X == 18,
            $"r1=({r1.X},{r1.Y}) r2=({r2.X},{r2.Y}) r3=({r3.X},{r3.Y})");

        atlas.FreeImageBlock(b1);
        int b4 = atlas.AllocateImageBlock(8, 8, movable: true, out var r4);
        Check("freed block is reused", b4 > 0 && r4.X == 0 && r4.Y == 0, $"r4=({r4.X},{r4.Y})");
        atlas.FreeImageBlock(b4);
        atlas.FreeImageBlock(b2);
        atlas.FreeImageBlock(b3);
        Check("freeing all blocks restores used bytes", atlas.ImageRegionUsedBytes == 0
            && atlas.ImageBlockCount == 0, $"used={atlas.ImageRegionUsedBytes}");

        var backend2 = new FakeBackend();
        using var atlas2 = new Atlas(backend2, 32);
        atlas2.ReserveImages(16);
        int m1 = atlas2.AllocateImageBlock(8, 8, movable: true, out var mr1);
        int m2 = atlas2.AllocateImageBlock(8, 8, movable: true, out var mr2);
        int m3 = atlas2.AllocateImageBlock(8, 8, movable: true, out var mr3);
        var red = new byte[8 * 8 * 4];
        for (int i = 0; i < 8 * 8; i++) { red[i * 4] = 255; red[i * 4 + 1] = 40; red[i * 4 + 2] = 30; red[i * 4 + 3] = 200; }
        atlas2.Blit(mr2, red, 8, 8);
        atlas2.FreeImageBlock(m1);
        atlas2.FreeImageBlock(m3);

        int b5 = atlas2.AllocateImageBlock(16, 8, movable: true, out var r5);
        Check("fragmented region compacts movable blocks", b5 > 0 && atlas2.ImageCompactionCount > 0
            && r5.X == 9 && r5.Y == 0, $"b5={b5} rect=({r5.X},{r5.Y}) compactions={atlas2.ImageCompactionCount}");
        bool updated = atlas2.TryGetImageBlockRect(m2, out var moved);
        Check("compaction updates block rect", updated && moved.X == 0 && moved.Y == 0,
            $"moved=({moved.X},{moved.Y})");
        var movedPixels = ReadAtlasRgba(atlas2, moved);
        Check("compaction preserves pixels", BytesEqual(movedPixels, SolidRgba(8, 8, 200, 30, 40)));

        // legacy ImageAtlas 仍走同一块分配器
        string legacyPath = Path.Combine(dir, "legacy.png");
        WritePng(legacyPath, 8, 8, SolidRgba(8, 8, 20, 200, 60));
        var legacy = new ImageAtlas(atlas);
        var loaded = legacy.Load("legacy", legacyPath);
        Check("legacy ImageAtlas load works on free-list allocator", loaded is { } && loaded.Value.IsValid
            && legacy.UsedHeight > 0);
        legacy.Rewind();
        var reloaded = legacy.Load("legacy", legacyPath);
        Check("legacy ImageAtlas rewind still reloads", reloaded is { } && reloaded.Value.IsValid);
    }

    private static void AllocatorStressChecks()
    {
        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 256);
        atlas.ReserveImages(160);
        var live = new System.Collections.Generic.List<(int Id, AtlasRect Rect)>();
        var sizes = new[] { (96, 96), (64, 64), (32, 32), (16, 16) };
        int next = 0;
        int failures = 0;
        for (int op = 0; op < 4000; op++)
        {
            if (live.Count > 0 && (op % 3 == 0 || failures > 40))
            {
                int pick = (op * 37 + next * 11) % live.Count;
                var item = live[pick];
                atlas.FreeImageBlock(item.Id);
                live.RemoveAt(pick);
                failures = 0;
                continue;
            }
            var (w, h) = sizes[next % sizes.Length];
            next++;
            int id = atlas.AllocateImageBlock(w, h, movable: true, out var rect);
            if (id >= 0) live.Add((id, rect));
            else failures++;
        }
        Check("allocator stress keeps slots bounded", atlas.BlockSlotCapacity <= 512 && atlas.ImageBlockCount == live.Count,
            $"capacity={atlas.BlockSlotCapacity} blocks={atlas.ImageBlockCount} live={live.Count}");
        var occupied = new byte[256 * 256];
        bool overlap = false;
        bool outside = false;
        foreach (var (id, rect) in live)
        {
            if (!atlas.TryGetImageBlockRect(id, out var current)) { outside = true; continue; }
            if (current.X < 0 || current.Y < 0 || current.X + current.W > 256 || current.Y + current.H > 160)
                outside = true;
            for (int y = 0; y < current.H && !overlap; y++)
                for (int x = 0; x < current.W; x++)
                {
                    int o = (current.Y + y) * 256 + current.X + x;
                    if (occupied[o] != 0) { overlap = true; break; }
                    occupied[o] = 1;
                }
            _ = rect;
        }
        Check("allocator stress keeps rects disjoint inside region", !overlap && !outside,
            $"overlap={overlap} outside={outside} live={live.Count}");
    }

    private static void StoreBudgetChecks(string dir)
    {
        string redPath = Path.Combine(dir, "red.png");
        string greenPath = Path.Combine(dir, "green.png");
        string bluePath = Path.Combine(dir, "blue.png");
        WritePng(redPath, 4, 4, SolidRgba(4, 4, 240, 20, 20));
        WritePng(greenPath, 4, 4, SolidRgba(4, 4, 20, 240, 20));
        WritePng(bluePath, 4, 4, SolidRgba(4, 4, 20, 20, 240));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(32);
        using (var store = new ImageStore(atlas, budgetBytes: 128, synchronousDecode: true))
        {
            var ha = store.Request("a", redPath, 4, 4);
            var hb = store.Request("b", greenPath, 4, 4);
            store.BeginFrame(1);
            bool aReady = store.TryGet(ha, out var ra);
            bool bReady = store.TryGet(hb, out var rb);
            Check("two images fit budget", aReady && bReady && store.Stats.LiveBytes == 128,
                $"live={store.Stats.LiveBytes}");

            var hc = store.Request("c", bluePath, 4, 4);
            store.BeginFrame(2);
            Check("budget evicts least recently used entry",
                store.State(ha) == ImageState.Evicted && store.State(hb) == ImageState.Ready
                && store.State(hc) == ImageState.Ready,
                $"a={store.State(ha)} b={store.State(hb)} c={store.State(hc)}");
            Check("evicted handle re-decode on TryGet", !store.TryGet(ha, out _)
                && store.State(ha) == ImageState.Pending);

            store.BeginFrame(3);
            bool aBack = store.TryGet(ha, out var raAgain);
            Check("evicted handle reloads with same handle and new pixels",
                aBack && store.State(hb) == ImageState.Evicted && BytesEqual(ReadAtlasRgba(atlas, raAgain),
                    SolidRgba(4, 4, 240, 20, 20)),
                $"a={store.State(ha)} b={store.State(hb)}");
            Check("eviction counter tracks pressure", store.Stats.Evictions == 2,
                store.Stats.Evictions.ToString());

            store.Pin(ha);
            var hd = store.Request("d", greenPath, 4, 4);
            store.BeginFrame(4);
            Check("pinned entries survive eviction", store.State(ha) == ImageState.Ready
                && store.State(hc) == ImageState.Evicted && store.State(hd) == ImageState.Ready,
                $"a={store.State(ha)} c={store.State(hc)} d={store.State(hd)}");
            store.Unpin(ha);

            for (int i = 0; i < 400; i++)
            {
                var scroll = store.Request("scroll-" + i, i % 3 == 0 ? redPath : i % 3 == 1 ? greenPath : bluePath, 4, 4);
                store.BeginFrame(10 + i);
                store.TryGet(scroll, out _);
            }
            Check("scroll churn keeps block slots bounded", atlas.ImageBlockCount <= 2
                && store.Stats.LiveBytes <= 128,
                $"blocks={atlas.ImageBlockCount} live={store.Stats.LiveBytes} evictions={store.Stats.Evictions}");
        }
    }

    private static void StoreUploadAndLifecycleChecks(string dir)
    {
        string redPath = Path.Combine(dir, "up-red.png");
        string bluePath = Path.Combine(dir, "up-blue.png");
        WritePng(redPath, 4, 4, SolidRgba(4, 4, 230, 30, 30));
        WritePng(bluePath, 4, 4, SolidRgba(4, 4, 30, 30, 230));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(32);
        using (var store = new ImageStore(atlas, budgetBytes: 4096, synchronousDecode: true))
        {
            store.UploadBudgetBytes = 64;
            var a = store.Request("a", redPath, 4, 4);
            var b = store.Request("b", bluePath, 4, 4);
            store.BeginFrame(1);
            Check("upload budget defers second image a frame",
                store.TryGet(a, out _) && store.State(b) == ImageState.Pending,
                $"a={store.State(a)} b={store.State(b)}");
            store.BeginFrame(2);
            Check("deferred image uploads next frame", store.TryGet(b, out _)
                && store.Stats.Uploads == 2 && store.Stats.LiveBytes == 128,
                $"b={store.State(b)} uploads={store.Stats.Uploads}");

            store.Release(a);
            Check("release frees block and bytes", store.State(a) == ImageState.None
                && store.Stats.LiveBytes == 64 && atlas.ImageBlockCount == 1,
                $"live={store.Stats.LiveBytes} blocks={atlas.ImageBlockCount}");

            var c = store.Request("c", redPath, 4, 4);
            store.Release(c);
            store.BeginFrame(3);
            Check("release before decode cancels pending job", store.Count == 1
                && store.State(c) == ImageState.None && store.Stats.LiveBytes == 64,
                $"count={store.Count} live={store.Stats.LiveBytes}");

            atlas.RewindImages();
            store.BeginFrame(4);
            Check("region rewind evicts live entries safely", store.State(b) == ImageState.Evicted
                && store.Stats.LiveBytes == 0, $"b={store.State(b)} live={store.Stats.LiveBytes}");
            Check("evicted entry re-requests after region rewind", !store.TryGet(b, out _));
            store.BeginFrame(5);
            Check("re-request after rewind becomes ready", store.TryGet(b, out _)
                && store.Stats.LiveBytes == 64, $"b={store.State(b)} live={store.Stats.LiveBytes}");
        }
        Check("dispose releases all image blocks", atlas.ImageBlockCount == 0
            && atlas.ImageRegionUsedBytes == 0);
    }

    private static void StaleBlockIdChecks(string dir)
    {
        string redPath = Path.Combine(dir, "stale-red.png");
        string bluePath = Path.Combine(dir, "stale-blue.png");
        WritePng(redPath, 8, 8, SolidRgba(8, 8, 220, 40, 40));
        WritePng(bluePath, 8, 8, SolidRgba(8, 8, 40, 40, 220));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(32);
        using var store = new ImageStore(atlas, budgetBytes: 4096, synchronousDecode: true);
        var oldHandle = store.Request("old", redPath, 8, 8);
        store.BeginFrame(1);
        Check("stale block test store image ready", store.TryGet(oldHandle, out _));

        var legacy = new ImageAtlas(atlas);
        atlas.RewindImages();
        var legacyRect = legacy.Load("legacy", redPath);
        Check("legacy image loads after rewind", legacyRect is { } && legacyRect.Value.IsValid);

        store.Release(oldHandle);
        store.BeginFrame(2);
        var fresh = store.Request("fresh", bluePath, 8, 8);
        store.BeginFrame(3);
        bool freshReady = store.TryGet(fresh, out _);
        var legacyPixels = ReadAtlasRgba(atlas, legacyRect!.Value);
        Check("stale ImageStore release keeps newly allocated legacy block intact",
            freshReady && BytesEqual(legacyPixels, SolidRgba(8, 8, 220, 40, 40)),
            $"fresh={freshReady} legacyPixel=({legacyPixels[0]},{legacyPixels[1]},{legacyPixels[2]},{legacyPixels[3]})");
    }

    private static void SharedDecodeCacheChecks(string dir)
    {
        string path = Path.Combine(dir, "shared.png");
        WritePng(path, 8, 8, SolidRgba(8, 8, 90, 130, 210));

        var cache = new ImageDecodeCache(1024 * 1024);
        var backendA = new FakeBackend();
        using var atlasA = new Atlas(backendA, 64);
        atlasA.ReserveImages(32);
        var backendB = new FakeBackend();
        using var atlasB = new Atlas(backendB, 64);
        atlasB.ReserveImages(32);

        using var storeA = new ImageStore(atlasA, synchronousDecode: true, decodeCache: cache);
        using var storeB = new ImageStore(atlasB, synchronousDecode: true, decodeCache: cache);

        var a = storeA.Request("shared", path, 8, 8);
        storeA.BeginFrame(1);
        bool aReady = storeA.TryGet(a, out var rectA);
        Check("shared cache miss decodes and stores", aReady && cache.Misses == 1 && cache.Count == 1
            && cache.Bytes == 8 * 8 * 4, $"ready={aReady} miss={cache.Misses} count={cache.Count}");

        var b = storeB.Request("shared", path, 8, 8);
        storeB.BeginFrame(2);
        bool bReady = storeB.TryGet(b, out var rectB);
        Check("second window reuses shared decode cache", bReady && cache.Hits == 1
            && BytesEqual(ReadAtlasRgba(atlasB, rectB), SolidRgba(8, 8, 90, 130, 210)),
            $"ready={bReady} hits={cache.Hits}");

        var other = storeB.Request("shared-crop", path, 4, 4, ImageFit.Contain);
        storeB.BeginFrame(3);
        bool otherReady = storeB.TryGet(other, out _);
        Check("different spec decodes separately", otherReady && cache.Count == 2 && cache.Misses == 2,
            $"ready={otherReady} count={cache.Count} miss={cache.Misses}");

        int trimBudget = cache.BudgetBytes;
        cache.TrimTo(4 * 4 * 4);
        Check("decode cache trim to hot set keeps newest entry and budget",
            cache.BudgetBytes == trimBudget && cache.Count == 1 && cache.Bytes == 4 * 4 * 4
            && cache.Evictions >= 1,
            $"budget={cache.BudgetBytes} count={cache.Count} bytes={cache.Bytes} evictions={cache.Evictions}");

        cache.BudgetBytes = 0;
        Check("shared cache trims to budget", cache.Bytes == 0 && cache.Count == 0 && cache.Evictions >= 2,
            $"bytes={cache.Bytes} evictions={cache.Evictions}");
        cache.Clear();
        Check("shared cache clear releases entries", cache.Count == 0 && cache.Bytes == 0);
    }

    private static void LegacyImageAtlasBudgetChecks(string dir)
    {
        string path = Path.Combine(dir, "legacy-budget.png");
        WritePng(path, 8, 8, SolidRgba(8, 8, 200, 80, 40));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(48);
        var legacy = new ImageAtlas(atlas);
        legacy.BudgetBytes = 8 * 8 * 4 * 2;
        var a = legacy.Load("a", path);
        var b = legacy.Load("b", path);
        Check("legacy budget keeps first two entries", a is not null && b is not null
            && legacy.UsedBytes == 8 * 8 * 4 * 2 && atlas.ImageBlockCount == 2,
            $"bytes={legacy.UsedBytes} blocks={atlas.ImageBlockCount}");
        var c = legacy.Load("c", path);
        Check("legacy budget evicts least recently used entry", c is not null
            && legacy.Evictions == 1 && legacy.UsedBytes == 8 * 8 * 4 * 2
            && atlas.ImageBlockCount == 2 && atlas.ImageRegionUsedBytes > 0,
            $"evictions={legacy.Evictions} blocks={atlas.ImageBlockCount}");
        var aAgain = legacy.Load("a", path);
        Check("legacy evicted entry reloads", aAgain is not null && legacy.Evictions == 2
            && BytesEqual(ReadAtlasRgba(atlas, aAgain.Value), SolidRgba(8, 8, 200, 80, 40)),
            $"evictions={legacy.Evictions}");
        legacy.Rewind();
        Check("legacy rewind releases blocks", atlas.ImageBlockCount == 0 && legacy.UsedBytes == 0);
    }

    private static void DemandGlyphAllocatorChecks()
    {
        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 128);
        atlas.ReserveStyle(16);
        atlas.ReserveImages(64);
        var startup = atlas.Allocate(8, 8);
        atlas.MarkGlyphEpoch();
        Check("demand glyph allocator active after epoch", atlas.DemandGlyphRegionActive);

        var rects = new (AtlasRect Rect, int PadW, int PadH)[8];
        bool allOk = true;
        for (int i = 0; i < rects.Length; i++)
        {
            if (!atlas.TryAllocateGlyph(12 + (i % 3) * 4, 10 + (i % 2) * 4, out var r))
            {
                allOk = false;
                break;
            }
            rects[i] = (r, r.W + 1, r.H + 1);
        }
        Check("demand glyph allocator places startup-external glyphs", allOk);
        bool inside = true;
        for (int i = 0; i < rects.Length; i++)
        {
            var r = rects[i].Rect;
            if (r.X < 0 || r.Y < 16 + 64 || r.X + r.W > 128 || r.Y + r.H > 128) inside = false;
            for (int j = i + 1; j < rects.Length; j++)
            {
                var o = rects[j].Rect;
                if (r.X < o.X + rects[j].PadW && r.X + rects[i].PadW > o.X
                    && r.Y < o.Y + rects[j].PadH && r.Y + rects[i].PadH > o.Y)
                    inside = false;
            }
        }
        Check("demand glyph blocks stay inside region and disjoint", inside);

        atlas.FreeGlyph(rects[0].Rect);
        bool reused = atlas.TryAllocateGlyph(rects[0].Rect.W, rects[0].Rect.H, out var again)
            && again.X == rects[0].Rect.X && again.Y == rects[0].Rect.Y;
        Check("freed demand glyph block is reused", reused,
            $"again=({again.X},{again.Y}) want=({rects[0].Rect.X},{rects[0].Rect.Y})");

        // 启动字形不被按需块覆盖
        bool overlapsStartup = false;
        for (int i = 0; i < rects.Length; i++)
        {
            var r = rects[i].Rect;
            if (r.X < startup.X + startup.W && r.X + rects[i].PadW > startup.X
                && r.Y < startup.Y + startup.H && r.Y + rects[i].PadH > startup.Y)
                overlapsStartup = true;
        }
        Check("startup glyph stays outside demand blocks", !overlapsStartup);
    }

    private static void StoreAsyncChecks(string dir)
    {
        string path = Path.Combine(dir, "async.png");
        WritePng(path, 16, 16, SolidRgba(16, 16, 80, 160, 240));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(48);
        var store = new ImageStore(atlas);
        var handle = store.Request("async", path, 16, 16);
        bool ready = false;
        for (int i = 0; i < 200 && !ready; i++)
        {
            store.BeginFrame(i + 1);
            ready = store.TryGet(handle, out _);
            if (!ready) Thread.Sleep(5);
        }
        Check("async worker decodes in background", ready && store.State(handle) == ImageState.Ready
            && store.Stats.Decodes == 1, $"ready={ready} state={store.State(handle)}");
        bool pal = store.TryGetPalette(handle, out _, out _);
        Check("async decode returns palette", pal);

        var released = store.Request("cancel", path, 16, 16);
        store.Release(released);
        store.Dispose();
        Check("async dispose joins worker and frees blocks",
            atlas.ImageBlockCount == 0 && store.Count == 0 && atlas.ImageRegionUsedBytes == 0,
            $"blocks={atlas.ImageBlockCount} count={store.Count}");
        store.Dispose();
        Check("double dispose is harmless", true);
    }

    private static void StorePauseAndHotSetChecks(string dir)
    {
        string redPath = Path.Combine(dir, "pause-red.png");
        string greenPath = Path.Combine(dir, "pause-green.png");
        WritePng(redPath, 4, 4, SolidRgba(4, 4, 230, 30, 30));
        WritePng(greenPath, 4, 4, SolidRgba(4, 4, 30, 200, 30));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(32);
        using (var store = new ImageStore(atlas, budgetBytes: 4096, synchronousDecode: true))
        {
            var red = store.Request("pause-red", redPath, 4, 4);
            store.BeginFrame(1);
            Check("hot entry ready before pause",
                store.TryGet(red, out _) && store.CurrentFrame == 1 && store.LastUsedFrame(red) == 1,
                $"frame={store.CurrentFrame} used={store.LastUsedFrame(red)}");

            store.Pause();
            Check("pause keeps ready entry drawable",
                store.Paused && store.TryGet(red, out _) && store.State(red) == ImageState.Ready,
                $"paused={store.Paused} state={store.State(red)}");

            long decodesAtPause = store.Stats.Decodes;
            var green = store.Request("pause-green", greenPath, 4, 4);
            Check("request while paused starts evicted",
                green.IsValid && store.State(green) == ImageState.Evicted, store.State(green).ToString());
            store.BeginFrame(2);
            Check("paused frame does not decode or advance frame",
                store.Stats.Decodes == decodesAtPause && store.CurrentFrame == 1 && !store.TryGet(green, out _),
                $"decodes={store.Stats.Decodes} frame={store.CurrentFrame} state={store.State(green)}");

            store.Resume();
            Check("resume keeps ready entry", !store.Paused && store.TryGet(red, out _));
            Check("evicted request queues after resume",
                !store.TryGet(green, out _) && store.State(green) == ImageState.Pending,
                store.State(green).ToString());
            store.BeginFrame(2);
            Check("resumed frame decodes pending image",
                store.TryGet(green, out _) && store.State(green) == ImageState.Ready && store.CurrentFrame == 2,
                $"frame={store.CurrentFrame} state={store.State(green)}");

            var pending = store.Request("pause-pending", redPath, 4, 4);
            Check("request while running starts pending", store.State(pending) == ImageState.Pending);
            store.Pause();
            Check("pause converts pending entry to evicted", store.State(pending) == ImageState.Evicted,
                store.State(pending).ToString());
            store.Resume();
            Check("evicted after resume re-queues",
                !store.TryGet(pending, out _) && store.State(pending) == ImageState.Pending,
                store.State(pending).ToString());
            store.BeginFrame(3);
            Check("evicted after resume reloads", store.TryGet(pending, out _),
                store.State(pending).ToString());
        }

        var backend2 = new FakeBackend();
        using var atlas2 = new Atlas(backend2, 64);
        atlas2.ReserveImages(32);
        using (var store = new ImageStore(atlas2, budgetBytes: 4096, synchronousDecode: true))
        {
            var a = store.Request("hot-a", redPath, 4, 4);
            var b = store.Request("hot-b", greenPath, 4, 4);
            store.BeginFrame(1);
            Check("two entries ready at frame one", store.TryGet(a, out _) && store.TryGet(b, out _)
                && store.LastUsedFrame(a) == 1 && store.LastUsedFrame(b) == 1);
            store.BeginFrame(2);
            Check("only drawn entry is touched", store.TryGet(a, out _)
                && store.LastUsedFrame(a) == 2 && store.LastUsedFrame(b) == 1,
                $"a={store.LastUsedFrame(a)} b={store.LastUsedFrame(b)}");
            Check("palette lookup also refreshes hot set", store.TryGetPalette(b, out _, out _)
                && store.LastUsedFrame(b) == 2, $"b={store.LastUsedFrame(b)}");
        }

        // 异步 worker 在暂停期间不消费新任务，恢复后仍可正常解码。
        var asyncBackend = new FakeBackend();
        using var asyncAtlas = new Atlas(asyncBackend, 64);
        asyncAtlas.ReserveImages(32);
        using (var store = new ImageStore(asyncAtlas, budgetBytes: 4096))
        {
            var red = store.Request("async-pause-red", redPath, 4, 4);
            bool redReady = false;
            for (int i = 0; i < 200 && !redReady; i++)
            {
                store.BeginFrame(i + 1);
                redReady = store.TryGet(red, out _);
                if (!redReady) Thread.Sleep(5);
            }
            Check("async entry ready before pause", redReady);
            store.Pause();
            var green = store.Request("async-pause-green", greenPath, 4, 4);
            Thread.Sleep(30);
            Check("async worker stays paused",
                store.State(green) == ImageState.Evicted && store.TryGet(red, out _),
                $"state={store.State(green)}");
            store.Resume();
            bool greenReady = false;
            for (int i = 0; i < 200 && !greenReady; i++)
            {
                store.BeginFrame(1000 + i);
                greenReady = store.TryGet(green, out _);
                if (!greenReady) Thread.Sleep(5);
            }
            Check("async entry decodes after resume", greenReady && store.State(green) == ImageState.Ready,
                store.State(green).ToString());
        }

        var disposeBackend = new FakeBackend();
        using var disposeAtlas = new Atlas(disposeBackend, 64);
        disposeAtlas.ReserveImages(32);
        var pausedStore = new ImageStore(disposeAtlas, synchronousDecode: true);
        pausedStore.Pause();
        pausedStore.Pause();
        pausedStore.Dispose();
        Check("dispose while paused releases blocks and is idempotent",
            disposeAtlas.ImageBlockCount == 0 && pausedStore.Count == 0);
    }

    private static void StoreSteadyAllocChecks(string dir)
    {
        string path = Path.Combine(dir, "steady.png");
        WritePng(path, 4, 4, SolidRgba(4, 4, 100, 150, 200));

        var backend = new FakeBackend();
        using var atlas = new Atlas(backend, 64);
        atlas.ReserveImages(32);
        using var store = new ImageStore(atlas, budgetBytes: 1024, synchronousDecode: true);
        var handle = store.Request("steady", path, 4, 4);
        store.BeginFrame(1);

        long frame = 2;
        for (int i = 0; i < 4; i++) { store.BeginFrame(frame++); store.TryGet(handle, out _); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        int ready = 0;
        for (int i = 0; i < 64; i++)
        {
            store.BeginFrame(frame++);
            if (store.TryGet(handle, out _)) ready++;
            if (store.TryGetPalette(handle, out _, out _)) { }
            if (store.State(handle) == ImageState.Ready) { }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check("steady frame image store allocates nothing", allocated == 0 && ready == 64,
            $"{allocated} bytes, ready={ready}");
    }
}
