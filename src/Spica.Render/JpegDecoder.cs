using System;
using System.IO;

namespace Spica.Render;

// 内置解码器只处理 baseline，progressive 交给 ImageDecoder 兜底
internal sealed class ProgressiveJpegException : Exception
{
    internal ProgressiveJpegException() : base("Progressive JPEG is not supported") { }
}

internal static class JpegDecoder
{
    private static readonly byte[] ZigZag =
    [
        0, 1, 8, 16, 9, 2, 3, 10,
        17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34,
        27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36,
        29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46,
        53, 60, 61, 54, 47, 55, 62, 63,
    ];

    private static readonly float[] CosTable = BuildCosTable();

    internal static bool HasSignature(ReadOnlySpan<byte> head)
        => head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF;

    internal static bool TryDecode(string path, in DecodeSpec spec, DecodeToken token, out DecodedImage result)
    {
        result = default;
        if (new FileInfo(path).Length > ImageDecoder.MaxFileBytes)
            throw new InvalidDataException("JPEG file too large");
        byte[] data = File.ReadAllBytes(path);
        if (token.Cancelled) return false;

        Frame frame = Parse(data, token);
        if (token.Cancelled) return false;

        byte[] rgba = new byte[frame.Width * frame.Height * 4];
        if (!frame.WriteRgba(rgba, token)) return false;
        if (token.Cancelled) return false;

        return ImageDecoder.ResampleAndFinish(rgba, frame.Width, frame.Height, in spec, token, out result);
    }

    private static float[] BuildCosTable()
    {
        var table = new float[64];
        for (int u = 0; u < 8; u++)
            for (int x = 0; x < 8; x++)
                table[u * 8 + x] = (float)Math.Cos((2 * x + 1) * u * Math.PI / 16.0);
        return table;
    }

    private sealed class Component
    {
        public int Id;
        public int H = 1;
        public int V = 1;
        public int Tq;
        public int BlocksW;
        public int BlocksH;
        public int Stride;
        public byte[] Plane = Array.Empty<byte>();
        public byte[]? Quant;
        public HuffTable? Dc;
        public HuffTable? Ac;
        public int DcPred;
    }

    private sealed class Frame
    {
        public int Width;
        public int Height;
        public int MaxH = 1;
        public int MaxV = 1;
        public int McuCols;
        public int McuRows;
        public Component[] Comps = Array.Empty<Component>();
        public bool DirectRgb;

        public bool WriteRgba(byte[] rgba, DecodeToken token)
        {
            var c0 = Comps[0];
            for (int y = 0; y < Height; y++)
            {
                if ((y & 31) == 0 && token.Cancelled) return false;
                int sy0 = y * c0.V / MaxV;
                int base0 = sy0 * c0.Stride;
                if (Comps.Length == 1)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        int sx0 = x * c0.H / MaxH;
                        byte v = c0.Plane[base0 + sx0];
                        int o = (y * Width + x) * 4;
                        rgba[o] = v;
                        rgba[o + 1] = v;
                        rgba[o + 2] = v;
                        rgba[o + 3] = 255;
                    }
                    continue;
                }

