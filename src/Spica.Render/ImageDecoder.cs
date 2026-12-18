using System;
using System.Buffers;
using System.IO;
using StbImageSharp;

namespace Spica.Render;

internal sealed class ImageTooLargeException : Exception
{
    public ImageTooLargeException(string message) : base(message) { }
}

internal static class ImageDecoder
{
    internal const int MaxPixels = 16_000_000;
    internal const int MaxDimension = 8192;
    internal const long MaxFileBytes = 16 * 1024 * 1024;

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
        {
            bool decoded;
            try
            {
                decoded = PngDecoder.TryDecode(path, in spec, token, out result);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not ImageTooLargeException)
            {
                decoded = false;
                result = default;
            }
            if (decoded || token.Cancelled) return decoded;
            // 内置 PNG 解码器只覆盖 8 位 RGBA 非隔行 PNG，其余格式交给 StbImageSharp
            return TryDecodeWithStb(path, in spec, token, out result);
        }
        if (JpegDecoder.HasSignature(head[..read]))
        {
            bool decoded;
            try
            {
                decoded = JpegDecoder.TryDecode(path, in spec, token, out result);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not ImageTooLargeException)
            {
                decoded = false;
                result = default;
            }
            if (decoded || token.Cancelled) return decoded;
            // 内置 JPEG 解码器只覆盖 baseline，其他 JPEG 变体交给 StbImageSharp
            return TryDecodeWithStb(path, in spec, token, out result);
        }

        // 其他格式统一交给 StbImageSharp 尝试，失败时按解码失败处理（界面显示占位图）
        return TryDecodeWithStb(path, in spec, token, out result);
    }

    // 兜底解码只在图片线程执行；不支持或损坏的图片统一抛 InvalidDataException，由 ImageStore 标记失败
    private static bool TryDecodeWithStb(string path, in DecodeSpec spec, DecodeToken token,
        out DecodedImage result)
    {
        result = default;
        if (token.Cancelled) return false;
        if (new FileInfo(path).Length > MaxFileBytes)
            throw new InvalidDataException("Image file too large");
        byte[] data = File.ReadAllBytes(path);
        ImageResult image;
        try
        {
            image = ImageResult.FromMemory(data, ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("Unsupported image format", ex);
        }
        if (token.Cancelled) return false;
        if (image.Width <= 0 || image.Height <= 0)
            throw new InvalidDataException("Invalid image dimensions");
        if (image.Width > MaxDimension || image.Height > MaxDimension
            || (long)image.Width * image.Height > MaxPixels)
            throw new InvalidDataException("Image dimensions too large");
        int needed = image.Width * image.Height * 4;
        if (image.Data is null || image.Data.Length < needed)
            throw new InvalidDataException("Invalid image data");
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
