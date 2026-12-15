using System;

namespace Spica.Platform.Fonts;

internal static class FontRasterizers
{
    public static IFontRasterizer Create(string fontPath, float size)
    {
        string? forced = Environment.GetEnvironmentVariable("SPICA_RASTER");
        if (forced != "ttf")
        {
            if (OperatingSystem.IsMacOS())
                return new CoreTextBaker(fontPath, size);
            if (OperatingSystem.IsWindows())
            {
                IFontRasterizer? directWrite = DirectWriteBaker.TryCreate(fontPath, size);
                if (directWrite is not null) return directWrite;
            }
        }

        return new SdlTtfRasterizer(fontPath, size);
    }
}