                var c1 = Comps[1];
                var c2 = Comps[2];
                int base1 = (y * c1.V / MaxV) * c1.Stride;
                int base2 = (y * c2.V / MaxV) * c2.Stride;
                for (int x = 0; x < Width; x++)
                {
                    int sx0 = x * c0.H / MaxH;
                    int sx1 = x * c1.H / MaxH;
                    int sx2 = x * c2.H / MaxH;
                    int a = c0.Plane[base0 + sx0];
                    int b = c1.Plane[base1 + sx1];
                    int c = c2.Plane[base2 + sx2];

                    int r, g, bl;
                    if (DirectRgb)
                    {
                        r = a;
                        g = b;
                        bl = c;
                    }
                    else
                    {
                        float yy = a;
                        float cb = b - 128;
                        float cr = c - 128;
                        r = ClampByte((int)MathF.Round(yy + 1.402f * cr));
                        g = ClampByte((int)MathF.Round(yy - 0.344136f * cb - 0.714136f * cr));
                        bl = ClampByte((int)MathF.Round(yy + 1.772f * cb));
                    }

                    int o = (y * Width + x) * 4;
                    rgba[o] = (byte)r;
                    rgba[o + 1] = (byte)g;
                    rgba[o + 2] = (byte)bl;
                    rgba[o + 3] = 255;
                }
            }
            return true;
        }
    }

    private sealed class HuffTable
    {
        private readonly int[] _minCode = new int[17];
        private readonly int[] _maxCode = new int[17];
        private readonly int[] _valPtr = new int[17];
        private byte[] _values = Array.Empty<byte>();

        public void Build(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
        {
            _values = symbols.ToArray();
            int code = 0;
            int k = 0;
            for (int len = 1; len <= 16; len++)
            {
                int count = counts[len - 1];
                _valPtr[len] = k;
                _minCode[len] = code;
                _maxCode[len] = count == 0 ? -1 : code + count - 1;
                k += count;
                code = (code + count) << 1;
            }
        }

        public int Decode(BitReader reader)
        {
            int code = 0;
            for (int len = 1; len <= 16; len++)
            {
                code = (code << 1) | reader.ReadBit();
                int max = _maxCode[len];
                if (max >= 0 && code <= max && code >= _minCode[len])
                    return _values[_valPtr[len] + code - _minCode[len]];
            }
            throw new InvalidDataException("Invalid JPEG huffman code");
        }
    }

    private sealed class BitReader
    {
        private readonly byte[] _data;
        private int _pos;
        private int _bitBuf;
        private int _bitCount;

        public BitReader(byte[] data, int position)
        {
            _data = data;
            _pos = position;
        }

        public int Position => _pos;

        public int ReadBit()
        {
            if (_bitCount == 0)
            {
                _bitBuf = ReadEntropyByte();
                _bitCount = 8;
            }
            _bitCount--;
            return (_bitBuf >> _bitCount) & 1;
        }

        public int ReceiveBits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++)
                value = (value << 1) | ReadBit();
            return value;
        }

        public int ReceiveExtend(int count)
        {
            if (count <= 0) return 0;
            int value = ReceiveBits(count);
            if (value < (1 << (count - 1))) value += (-1 << count) + 1;
            return value;
        }

        public void SkipRestart()
        {
            _bitCount = 0;
            while (_pos < _data.Length && _data[_pos] == 0xFF) _pos++;
            if (_pos >= _data.Length) throw new InvalidDataException("Truncated JPEG restart marker");
            byte marker = _data[_pos++];
            if (marker < 0xD0 || marker > 0xD7)
                throw new InvalidDataException("Invalid JPEG restart marker");
        }

        private int ReadEntropyByte()
        {
            if (_pos >= _data.Length) throw new InvalidDataException("Truncated JPEG data");
            byte b = _data[_pos++];
            if (b == 0xFF)
            {
                if (_pos < _data.Length && _data[_pos] == 0x00)
                {
                    _pos++;
                    return 0xFF;
                }
                throw new InvalidDataException("Unexpected JPEG marker in scan data");
            }
            return b;
        }
    }

    private static Frame Parse(byte[] data, DecodeToken token)
    {
        if (data.Length < 4) throw new InvalidDataException("Truncated JPEG");
        Frame? frame = null;
        var quantTables = new byte[]?[4];
        var dcTables = new HuffTable?[4];
        var acTables = new HuffTable?[4];
        int restartInterval = 0;

        int pos = 2;
        while (pos < data.Length)
        {
            if (token.Cancelled) break;
            if (data[pos] != 0xFF)
            {
                pos++;
                continue;
            }
            while (pos < data.Length && data[pos] == 0xFF) pos++;
            if (pos >= data.Length) break;
            byte marker = data[pos++];
            if (marker == 0x00 || marker == 0xD8) continue;
            if (marker == 0xD9) break;
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;

            if (pos + 2 > data.Length) throw new InvalidDataException("Truncated JPEG marker");
            int len = (data[pos] << 8) | data[pos + 1];
            if (len < 2 || pos + len > data.Length) throw new InvalidDataException("Invalid JPEG segment length");
            int start = pos + 2;
            int end = pos + len;

            switch (marker)
            {
                case 0xDB:
                    ParseDqt(data, start, end, quantTables);
                    break;
                case 0xC0:
                case 0xC1:
                    frame = ParseSof(data, start, end);
                    break;
                case 0xC2:
                    throw new ProgressiveJpegException();
                case 0xC4:
                    ParseDht(data, start, end, dcTables, acTables);
                    break;
                case 0xDD:
                    if (start + 2 > end) throw new InvalidDataException("Invalid JPEG DRI segment");
                    restartInterval = (data[start] << 8) | data[start + 1];
                    break;
                case 0xDA:
                    if (frame is null) throw new InvalidDataException("JPEG scan before frame header");
                    var scan = ParseSos(data, start, end, frame, quantTables, dcTables, acTables);
                    var reader = new BitReader(data, end);
                    DecodeScan(reader, frame, scan, restartInterval, token);
                    pos = reader.Position;
                    continue;
                default:
                    break;
            }
            pos = end;
        }

        if (frame is null) throw new InvalidDataException("JPEG missing frame header");
        if (frame.Comps.Length != 1 && frame.Comps.Length != 3)
            throw new InvalidDataException("Unsupported JPEG component count");
        return frame;
    }

    private static void ParseDqt(byte[] data, int start, int end, byte[]?[] tables)
    {
        int pos = start;
        while (pos < end)
        {
            byte info = data[pos++];
            int precision = info >> 4;
            int id = info & 15;
            if (id > 3) throw new InvalidDataException("Invalid JPEG quant table id");
            var table = new byte[64];
            if (precision == 0)
            {
                if (pos + 64 > end) throw new InvalidDataException("Truncated JPEG quant table");
                for (int k = 0; k < 64; k++) table[ZigZag[k]] = data[pos + k];
                pos += 64;
            }
            else if (precision == 1)
            {
                if (pos + 128 > end) throw new InvalidDataException("Truncated JPEG quant table");
                for (int k = 0; k < 64; k++)
                {
                    int v = (data[pos + k * 2] << 8) | data[pos + k * 2 + 1];
                    table[ZigZag[k]] = (byte)Math.Min(255, v);
                }
                pos += 128;
            }
            else throw new InvalidDataException("Invalid JPEG quant table precision");
            tables[id] = table;
        }
    }

    private static void ParseDht(byte[] data, int start, int end, HuffTable?[] dc, HuffTable?[] ac)
    {
        int pos = start;
        while (pos < end)
        {
            byte info = data[pos++];
            int tableClass = info >> 4;
            int id = info & 15;
            if (id > 3) throw new InvalidDataException("Invalid JPEG huffman table id");
            if (pos + 16 > end) throw new InvalidDataException("Truncated JPEG huffman table");
            int total = 0;
            for (int i = 0; i < 16; i++) total += data[pos + i];
            if (pos + 16 + total > end) throw new InvalidDataException("Truncated JPEG huffman values");
            var table = new HuffTable();
            table.Build(data.AsSpan(pos, 16), data.AsSpan(pos + 16, total));
            pos += 16 + total;
            if (tableClass == 0) dc[id] = table;
            else ac[id] = table;
        }
    }

    private static Frame ParseSof(byte[] data, int start, int end)
    {
        if (start + 6 > end) throw new InvalidDataException("Truncated JPEG frame header");
        int precision = data[start];
        if (precision != 8) throw new InvalidDataException("Unsupported JPEG bit depth");
        int height = (data[start + 1] << 8) | data[start + 2];
        int width = (data[start + 3] << 8) | data[start + 4];
        int count = data[start + 5];
        if (width <= 0 || height <= 0) throw new InvalidDataException("Invalid JPEG dimensions");
        if (count < 1 || count > 4) throw new InvalidDataException("Unsupported JPEG component count");
        if (start + 6 + count * 3 > end) throw new InvalidDataException("Truncated JPEG frame components");
        if (width > ImageDecoder.MaxDimension || height > ImageDecoder.MaxDimension
            || (long)width * height > ImageDecoder.MaxPixels)
            throw new ImageTooLargeException("JPEG image too large");

        var frame = new Frame { Width = width, Height = height, Comps = new Component[count] };
        int maxH = 1, maxV = 1;
        for (int i = 0; i < count; i++)
        {
            int o = start + 6 + i * 3;
            int h = data[o + 1] >> 4;
            int v = data[o + 1] & 15;
            if (h < 1 || h > 4 || v < 1 || v > 4) throw new InvalidDataException("Invalid JPEG sampling factors");
            if (count == 1)
            {
                h = 1;
                v = 1;
            }
            frame.Comps[i] = new Component { Id = data[o], H = h, V = v, Tq = data[o + 2] };
            if (h > maxH) maxH = h;
            if (v > maxV) maxV = v;
        }

        frame.MaxH = maxH;
        frame.MaxV = maxV;
        frame.McuCols = (width + maxH * 8 - 1) / (maxH * 8);
        frame.McuRows = (height + maxV * 8 - 1) / (maxV * 8);
        for (int i = 0; i < count; i++)
        {
            var c = frame.Comps[i];
            c.BlocksW = frame.McuCols * c.H;
            c.BlocksH = frame.McuRows * c.V;
            c.Stride = c.BlocksW * 8;
            c.Plane = new byte[c.Stride * c.BlocksH * 8];
        }

        if (count == 3 && frame.Comps[0].Id == 'R' && frame.Comps[1].Id == 'G' && frame.Comps[2].Id == 'B')
            frame.DirectRgb = true;
        return frame;
    }

    private static Component[] ParseSos(byte[] data, int start, int end, Frame frame,
        byte[]?[] quantTables, HuffTable?[] dcTables, HuffTable?[] acTables)
    {
        if (start + 1 > end) throw new InvalidDataException("Truncated JPEG scan header");
        int count = data[start];
        if (count < 1 || count > frame.Comps.Length) throw new InvalidDataException("Invalid JPEG scan component count");
        if (start + 1 + count * 2 + 3 > end) throw new InvalidDataException("Truncated JPEG scan header");

        var scan = new Component[count];
        int pos = start + 1;
        for (int i = 0; i < count; i++)
        {
            int id = data[pos++];
            byte tables = data[pos++];
            Component? found = null;
            foreach (var c in frame.Comps)
                if (c.Id == id) { found = c; break; }
            if (found is null) throw new InvalidDataException("JPEG scan references unknown component");
            if (found.Tq >= quantTables.Length)
                throw new InvalidDataException("Invalid JPEG quant table id");
            int dcId = tables >> 4;
            int acId = tables & 15;
            if (dcId >= dcTables.Length || acId >= acTables.Length)
                throw new InvalidDataException("Invalid JPEG huffman table id");
            found.Quant = quantTables[found.Tq] ?? throw new InvalidDataException("JPEG missing quant table");
            found.Dc = dcTables[dcId] ?? throw new InvalidDataException("JPEG missing DC huffman table");
            found.Ac = acTables[acId] ?? throw new InvalidDataException("JPEG missing AC huffman table");
            scan[i] = found;
        }

        int ss = data[pos++];
        int se = data[pos++];
        int ahAl = data[pos++];
        if (ss != 0 || se != 63 || ahAl != 0)
            throw new InvalidDataException("Unsupported JPEG scan (progressive or arithmetic)");
        return scan;
    }

    private static void DecodeScan(BitReader reader, Frame frame, Component[] scan, int restartInterval,
        DecodeToken token)
    {
        foreach (var c in scan) c.DcPred = 0;

        bool interleaved = scan.Length > 1;
        int mcuCols;
        int mcuRows;
        if (interleaved)
        {
            mcuCols = frame.McuCols;
            mcuRows = frame.McuRows;
        }
        else
        {
            var c = scan[0];
            mcuCols = (frame.Width * c.H + frame.MaxH * 8 - 1) / (frame.MaxH * 8);
            mcuRows = (frame.Height * c.V + frame.MaxV * 8 - 1) / (frame.MaxV * 8);
        }

        int ordinal = 0;
        for (int my = 0; my < mcuRows; my++)
        {
            for (int mx = 0; mx < mcuCols; mx++)
            {
                if ((ordinal & 63) == 0 && token.Cancelled) return;
                if (restartInterval > 0 && ordinal > 0 && ordinal % restartInterval == 0)
                {
                    reader.SkipRestart();
                    foreach (var c in scan) c.DcPred = 0;
                }

                if (interleaved)
                {
                    foreach (var c in scan)
                    {
                        for (int v = 0; v < c.V; v++)
                            for (int h = 0; h < c.H; h++)
                                DecodeBlock(reader, c, mx * c.H + h, my * c.V + v);
                    }
                }
                else
                {
                    DecodeBlock(reader, scan[0], mx, my);
                }
                ordinal++;
            }
        }
    }

    private static void DecodeBlock(BitReader reader, Component comp, int blockX, int blockY)
    {
        Span<int> block = stackalloc int[64];
        block.Clear();

        var dc = comp.Dc!;
        int category = dc.Decode(reader);
        if (category > 15) throw new InvalidDataException("Invalid JPEG DC category");
        int diff = reader.ReceiveExtend(category);
        comp.DcPred += diff;
        byte[] quant = comp.Quant!;
        block[0] = comp.DcPred * quant[0];

        var ac = comp.Ac!;
        int k = 1;
        while (k < 64)
        {
            int rs = ac.Decode(reader);
            int size = rs & 15;
            int run = rs >> 4;
            if (size == 0)
            {
                if (run == 15)
                {
                    k += 16;
                    continue;
                }
                break;
            }
            k += run;
            if (k >= 64) throw new InvalidDataException("Invalid JPEG coefficient index");
            int zig = ZigZag[k];
            block[zig] = reader.ReceiveExtend(size) * quant[zig];
            k++;
        }

        Idct(block, comp.Plane, comp.Stride, blockX * 8, blockY * 8);
    }

    private static void Idct(ReadOnlySpan<int> block, byte[] plane, int stride, int destX, int destY)
    {
        Span<float> temp = stackalloc float[64];
        for (int v = 0; v < 8; v++)
        {
            int rowBase = v * 8;
            for (int x = 0; x < 8; x++)
            {
                float sum = 0f;
                for (int u = 0; u < 8; u++)
                {
                    float c = u == 0 ? 0.70710678f : 1f;
                    sum += c * block[rowBase + u] * CosTable[u * 8 + x];
                }
                temp[rowBase + x] = sum * 0.5f;
            }
        }

        for (int y = 0; y < 8; y++)
        {
            int destRow = (destY + y) * stride + destX;
            for (int x = 0; x < 8; x++)
            {
                float sum = 0f;
                for (int v = 0; v < 8; v++)
                {
                    float c = v == 0 ? 0.70710678f : 1f;
                    sum += c * temp[v * 8 + x] * CosTable[v * 8 + y];
                }
                int value = (int)MathF.Round(sum * 0.5f + 128f);
                if (value < 0) value = 0;
                else if (value > 255) value = 255;
                plane[destRow + x] = (byte)value;
            }
        }
    }

    private static int ClampByte(int v)
        => v < 0 ? 0 : v > 255 ? 255 : v;
}
