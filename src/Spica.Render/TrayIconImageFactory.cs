using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Render;

// 把应用位图转换为托盘/菜单栏使用的 RGBA 图标，统一处理缩放、alpha 模板与抗锯齿采样。
public static class TrayIconImageFactory
{
    public static TrayIconImage Create(PngImage source, int width, int height, Color? templateColor = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        var output = new Color[width * height];
        float scaleX = (float)source.Width / width;
        float scaleY = (float)source.Height / height;
        if (templateColor is { } template)
        {
            for (int y = 0; y < height; y++)
            {
                float sy0 = y * scaleY, sy1 = sy0 + scaleY;
                int iy0 = (int)sy0, iy1 = Math.Min(source.Height - 1, (int)MathF.Ceiling(sy1) - 1);
                for (int x = 0; x < width; x++)
                {
                    float sx0 = x * scaleX, sx1 = sx0 + scaleX;
                    int ix0 = (int)sx0, ix1 = Math.Min(source.Width - 1, (int)MathF.Ceiling(sx1) - 1);
                    float sum = 0f;
                    for (int sy = iy0; sy <= iy1; sy++)
                    {
                        float wy = MathF.Min(sy1, sy + 1) - MathF.Max(sy0, sy);
                        if (wy <= 0f) continue;
                        for (int sx = ix0; sx <= ix1; sx++)
                        {
                            float wx = MathF.Min(sx1, sx + 1) - MathF.Max(sx0, sx);
                            if (wx <= 0f) continue;
                            sum += source.Pixel(sx, sy).A / 255f * wx * wy;
                        }
                    }
                    if (sum <= 0f) continue;
                    byte alpha = (byte)Math.Clamp(sum / (scaleX * scaleY) * 255f + 0.5f, 0, 255);
                    if (alpha == 0) continue;
                    output[y * width + x] = new Color(template.R, template.G, template.B, alpha);
                }
            }
            return new TrayIconImage(width, height, output);
        }

        for (int y = 0; y < height; y++)
        {
            float sy0 = y * scaleY, sy1 = sy0 + scaleY;
            int iy0 = (int)sy0, iy1 = Math.Min(source.Height - 1, (int)MathF.Ceiling(sy1) - 1);
            for (int x = 0; x < width; x++)
            {
                float sx0 = x * scaleX, sx1 = sx0 + scaleX;
                int ix0 = (int)sx0, ix1 = Math.Min(source.Width - 1, (int)MathF.Ceiling(sx1) - 1);
                float sumR = 0f, sumG = 0f, sumB = 0f, sumA = 0f;
                for (int sy = iy0; sy <= iy1; sy++)
                {
                    float wy = MathF.Min(sy1, sy + 1) - MathF.Max(sy0, sy);
                    if (wy <= 0f) continue;
                    for (int sx = ix0; sx <= ix1; sx++)
                    {
                        float wx = MathF.Min(sx1, sx + 1) - MathF.Max(sx0, sx);
                        if (wx <= 0f) continue;
                        Color c = source.Pixel(sx, sy);
                        float a = c.A / 255f;
                        if (a <= 0f) continue;
                        float w = wx * wy * a;
                        sumR += c.R * w;
                        sumG += c.G * w;
                        sumB += c.B * w;
                        sumA += w;
                    }
                }
                if (sumA <= 0f) continue;
                float area = scaleX * scaleY;
                byte alpha = (byte)Math.Clamp(sumA / area * 255f + 0.5f, 0, 255);
                if (alpha == 0) continue;
                output[y * width + x] = new Color(
                    (byte)Math.Clamp(sumR / sumA + 0.5f, 0, 255),
                    (byte)Math.Clamp(sumG / sumA + 0.5f, 0, 255),
                    (byte)Math.Clamp(sumB / sumA + 0.5f, 0, 255),
                    alpha);
            }
        }
        return new TrayIconImage(width, height, output);
    }

    public static TrayIconImage CreateSquare(PngImage source, int size, Color? templateColor = null)
        => Create(source, size, size, templateColor);
}
