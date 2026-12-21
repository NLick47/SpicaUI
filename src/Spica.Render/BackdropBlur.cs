using System;
using Spica.Abstractions;

namespace Spica.Render;

// 一帧只提交一次，底图比画面晚一帧
public sealed class BackdropBlur : IBackdrop
{
    private const int MaxSlots = 4;
    private const int BoxRadius = 4;
    private const int Passes = 3;

    private readonly Atlas _atlas;
    private readonly IRenderBackend _backend;
    private readonly Slot[] _slots = new Slot[MaxSlots];
    private readonly Rect[] _requested = new Rect[MaxSlots];
    private int _slotCount;
    private int _requestedCount;
    private byte[] _read = [];
    private byte[] _small = [];
    private byte[] _scratch = [];
    private byte[] _out = [];

    private struct Slot
    {
        public Rect Rect;
        public Rect Area;
        public int W, H;
        public int AllocW, AllocH;
        public AtlasRect Alloc;
        public AtlasRect Src;
    }

    public BackdropBlur(Atlas atlas, IRenderBackend backend)
    {
        _atlas = atlas;
        _backend = backend;
    }

    public bool HasRequests => _requestedCount > 0;

    public bool TryGet(in Rect rect, out AtlasRect src, out Rect area)
    {
        for (int i = 0; i < _slotCount; i++)
        {
            ref var slot = ref _slots[i];
            if (slot.W > 0 && Near(slot.Rect, rect))
            {
                src = slot.Src;
                area = slot.Area;
                return true;
            }
        }
        src = default;
        area = default;
        return false;
    }

    public void Request(in Rect rect)
    {
        for (int i = 0; i < _requestedCount; i++)
            if (Near(_requested[i], rect)) return;
        if (_requestedCount < MaxSlots) _requested[_requestedCount++] = rect;
    }

    // 提交之后调用，读回并模糊这一帧登记的区域
    public void Capture(float viewportW, float viewportH, float dpi)
    {
        for (int i = 0; i < _requestedCount; i++) Capture(_requested[i], viewportW, viewportH, dpi);
        _requestedCount = 0;
    }

    private void Capture(in Rect rect, float viewportW, float viewportH, float dpi)
    {
        if (dpi <= 0f) dpi = 1f;
        int down = Math.Max(1, (int)MathF.Round(dpi * 3f));
        float grow = down / dpi;

        float x0 = MathF.Max(0f, rect.X - grow), y0 = MathF.Max(0f, rect.Y - grow);
        float x1 = MathF.Min(viewportW, rect.Right + grow), y1 = MathF.Min(viewportH, rect.Bottom + grow);
        if (x1 - x0 < 1f || y1 - y0 < 1f) return;
        var area = new Rect(x0, y0, x1 - x0, y1 - y0);

        int expect = ((int)MathF.Ceiling(area.W * dpi) + 2) * ((int)MathF.Ceiling(area.H * dpi) + 2) * 4;
        if (_read.Length < expect) _read = new byte[expect];
        if (!_backend.ReadPixels(area, _read, out int w, out int h)) return;

        int sw = Math.Max(1, w / down), sh = Math.Max(1, h / down);
        int smallLen = sw * sh * 3;
        if (_small.Length < smallLen)
        {
            _small = new byte[smallLen];
            _scratch = new byte[smallLen];
        }
        Downsample(_read, w, h, down, sw, sh, _small);
        for (int pass = 0; pass < Passes; pass++)
        {
            BoxH(_small, _scratch, sw, sh);
            BoxV(_scratch, _small, sw, sh);
        }

        int index = -1;
        for (int i = 0; i < _slotCount; i++)
            if (Near(_slots[i].Rect, rect)) { index = i; break; }
        if (index < 0)
        {
            if (_slotCount < MaxSlots) index = _slotCount++;
            else
            {
                // 槽位满了顶掉最早的，它的位置这帧已经没人用
                for (int i = 1; i < _slotCount; i++) _slots[i - 1] = _slots[i];
                index = _slotCount - 1;
                _slots[index] = default;
            }
        }

        ref var slot = ref _slots[index];
        if (slot.AllocW < sw || slot.AllocH < sh)
        {
            int size = _atlas.Size;
            int allocW = Math.Min(size, Math.Max((sw + 63) & ~63, slot.AllocW > 0 ? slot.AllocW * 3 / 2 : 0));
            int allocH = Math.Min(size, Math.Max((sh + 63) & ~63, slot.AllocH > 0 ? slot.AllocH * 3 / 2 : 0));
            if (allocW < sw) allocW = sw;
            if (allocH < sh) allocH = sh;
            if (!_atlas.TryAllocateIcon(allocW, allocH, out slot.Alloc))
            {
                slot = default;
                return;
            }
            slot.AllocW = allocW;
            slot.AllocH = allocH;
        }
        slot.Src = new AtlasRect(slot.Alloc.X, slot.Alloc.Y, sw, sh, _atlas.Size, _atlas.Size);
        slot.W = sw;
        slot.H = sh;
        slot.Rect = rect;
        slot.Area = area;

        // 图集是 ABGR，读回来是 BGRA
        int outLen = sw * sh * 4;
        if (_out.Length < outLen) _out = new byte[outLen];
        for (int i = 0, o = 0, s = 0; i < sw * sh; i++, o += 4, s += 3)
        {
            _out[o] = 255;
            _out[o + 1] = _small[s + 2];
            _out[o + 2] = _small[s + 1];
            _out[o + 3] = _small[s];
        }
        _atlas.Blit(slot.Src, _out.AsSpan(0, outLen), sw, sh);
    }

