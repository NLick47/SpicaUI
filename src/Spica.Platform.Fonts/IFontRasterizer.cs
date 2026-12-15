using System;

namespace Spica.Platform.Fonts;

// 平台原生文本光栅器（CoreText / DirectWrite / SDL_ttf）的统一契约
internal interface IFontRasterizer : IDisposable
{
    int Ascent { get; }

    int LineHeight { get; }

    bool SupportsPhases { get; }

    bool SupportsKerning { get; }

    bool HasGlyph(int codepoint, out int glyph);

    float Advance(int glyph);

    bool Rasterize(int glyph, out byte[] alpha, out int width, out int height,
        out float bearingX, out float bearingY, int phase);

    bool TryGetKerning(int leftCodepoint, int rightCodepoint, out int kerning);
}
