using System;

namespace Spica.Platform.Fonts;

internal static class FontRasterizers
{
    public static IFontRasterizer Create(string fontPath, float size)
    {
        if (OperatingSystem.IsMacOS())
            return new CoreTextBaker(fontPath, size);
        if (OperatingSystem.IsWindows())
        {
            IFontRasterizer? directWrite = DirectWriteBaker.TryCreate(fontPath, size);
            if (directWrite is not null) return directWrite;
            throw new InvalidOperationException($"DirectWrite 无法加载字体：{fontPath}");
        }

        throw new PlatformNotSupportedException(
            "当前平台没有可用的字形光栅器，目前仅支持 macOS（CoreText）和 Windows（DirectWrite）。");
    }
}
