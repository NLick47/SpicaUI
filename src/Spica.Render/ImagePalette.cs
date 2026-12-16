using System;
using Spica.Abstractions;

namespace Spica.Render;

internal static class ImagePalette
{
    internal static (Color Top, Color Bottom) DominantColors(ReadOnlySpan<byte> abgr, int width, int height,
        int sampleGrid = 24, int iterations = 6)
    {
        int n = Math.Clamp(sampleGrid, 2, 64);
        int count = n * n;
        float[] px = new float[count * 3];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int sx = Math.Min(width - 1, (x * 2 + 1) * width / (n * 2));
                int sy = Math.Min(height - 1, (y * 2 + 1) * height / (n * 2));
                int o = (sy * width + sx) * 4;
                int d = (y * n + x) * 3;
                px[d] = abgr[o + 3];
                px[d + 1] = abgr[o + 2];
                px[d + 2] = abgr[o + 1];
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

    internal static void Blur(Span<byte> abgr, int width, int height, float radius)
    {
        int r = (int)MathF.Round(radius);
        if (r <= 0 || width <= 0 || height <= 0) return;
        if (r > Math.Max(width, height)) r = Math.Max(width, height);
        var tmp = new byte[abgr.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            BlurHorizontal(abgr, tmp, width, height, r);
            BlurVertical(tmp, abgr, width, height, r);
        }
    }

    private static void BlurHorizontal(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int r)
    {
        int window = r * 2 + 1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width * 4;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int i = -r; i <= r; i++)
                    sum += src[row + Math.Clamp(i, 0, width - 1) * 4 + c];
                for (int x = 0; x < width; x++)
                {
                    dst[row + x * 4 + c] = (byte)(sum / window);
                    int remove = Math.Max(0, x - r);
                    int add = Math.Min(width - 1, x + r + 1);
                    sum += src[row + add * 4 + c] - src[row + remove * 4 + c];
                }
            }
        }
    }

    private static void BlurVertical(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int r)
    {
        int window = r * 2 + 1;
        int stride = width * 4;
        for (int x = 0; x < width; x++)
        {
            int col = x * 4;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int i = -r; i <= r; i++)
                    sum += src[Math.Clamp(i, 0, height - 1) * stride + col + c];
                for (int y = 0; y < height; y++)
                {
                    dst[y * stride + col + c] = (byte)(sum / window);
                    int remove = Math.Max(0, y - r);
                    int add = Math.Min(height - 1, y + r + 1);
                    sum += src[add * stride + col + c] - src[remove * stride + col + c];
                }
            }
        }
    }

    internal static void RoundCorners(Span<byte> abgr, int width, int height, float ratio)
    {
        float r = Math.Clamp(ratio, 0f, 0.5f) * MathF.Min(width, height);
        if (r <= 0f) return;
        float cx0 = r, cy0 = r, cx1 = width - r, cy1 = height - r;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dx, dy;
                if (x < cx0 && y < cy0) { dx = x - cx0; dy = y - cy0; }
                else if (x > cx1 && y < cy0) { dx = x - cx1; dy = y - cy0; }
                else if (x < cx0 && y > cy1) { dx = x - cx0; dy = y - cy1; }
                else if (x > cx1 && y > cy1) { dx = x - cx1; dy = y - cy1; }
                else continue;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                float cover = Math.Clamp(r - dist + 0.5f, 0f, 1f);
                if (cover >= 1f) continue;
                int o = (y * width + x) * 4;
                abgr[o] = (byte)(abgr[o] * cover);
            }
        }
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
}
