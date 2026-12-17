using System;
using System.Buffers;
using System.IO;
using StbImageSharp;

namespace Spica.Render;

internal static class ImageDecoder
{
    internal static bool TryDecode(string path, in DecodeSpec spec, DecodeToken token, out DecodedImage result)
    {
        result = default;
        if (token.Cancelled) return false;

        Span<byte> head = stackalloc byte[8];
        int read;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 12,
                   FileOptions.SequentialScan))
        {
            read = fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        }

        if (PngDecoder.HasSignature(head[..read]))
            return PngDecoder.TryDecode(path, in spec, token, out result);
        if (JpegDecoder.HasSignature(head[..read]))
        {
            try
            {
                return JpegDecoder.TryDecode(path, in spec, token, out result);
            }
            catch (ProgressiveJpegException)
            {
                return TryDecodeProgressiveJpeg(path, in spec, token, out result);
            }
        }

        throw new InvalidDataException("Unsupported image format (expected PNG or JPEG)");
    }

    // 内置解码器只支持 baseline，progressive JPEG 走 StbImageSharp 兜底，只在图片线程解码
    private static bool TryDecodeProgressiveJpeg(string path, in DecodeSpec spec, DecodeToken token,
        out DecodedImage result)
    {
        result = default;
        if (token.Cancelled) return false;
        byte[] data = File.ReadAllBytes(path);
        var image = ImageResult.FromMemory(data, ColorComponents.RedGreenBlueAlpha);
        if (token.Cancelled || image.Width <= 0 || image.Height <= 0) return false;
        int needed = image.Width * image.Height * 4;
        if (image.Data is null || image.Data.Length < needed) return false;
        return ResampleAndFinish(image.Data, image.Width, image.Height, in spec, token, out result);
    }

    internal static bool ResampleAndFinish(byte[] rgba, int sw, int sh, in DecodeSpec spec,
        DecodeToken token, out DecodedImage result)
    {
        result = default;
        PngDecoder.ResolveGeometry(in spec, sw, sh, out int outW, out int outH,
            out float cropX0, out float cropY0, out float cropW, out float cropH);

        int byteLength = outW * outH * 4;
        byte[] output = ArrayPool<byte>.Shared.Rent(byteLength);
        Array.Clear(output, 0, byteLength);
        float[]? line = null;
        float[]? acc = null;
        bool keep = false;
        try
        {
            line = ArrayPool<float>.Shared.Rent(outW * 4);
            acc = ArrayPool<float>.Shared.Rent(outW * 4);
            Array.Clear(acc, 0, outW * 4);

            float spanX = cropW / outW;
            float spanY = cropH / outH;
            float invSpanX = 1f / spanX;
            int curOy = -1;
            float rowWeight = 0f;

            for (int sy = 0; sy < sh; sy++)
            {
                if ((sy & 31) == 0 && token.Cancelled) return false;

                float rowTop = sy;
                float rowBottom = sy + 1;
                float y0 = MathF.Max(rowTop, cropY0);
                float y1 = MathF.Min(rowBottom, cropY0 + cropH);
                if (y1 <= y0) continue;

                PngDecoder.BuildHorizontalLine(rgba.AsSpan(sy * sw * 4), sw, cropX0, spanX, invSpanX, line, outW);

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
                        if (curOy >= 0) PngDecoder.FinalizeRow(acc, outW, rowWeight, output, curOy, byteLength);
                        curOy = oy;
                        rowWeight = 0f;
                        Array.Clear(acc, 0, outW * 4);
                    }
                    for (int i = 0; i < outW * 4; i++) acc![i] += line![i] * overlap;
                    rowWeight += overlap;
                }
            }

            if (curOy >= 0) PngDecoder.FinalizeRow(acc, outW, rowWeight, output, curOy, byteLength);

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
            if (line is not null) ArrayPool<float>.Shared.Return(line);
            if (acc is not null) ArrayPool<float>.Shared.Return(acc);
            if (!keep) ArrayPool<byte>.Shared.Return(output);
        }
    }
}
