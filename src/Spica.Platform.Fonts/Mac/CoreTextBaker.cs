using System;

namespace Spica.Platform.Fonts;

// 透明底白字会被 CG 判为浅字深底，墨量少 13.5%
// 铺不透明白底黑字取 255-R，避开 smoothing 开关
internal sealed unsafe class CoreTextBaker : IFontRasterizer
{
    private nint _font;
    private nint _colorSpace;
    private readonly int _ascent;
    private readonly int _lineHeight;
    private byte[] _rgba = Array.Empty<byte>();
    private byte[] _mask = Array.Empty<byte>();
    private byte[] _alpha = Array.Empty<byte>();

    public int Ascent => _ascent;
    public int LineHeight => _lineHeight;

    public bool SupportsPhases => true;

    public bool SupportsKerning => false;

    public CoreTextBaker(string fontPath, float size)
    {
        byte[] pathBytes = System.Text.Encoding.UTF8.GetByteCount(fontPath) switch
        {
            > 0 => System.Text.Encoding.UTF8.GetBytes(fontPath + "\0"),
            _ => Array.Empty<byte>(),
        };

        nint str = 0, url = 0, descriptors = 0;
        try
        {
            fixed (byte* p = pathBytes)
            {
                str = CoreText.CFStringCreateWithCString(0, p, CoreText.UTF8Encoding);
                url = CoreText.CFURLCreateWithFileSystemPath(0, str, 0, false);
            }
            descriptors = CoreText.CTFontManagerCreateFontDescriptorsFromURL(url);
            long descriptorCount = descriptors != 0 ? CoreText.CFArrayGetCount(descriptors) : 0;
            if (descriptorCount <= 0)
                throw new InvalidOperationException($"no font descriptor for: {fontPath}");

            int faceIndex = TtcFaces.PickFace(fontPath, PlatformFonts.UserLanguageTag());
            if (faceIndex >= descriptorCount) faceIndex = (int)descriptorCount - 1;
            nint descriptor = CoreText.CFArrayGetValueAtIndex(descriptors, faceIndex);
            _font = CoreText.CTFontCreateWithFontDescriptor(descriptor, size, 0);
            if (_font == 0) throw new InvalidOperationException($"CTFontCreateWithFontDescriptor failed: {fontPath}");
        }
        finally
        {
            if (descriptors != 0) CoreText.CFRelease(descriptors);
            if (url != 0) CoreText.CFRelease(url);
            if (str != 0) CoreText.CFRelease(str);
        }

        _colorSpace = CoreText.CGColorSpaceCreateDeviceRGB();
        _ascent = (int)Math.Ceiling(CoreText.CTFontGetAscent(_font));
        double descent = CoreText.CTFontGetDescent(_font);
        double leading = CoreText.CTFontGetLeading(_font);
        _lineHeight = (int)Math.Ceiling(_ascent + descent + leading);
    }

    public bool HasGlyph(int codepoint, out int glyph)
    {
        glyph = 0;
        if (codepoint < 0 || codepoint > 0x10FFFF) return false;
        if (codepoint <= 0xFFFF)
        {
            ushort ch = (ushort)codepoint;
            ushort g = 0;
            byte ok = CoreText.CTFontGetGlyphsForCharacters(_font, &ch, &g, 1);
            glyph = g;
            return ok != 0 && g != 0;
        }

        ushort* chars = stackalloc ushort[2];
        ushort* glyphs = stackalloc ushort[2];
        int v = codepoint - 0x10000;
        chars[0] = (ushort)(0xD800 + (v >> 10));
        chars[1] = (ushort)(0xDC00 + (v & 0x3FF));
        glyphs[0] = glyphs[1] = 0;
        byte okPair = CoreText.CTFontGetGlyphsForCharacters(_font, chars, glyphs, 2);
        glyph = glyphs[0];
        return okPair != 0 && glyphs[0] != 0;
    }

    public float Advance(int glyph)
    {
        ushort g = (ushort)glyph;
        CoreText.CGSize adv = default;
        CoreText.CTFontGetAdvancesForGlyphs(_font, CoreText.Horizontal, &g, &adv, 1);
        return (float)adv.Width;
    }

