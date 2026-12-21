using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using Spica.Abstractions;

namespace Spica.Render;

internal sealed class DecodeToken
{
    private int _cancelled;

    public bool Cancelled
    {
        get => System.Threading.Volatile.Read(ref _cancelled) != 0;
        set => System.Threading.Volatile.Write(ref _cancelled, value ? 1 : 0);
    }
}

internal readonly struct DecodeSpec
{
    public readonly int TargetWidth;
    public readonly int TargetHeight;
    public readonly ImageFit Fit;
    public readonly float CornerRatio;
    public readonly float BlurRadius;

    public DecodeSpec(int targetWidth, int targetHeight, ImageFit fit, float cornerRatio, float blurRadius = 0f)
    {
        TargetWidth = targetWidth;
        TargetHeight = targetHeight;
        Fit = fit;
        CornerRatio = cornerRatio;
        BlurRadius = blurRadius;
    }
}

internal struct DecodedImage
{
    public byte[] Buffer;
    public int Width;
    public int Height;
    public Color Top;
    public Color Bottom;
    public bool HasPalette;

    public int ByteLength => Width * Height * 4;
}

internal static class PngDecoder
{
    private const int Bpp = 4;
    private const int BytesPerPixel = 4;

    internal static bool HasSignature(ReadOnlySpan<byte> head)
        => head.Length >= 8 && head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N'
           && head[3] == (byte)'G' && head[4] == 0x0D && head[5] == 0x0A && head[6] == 0x1A && head[7] == 0x0A;

    internal static bool TryDecode(string path, in DecodeSpec spec, DecodeToken token, out DecodedImage result)
    {
        result = default;
        if (token.Cancelled) return false;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 14,
            FileOptions.SequentialScan);

        if (!TryReadHeader(fs, out int sw, out int sh)) return false;
        if (sw <= 0 || sh <= 0) throw new InvalidDataException("Invalid PNG dimensions");

        ResolveGeometry(spec, sw, sh, out int outW, out int outH,
            out float cropX0, out float cropY0, out float cropW, out float cropH);

        int byteLength = outW * outH * 4;
        byte[] output = ArrayPool<byte>.Shared.Rent(byteLength);
        Array.Clear(output, 0, byteLength);

        int stride = sw * BytesPerPixel;
        byte[]? prevRow = null;
        byte[]? curRow = null;
        byte[]? rawRow = null;
        float[]? line = null;
        float[]? acc = null;
        bool keep = false;
        try
        {
            prevRow = ArrayPool<byte>.Shared.Rent(stride);
            curRow = ArrayPool<byte>.Shared.Rent(stride);
            rawRow = ArrayPool<byte>.Shared.Rent(stride + 1);
            line = ArrayPool<float>.Shared.Rent(outW * 4);
            acc = ArrayPool<float>.Shared.Rent(outW * 4);
            Array.Clear(prevRow, 0, stride);

            var idat = new IdatStream(fs);
            using var z = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true);

            float spanX = cropW / outW;
            float spanY = cropH / outH;
            float invSpanX = 1f / spanX;
            int curOy = -1;
            float rowWeight = 0f;

            for (int sy = 0; sy < sh; sy++)
            {
                if ((sy & 31) == 0 && token.Cancelled) return false;

                ReadRow(z, rawRow, stride + 1);
                UnfilterRow(rawRow, curRow, prevRow, stride);

                float rowTop = sy;
                float rowBottom = sy + 1;
                float y0 = MathF.Max(rowTop, cropY0);
                float y1 = MathF.Min(rowBottom, cropY0 + cropH);
                if (y1 > y0)
                {
                    BuildHorizontalLine(curRow, sw, cropX0, spanX, invSpanX, line, outW);

                    int oyStart = Math.Max(0, (int)MathF.Floor((y0 - cropY0) / spanY));
                    int oyEnd = Math.Min(outH - 1, (int)MathF.Floor((y1 - cropY0 - 1e-5f) / spanY));
                    for (int oy = oyStart; oy <= oyEnd; oy++)
                    {
                        float oy0 = cropY0 + oy * spanY;
                        float oy1 = oy0 + spanY;
                        float overlap = MathF.Min(rowBottom, oy1) - MathF.Max(rowTop, oy0);
                        if (overlap <= 0f) continue;

                        if (oy != curOy)
                        {
                            if (curOy >= 0) FinalizeRow(acc!, outW, rowWeight, output, curOy, byteLength);
                            curOy = oy;
                            rowWeight = 0f;
                            Array.Clear(acc!, 0, outW * 4);
                        }
                        for (int i = 0; i < outW * 4; i++) acc![i] += line![i] * overlap;
                        rowWeight += overlap;
                    }
                }

                var swap = prevRow;
                prevRow = curRow;
                curRow = swap;
            }

            if (curOy >= 0) FinalizeRow(acc!, outW, rowWeight, output, curOy, byteLength);

            if (spec.CornerRatio > 0f)
                ImagePalette.RoundCorners(output.AsSpan(0, byteLength), outW, outH, spec.CornerRatio);
            if (spec.BlurRadius > 0f)
                ImagePalette.Blur(output.AsSpan(0, byteLength), outW, outH, spec.BlurRadius);