    internal void Clear()
    {
        _slotCount = 0;
        _requestedCount = 0;
        Array.Clear(_slots);
    }

    private static bool Near(in Rect a, in Rect b)
        => MathF.Abs(a.X - b.X) < 0.5f && MathF.Abs(a.Y - b.Y) < 0.5f
        && MathF.Abs(a.W - b.W) < 0.5f && MathF.Abs(a.H - b.H) < 0.5f;

    // 稀疏采样求平均即可，反正后面要糊
    private static void Downsample(byte[] src, int w, int h, int down, int sw, int sh, byte[] dst)
    {
        int step = Math.Max(1, down / 2);
        for (int y = 0; y < sh; y++)
        {
            for (int x = 0; x < sw; x++)
            {
                int r = 0, g = 0, b = 0, n = 0;
                for (int dy = 0; dy < down; dy += step)
                {
                    int row = Math.Min(h - 1, y * down + dy) * w;
                    for (int dx = 0; dx < down; dx += step)
                    {
                        int o = (row + Math.Min(w - 1, x * down + dx)) * 4;
                        b += src[o];
                        g += src[o + 1];
                        r += src[o + 2];
                        n++;
                    }
                }
                int d = (y * sw + x) * 3;
                dst[d] = (byte)(r / n);
                dst[d + 1] = (byte)(g / n);
                dst[d + 2] = (byte)(b / n);
            }
        }
    }

    private static void BoxH(byte[] src, byte[] dst, int w, int h)
    {
        const int D = 2 * BoxRadius + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 3;
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int i = -BoxRadius; i <= BoxRadius; i++)
                    sum += src[row + Math.Clamp(i, 0, w - 1) * 3 + c];
                for (int x = 0; x < w; x++)
                {
                    dst[row + x * 3 + c] = (byte)(sum / D);
                    sum += src[row + Math.Min(w - 1, x + BoxRadius + 1) * 3 + c]
                        - src[row + Math.Max(0, x - BoxRadius) * 3 + c];
                }
            }
        }
    }

    private static void BoxV(byte[] src, byte[] dst, int w, int h)
    {
        const int D = 2 * BoxRadius + 1;
        int stride = w * 3;
        for (int x = 0; x < w; x++)
        {
            int col = x * 3;
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int i = -BoxRadius; i <= BoxRadius; i++)
                    sum += src[Math.Clamp(i, 0, h - 1) * stride + col + c];
                for (int y = 0; y < h; y++)
                {
                    dst[y * stride + col + c] = (byte)(sum / D);
                    sum += src[Math.Min(h - 1, y + BoxRadius + 1) * stride + col + c]
                        - src[Math.Max(0, y - BoxRadius) * stride + col + c];
                }
            }
        }
    }
}
