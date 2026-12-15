using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Native.Sdl;

namespace Spica.Platform.Fonts;

// SDL_ttf（FreeType）后端：跨平台兜底，也是 SPICA_RASTER=ttf 指定的实现
internal sealed unsafe class SdlTtfRasterizer : IFontRasterizer
{
    private readonly nint _font;
    private readonly int _ascent;
    private readonly int _lineHeight;
    private byte[] _alpha = Array.Empty<byte>();

    public int Ascent => _ascent;

    public int LineHeight => _lineHeight;

    public bool SupportsPhases => false;

    public bool SupportsKerning => true;

    public SdlTtfRasterizer(string fontPath, float size)
    {
        if (!Ttf.TTF_Init())
            throw new InvalidOperationException("TTF_Init failed");

        _font = OpenTtf(fontPath, size);
        if (_font == 0) throw new InvalidOperationException($"TTF_OpenFont failed: {fontPath}");

        _lineHeight = Ttf.TTF_GetFontHeight(_font);
        _ascent = Ttf.TTF_GetFontAscent(_font);
    }

    private static readonly nint PropFilename = Ansi("SDL_ttf.font.create.filename");
    private static readonly nint PropSize = Ansi("SDL_ttf.font.create.size");
    private static readonly nint PropFace = Ansi("SDL_ttf.font.create.face");
    private static bool _diagReported;

    private static nint Ansi(string s) => Marshal.StringToHGlobalAnsi(s);

    private static nint OpenTtf(string fontPath, float size)
    {
        int face = TtcFaces.PickFace(fontPath, PlatformFonts.UserLanguageTag());

        int n = Encoding.UTF8.GetByteCount(fontPath);
        byte* path = stackalloc byte[n + 1];
        fixed (char* src = fontPath) Encoding.UTF8.GetBytes(src, fontPath.Length, path, n);
        path[n] = 0;

        nint font;
        if (face == 0)
        {
            font = Ttf.TTF_OpenFont(path, size);
        }
        else
        {
            uint props = Ttf.SDL_CreateProperties();
            if (props == 0) return Ttf.TTF_OpenFont(path, size);
            try
            {
                Ttf.SDL_SetStringProperty(props, (byte*)PropFilename, path);
                Ttf.SDL_SetFloatProperty(props, (byte*)PropSize, size);
                Ttf.SDL_SetNumberProperty(props, (byte*)PropFace, face);
                font = Ttf.TTF_OpenFontWithProperties(props);
            }
            finally
            {
                Ttf.SDL_DestroyProperties(props);
            }
        }

        if (font != 0 && !_diagReported && Environment.GetEnvironmentVariable("SPICA_FONT_DIAG") is not null)
        {
            _diagReported = true;
            byte* family = Ttf.TTF_GetFontFamilyName(font);
            Console.WriteLine($"[FontBaker] {fontPath} face={face} family={Marshal.PtrToStringUTF8((nint)family)} size={size}");
        }
        return font;
    }

    public bool HasGlyph(int codepoint, out int glyph)
    {
        glyph = codepoint;
        return Ttf.TTF_FontHasGlyph(_font, (uint)codepoint);
    }

    public float Advance(int glyph)
    {
        int minx, maxx, miny, maxy, advance;
        if (!Ttf.TTF_GetGlyphMetrics(_font, (uint)glyph, &minx, &maxx, &miny, &maxy, &advance))
            return 0f;
        return advance;
    }

    public bool Rasterize(int glyph, out byte[] alpha, out int width, out int height,
        out float bearingX, out float bearingY, int phase = 0)
    {
        _ = phase;
        alpha = Array.Empty<byte>();
        width = height = 0;
        bearingX = bearingY = 0f;

        int minx, maxx, miny, maxy, advance;
        if (!Ttf.TTF_GetGlyphMetrics(_font, (uint)glyph, &minx, &maxx, &miny, &maxy, &advance))
            return false;

        if (maxx <= minx || maxy <= miny) return false;

        var fg = new Ttf.SDLColor { R = 255, G = 255, B = 255, A = 255 };
        var raw = Ttf.TTF_RenderGlyph_Blended(_font, (uint)glyph, fg);
        if (raw == null) return false;

        var surf = Ttf.SDL_ConvertSurface(raw, Ttf.PixelFormatRGBA8888);
        Ttf.SDL_DestroySurface(raw);
        if (surf == null) return false;

        try
        {
            int gx = Math.Max(0, minx);
            int gy = Math.Max(0, _ascent - maxy);
            int gx1 = Math.Min(surf->W, maxx);
            int gy1 = Math.Min(surf->H, _ascent - miny);

            int gw = gx1 - gx;
            int gh = gy1 - gy;
            if (gw <= 0 || gh <= 0) return false;

            int alphaLen = gw * gh;
            if (_alpha.Length < alphaLen) _alpha = new byte[alphaLen];
            alpha = _alpha;
            for (int y = 0; y < gh; y++)
            {
                byte* row = (byte*)surf->Pixels + (gy + y) * (surf->W * 4);
                for (int x = 0; x < gw; x++)
                    alpha[y * gw + x] = row[(gx + x) * 4 + 0];
            }

            width = gw;
            height = gh;
            bearingX = gx;
            bearingY = _ascent - gy;
            return true;
        }
        finally
        {
            Ttf.SDL_DestroySurface(surf);
        }
    }

    public bool TryGetKerning(int leftCodepoint, int rightCodepoint, out int kerning)
    {
        int k;
        bool ok = Ttf.TTF_GetGlyphKerning(_font, (uint)leftCodepoint, (uint)rightCodepoint, &k);
        kerning = k;
        return ok;
    }

    // 不调用 TTF_Quit，它会在 SDL_Quit 前拆掉状态导致 SIGSEGV
    public void Dispose()
    {
        if (_font != 0) Ttf.TTF_CloseFont(_font);
    }
}