            var (top, bottom) = ImagePalette.DominantColors(output.AsSpan(0, byteLength), outW, outH);
            result = new DecodedImage
            {
                Buffer = output,
                Width = outW,
                Height = outH,
                Top = top,
                Bottom = bottom,
                HasPalette = true,
            };
            keep = true;
            return true;
        }
        finally
        {
            if (prevRow is not null) ArrayPool<byte>.Shared.Return(prevRow);
            if (curRow is not null) ArrayPool<byte>.Shared.Return(curRow);
            if (rawRow is not null) ArrayPool<byte>.Shared.Return(rawRow);
            if (line is not null) ArrayPool<float>.Shared.Return(line);
            if (acc is not null) ArrayPool<float>.Shared.Return(acc);
            if (!keep) ArrayPool<byte>.Shared.Return(output);
        }
    }

    private static bool TryReadHeader(FileStream fs, out int width, out int height)
    {
        width = 0;
        height = 0;
        Span<byte> sig = stackalloc byte[8];
        if (!ReadExact(fs, sig) || sig[0] != 0x89 || sig[1] != (byte)'P' || sig[2] != (byte)'N'
            || sig[3] != (byte)'G' || sig[4] != 0x0D || sig[5] != 0x0A || sig[6] != 0x1A || sig[7] != 0x0A)
            throw new InvalidDataException("Not a PNG file");

        Span<byte> chunk = stackalloc byte[8];
        if (!ReadExact(fs, chunk)) return false;
        int len = (int)ReadBE32(chunk[..4]);
        if (len != 13 || chunk[4] != (byte)'I' || chunk[5] != (byte)'H' || chunk[6] != (byte)'D' || chunk[7] != (byte)'R')
            return false;

        Span<byte> ihdr = stackalloc byte[13];
        if (!ReadExact(fs, ihdr)) return false;
        width = (int)ReadBE32(ihdr[..4]);
        height = (int)ReadBE32(ihdr[4..8]);
        byte bitDepth = ihdr[8];
        byte colorType = ihdr[9];
        byte compression = ihdr[10];
        byte filter = ihdr[11];
        byte interlace = ihdr[12];

        Span<byte> crc = stackalloc byte[4];
        if (!ReadExact(fs, crc)) return false;

        if (width <= 0 || height <= 0) return false;
        if (width > ImageDecoder.MaxDimension || height > ImageDecoder.MaxDimension
            || (long)width * height > ImageDecoder.MaxPixels)
            throw new ImageTooLargeException("PNG image too large");
        if (bitDepth != 8 || colorType != 6 || compression != 0 || filter != 0 || interlace != 0)
            throw new InvalidDataException("Unsupported PNG (need 8-bit RGBA, non-interlaced)");
        return true;
    }

    internal static void ResolveGeometry(in DecodeSpec spec, int sw, int sh, out int outW, out int outH,
        out float cropX0, out float cropY0, out float cropW, out float cropH)
    {
        int tw = Math.Max(1, spec.TargetWidth);
        int th = Math.Max(1, spec.TargetHeight);
        cropX0 = 0f;
        cropY0 = 0f;
        cropW = sw;
        cropH = sh;

        switch (spec.Fit)
        {
            case ImageFit.Contain:
            {
                float s = MathF.Min(1f, MathF.Min((float)tw / sw, (float)th / sh));
                outW = Math.Max(1, (int)MathF.Round(sw * s));
                outH = Math.Max(1, (int)MathF.Round(sh * s));
                break;
            }
            case ImageFit.Stretch:
            {
                outW = tw;
                outH = th;
                break;
            }
            default:
            {
                float boxAspect = (float)tw / th;
                float srcAspect = (float)sw / sh;
                if (srcAspect > boxAspect)
                {
                    cropH = sh;
                    cropW = sh * boxAspect;
                    cropX0 = (sw - cropW) * 0.5f;
                }
                else
                {
                    cropW = sw;
                    cropH = sw / boxAspect;
                    cropY0 = (sh - cropH) * 0.5f;
                }
                float scale = MathF.Min(1f, tw / cropW);
                outW = Math.Max(1, (int)MathF.Round(cropW * scale));
                outH = Math.Max(1, (int)MathF.Round(cropH * scale));
                if (outW > tw) outW = tw;
                if (outH > th) outH = th;
                break;
            }
        }
    }

    private static void ReadRow(Stream z, byte[] rawRow, int length)
    {
        int read = 0;
        while (read < length)
        {
            int n = z.Read(rawRow, read, length - read);
            if (n <= 0) throw new InvalidDataException("Truncated PNG data");
            read += n;
        }
    }

    private static void UnfilterRow(byte[] raw, byte[] cur, byte[] prev, int stride)
    {
        int filter = raw[0];
        switch (filter)
        {
            case 0:
                Buffer.BlockCopy(raw, 1, cur, 0, stride);
                return;
            case 1:
                for (int x = 0; x < stride; x++)
                {
                    byte a = x >= Bpp ? cur[x - Bpp] : (byte)0;
                    cur[x] = (byte)(raw[1 + x] + a);
                }
                return;
            case 2:
                for (int x = 0; x < stride; x++)
                    cur[x] = (byte)(raw[1 + x] + prev[x]);
                return;
            case 3:
                for (int x = 0; x < stride; x++)
                {
                    byte a = x >= Bpp ? cur[x - Bpp] : (byte)0;
                    cur[x] = (byte)(raw[1 + x] + ((a + prev[x]) >> 1));
                }
                return;
            case 4:
                for (int x = 0; x < stride; x++)
                {
                    byte a = x >= Bpp ? cur[x - Bpp] : (byte)0;
                    byte b = prev[x];
                    byte c = x >= Bpp ? prev[x - Bpp] : (byte)0;
                    cur[x] = (byte)(raw[1 + x] + Paeth(a, b, c));
                }
                return;
            default:
                throw new InvalidDataException("Invalid PNG filter type");
        }
    }

    internal static void BuildHorizontalLine(ReadOnlySpan<byte> row, int sw, float cropX0, float spanX, float invSpanX,
        float[] line, int outW)
    {
        for (int ox = 0; ox < outW; ox++)
        {
            float x0 = cropX0 + ox * spanX;
            float x1 = x0 + spanX;
            int pxStart = Math.Max(0, (int)MathF.Floor(x0));
            int pxEnd = Math.Min(sw, (int)MathF.Ceiling(x1));
            float r = 0f, g = 0f, b = 0f, a = 0f;
            for (int px = pxStart; px < pxEnd; px++)
            {
                float overlap = MathF.Min(px + 1, x1) - MathF.Max(px, x0);
                if (overlap <= 0f) continue;
                int o = px * 4;
                r += row[o] * overlap;
                g += row[o + 1] * overlap;
                b += row[o + 2] * overlap;
                a += row[o + 3] * overlap;
            }
            int d = ox * 4;
            line[d] = r * invSpanX;
            line[d + 1] = g * invSpanX;
            line[d + 2] = b * invSpanX;
            line[d + 3] = a * invSpanX;
        }
    }

    internal static void FinalizeRow(float[] acc, int outW, float weight,
        byte[] output, int oy, int byteLength)
    {
        int baseOffset = oy * outW * 4;
        if (weight <= 0f || baseOffset < 0 || baseOffset + outW * 4 > byteLength) return;
        float inv = 1f / weight;
        for (int ox = 0; ox < outW; ox++)
        {
            int s = ox * 4;
            int d = baseOffset + s;
            output[d] = ToByte(acc[s + 3] * inv);
            output[d + 1] = ToByte(acc[s + 2] * inv);
            output[d + 2] = ToByte(acc[s + 1] * inv);
            output[d + 3] = ToByte(acc[s] * inv);
        }
    }

    private static byte ToByte(float v)
    {
        if (v <= 0f) return 0;
        if (v >= 255f) return 255;
        return (byte)(v + 0.5f);
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static uint ReadBE32(ReadOnlySpan<byte> data) =>
        (uint)((data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3]);

    private static bool ReadExact(Stream s, Span<byte> buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = s.Read(buffer[read..]);
            if (n <= 0) return false;
            read += n;
        }
        return true;
    }

    private sealed class IdatStream : Stream
    {
        private readonly Stream _inner;
        private readonly byte[] _header = new byte[8];
        private readonly byte[] _skip = new byte[4096];
        private int _remaining;
        private bool _done;
        private bool _inIdat;

        public IdatStream(Stream inner)
        {
            _inner = inner;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty) return 0;
            while (_remaining == 0)
            {
                if (_done) return 0;
                if (_inIdat)
                {
                    Skip(4);
                    _inIdat = false;
                }
                if (!ReadExact(_inner, _header)) { _done = true; return 0; }
                uint len = ((uint)_header[0] << 24) | ((uint)_header[1] << 16)
                           | ((uint)_header[2] << 8) | _header[3];
                bool isIdat = _header[4] == (byte)'I' && _header[5] == (byte)'D'
                              && _header[6] == (byte)'A' && _header[7] == (byte)'T';
                bool isIend = _header[4] == (byte)'I' && _header[5] == (byte)'E'
                              && _header[6] == (byte)'N' && _header[7] == (byte)'D';
                if (isIend) { _done = true; return 0; }
                if (len > int.MaxValue) throw new InvalidDataException("PNG chunk too large");
                if (!isIdat)
                {
                    Skip((long)len + 4);
                    continue;
                }
                if (len == 0)
                {
                    Skip(4);
                    continue;
                }
                _remaining = (int)len;
                _inIdat = true;
            }

            int toRead = Math.Min(buffer.Length, _remaining);
            int n = _inner.Read(buffer[..toRead]);
            if (n <= 0)
            {
                _done = true;
                return 0;
            }
            _remaining -= n;
            return n;
        }

        private void Skip(long count)
        {
            long left = count;
            while (left > 0)
            {
                int n = _inner.Read(_skip, 0, (int)Math.Min(_skip.Length, left));
                if (n <= 0) return;
                left -= n;
            }
        }
    }
}