    public bool Rasterize(int glyphKey, out byte[] alpha, out int width, out int height,
        out float bearingX, out float bearingY, int phase = 0)
    {
        ushort glyph = (ushort)glyphKey;
        alpha = Array.Empty<byte>();
        width = height = 0;
        bearingX = bearingY = 0f;

        float phaseShift = phase * 0.25f;

        CoreText.CGRect bb = CoreText.CTFontGetBoundingRectsForGlyphs(_font, CoreText.Horizontal, &glyph, null, 1);
        if (bb.Size.Width <= 0 || bb.Size.Height <= 0) return false;

        const int pad = 2;
        int baseX = pad - (int)MathF.Floor((float)bb.Origin.X);
        int baseY = pad - (int)MathF.Floor((float)bb.Origin.Y);
        float right = baseX + phaseShift + (float)bb.Origin.X + (float)bb.Size.Width;
        float top = baseY + (float)bb.Origin.Y + (float)bb.Size.Height;
        int w = (int)MathF.Ceiling(right) + pad;
        int h = (int)MathF.Ceiling(top) + pad;
        if (w <= 0 || h <= 0) return false;
        int stride = (w * 4 + 15) & ~15;
        int rgbaLen = stride * h;
        if (_rgba.Length < rgbaLen) _rgba = new byte[rgbaLen];
        byte[] rgba = _rgba;
        nint ctx = 0;
        try
        {
            fixed (byte* p = rgba)
            {
                ctx = CoreText.CGBitmapContextCreate((nint)p, (nuint)w, (nuint)h, 8,
                    (nuint)stride, _colorSpace, CoreText.BitmapInfo);
                if (ctx == 0) return false;

                CoreText.CGContextSetShouldSubpixelPositionFonts(ctx, true);
                CoreText.CGContextSetShouldSubpixelQuantizeFonts(ctx, false);
                var identity = CoreText.Identity;
                CoreText.CGContextSetTextMatrix(ctx, identity);
                CoreText.CGContextSetTextPosition(ctx, 0, 0);

                CoreText.CGContextSetGrayFillColor(ctx, 1.0, 1.0);
                CoreText.CGContextFillRect(ctx, new CoreText.CGRect
                {
                    Origin = new CoreText.CGPoint { X = 0, Y = 0 },
                    Size = new CoreText.CGSize { Width = w, Height = h },
                });

                CoreText.CGContextSetGrayFillColor(ctx, 0.0, 1.0);
                var pen = new CoreText.CGPoint
                {
                    X = baseX + phaseShift,
                    Y = baseY,
                };
                CoreText.CTFontDrawGlyphs(_font, &glyph, &pen, 1, ctx);
            }

            // CG bitmap 是 top-down，不能再翻
            int maskLen = w * h;
            if (_mask.Length < maskLen) _mask = new byte[maskLen];
            byte[] mask = _mask;
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    byte r = rgba[y * stride + x * 4];
                    byte cov = (byte)(255 - r);
                    mask[y * w + x] = cov < 4 ? (byte)0 : cov;
                    if (cov < 4) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            if (maxX < 0) return false;
            width = maxX - minX + 1;
            height = maxY - minY + 1;
            int alphaLen = width * height;
            if (_alpha.Length < alphaLen) _alpha = new byte[alphaLen];
            alpha = _alpha;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    alpha[y * width + x] = mask[(minY + y) * w + (minX + x)];

            bearingX = minX - baseX - phaseShift;
            bearingY = h - minY - baseY;
            return true;
        }
        finally
        {
            if (ctx != 0) CoreText.ReleaseContext(ctx);
        }
    }

    public bool TryGetKerning(int leftCodepoint, int rightCodepoint, out int kerning)
    {
        _ = leftCodepoint;
        _ = rightCodepoint;
        kerning = 0;
        return false;
    }

    public void Dispose()
    {
        if (_colorSpace != 0) { CoreText.ReleaseColorSpace(_colorSpace); _colorSpace = 0; }
        if (_font != 0) { CoreText.CFRelease(_font); _font = 0; }
    }
}
