using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Spica.Platform.Fonts;

// Windows 原生文本光栅器：DirectWrite（IDWriteFactory2 灰度抗锯齿）。
// 不引入 COM 包装层，直接按 vtable 调用；工厂进程内共享，字体句柄随 FontBaker 释放。
// vtable 槽位按 Windows SDK dwrite.h / dwrite_2.h 的接口继承顺序：
//   IDWriteFactory 3..23，IDWriteFactory1 24..25，IDWriteFactory2 26..30
//   IDWriteFontFace 3..17，IDWriteFontFace1 18..29
internal sealed unsafe class DirectWriteBaker : IFontRasterizer
{
    private const int ComSlotRelease = 2;
    private const int FactorySlotCreateFontFileReference = 7;
    private const int FactorySlotCreateFontFace = 9;
    private const int Factory2SlotCreateGlyphRunAnalysis = 30;

    private const int FontFaceSlotGetMetrics = 8;
    private const int FontFaceSlotGetDesignGlyphMetrics = 10;
    private const int FontFaceSlotGetGlyphIndices = 11;
    private const int FontFace1SlotGetKerningPairAdjustments = 25;
    private const int FontFace1SlotHasKerningPairs = 26;

    private const int GlyphRunAnalysisSlotGetAlphaTextureBounds = 3;
    private const int GlyphRunAnalysisSlotCreateAlphaTexture = 4;

    private const int FontFaceTypeCff = 0;
    private const int FontFaceTypeTrueType = 1;
    private const int FontFaceTypeOpenTypeCollection = 2;

    private const int RenderingModeNatural = 4;
    private const int MeasuringModeNatural = 0;
    private const int GridFitModeEnabled = 2;
    private const int TextAntialiasModeGrayscale = 1;
    private const int TextureTypeAliased1x1 = 0;

    private static readonly object FactoryLock = new();
    private static readonly Guid IidFactory = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
    private static readonly Guid IidFactory2 = new("0439fc60-ca44-4994-8dee-3a9af7b732ec");
    private static readonly Guid IidFontFace1 = new("a71efdb4-9fdb-4838-ad90-cfc3be8c3daf");
    private static bool _factoryInitialized;
    private static nint _factory;
    private static nint _factory2;

    [StructLayout(LayoutKind.Sequential)]
    private struct FontMetrics
    {
        public ushort DesignUnitsPerEm;
        public ushort Ascent;
        public ushort Descent;
        public short LineGap;
        public ushort CapHeight;
        public ushort XHeight;
        public short UnderlinePosition;
        public ushort UnderlineThickness;
        public short StrikethroughPosition;
        public ushort StrikethroughThickness;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphMetrics
    {
        public int LeftSideBearing;
        public uint AdvanceWidth;
        public int RightSideBearing;
        public int TopSideBearing;
        public uint AdvanceHeight;
        public int BottomSideBearing;
        public int VerticalOriginY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphOffset
    {
        public float AdvanceOffset;
        public float AscenderOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphRun
    {
        public nint FontFace;
        public float FontEmSize;
        public uint GlyphCount;
        public ushort* GlyphIndices;
        public float* GlyphAdvances;
        public GlyphOffset* GlyphOffsets;
        public int IsSideways;
        public uint BidiLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwrite.dll")]
    private static extern int DWriteCreateFactory(int factoryType, Guid* iid, nint* factory);

    private readonly nint _face;
    private readonly nint _face1;
    private readonly float _size;
    private readonly float _scale;
    private readonly int _ascent;
    private readonly int _lineHeight;
    private readonly bool _supportsKerning;
    private readonly Dictionary<int, int>? _glyphIds;
    private byte[] _mask = Array.Empty<byte>();
    private byte[] _alpha = Array.Empty<byte>();

    public int Ascent => _ascent;

    public int LineHeight => _lineHeight;

    public bool SupportsPhases => true;

    public bool SupportsKerning => _supportsKerning;

    private DirectWriteBaker(nint face, nint face1, bool supportsKerning, float size, FontMetrics metrics)
    {
        _face = face;
        _face1 = face1;
        _supportsKerning = supportsKerning;
        _glyphIds = supportsKerning ? new Dictionary<int, int>() : null;
        _size = size;
        _scale = size / metrics.DesignUnitsPerEm;

        double ascent = metrics.Ascent * _scale;
        double descent = metrics.Descent * _scale;
        double lineGap = metrics.LineGap * _scale;
        _ascent = (int)Math.Ceiling(ascent);
        _lineHeight = Math.Max(_ascent + 1, (int)Math.Ceiling(ascent + descent + lineGap));
    }

    public static IFontRasterizer? TryCreate(string fontPath, float size)
    {
        if (EnsureFactory() == 0) return null;
        nint factory = _factory;

        nint file = 0;
        nint face = 0;
        try
        {
            string path = fontPath + "\0";
            fixed (char* p = path)
            {
                var createFile = (delegate* unmanaged[Stdcall]<nint, char*, void*, nint*, int>)
                    VTable(factory)[FactorySlotCreateFontFileReference];
                if (createFile(factory, p, null, &file) < 0 || file == 0) return null;
            }

            int faceIndex = TtcFaces.PickFace(fontPath, PlatformFonts.UserLanguageTag());
            bool collection = fontPath.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                || fontPath.EndsWith(".otc", StringComparison.OrdinalIgnoreCase);
            int faceType = collection ? FontFaceTypeOpenTypeCollection : FontFaceTypeTrueType;
            face = CreateFace(factory, file, faceType, faceIndex);
            if (face == 0 && !collection)
                face = CreateFace(factory, file, FontFaceTypeCff, faceIndex);
            if (face == 0) return null;

            var getMetrics = (delegate* unmanaged[Stdcall]<nint, FontMetrics*, void>)
                VTable(face)[FontFaceSlotGetMetrics];
            FontMetrics metrics;
            getMetrics(face, &metrics);
            if (metrics.DesignUnitsPerEm == 0)
            {
                Release(face);
                return null;
            }

            nint face1 = 0;
            bool supportsKerning = false;
            Guid face1Iid = IidFontFace1;
            var queryFace1 = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)VTable(face)[0];
            if (queryFace1(face, &face1Iid, &face1) >= 0 && face1 != 0)
            {
                var hasKerning = (delegate* unmanaged[Stdcall]<nint, int>)
                    VTable(face1)[FontFace1SlotHasKerningPairs];
                supportsKerning = hasKerning(face1) != 0;
            }

            return new DirectWriteBaker(face, face1, supportsKerning, size, metrics);
        }
        finally
        {
            if (file != 0) Release(file);
        }
    }

    private static nint CreateFace(nint factory, nint file, int faceType, int faceIndex)
    {
        nint face = 0;
        var createFace = (delegate* unmanaged[Stdcall]<nint, int, uint, nint*, uint, int, nint*, int>)
            VTable(factory)[FactorySlotCreateFontFace];
        int hr = createFace(factory, faceType, 1, &file, (uint)faceIndex, 0, &face);
        return hr >= 0 && face != 0 ? face : 0;
    }

    private static nint EnsureFactory()
    {
        if (_factoryInitialized) return _factory2;
        lock (FactoryLock)
        {
            if (_factoryInitialized) return _factory2;
            _factoryInitialized = true;
            try
            {
                Guid iid = IidFactory;
                nint factory = 0;
                if (DWriteCreateFactory(0, &iid, &factory) < 0 || factory == 0) return 0;
                _factory = factory;

                Guid iid2 = IidFactory2;
                nint factory2 = 0;
                var query = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)VTable(factory)[0];
                if (query(factory, &iid2, &factory2) >= 0) _factory2 = factory2;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return _factory2;
        }
    }

    public bool HasGlyph(int codepoint, out int glyph)
    {
        glyph = 0;
        if (codepoint < 0 || codepoint > 0x10FFFF) return false;

        uint cp = (uint)codepoint;
        ushort g = 0;
        var getIndices = (delegate* unmanaged[Stdcall]<nint, uint*, uint, ushort*, int>)
            VTable(_face)[FontFaceSlotGetGlyphIndices];
        int hr = getIndices(_face, &cp, 1, &g);
        glyph = g;
        if (hr >= 0 && g != 0 && g != 0xFFFF)
        {
            if (_glyphIds is not null) _glyphIds[codepoint] = g;
            return true;
        }
        return false;
    }

    public float Advance(int glyph) => GetAdvance(glyph);

    private float GetAdvance(int glyphKey)
    {
        ushort glyph = (ushort)glyphKey;
        GlyphMetrics metrics;
        var getMetrics = (delegate* unmanaged[Stdcall]<nint, ushort*, uint, GlyphMetrics*, int, int>)
            VTable(_face)[FontFaceSlotGetDesignGlyphMetrics];
        if (getMetrics(_face, &glyph, 1, &metrics, 0) < 0) return 0f;
        return metrics.AdvanceWidth * _scale;
    }

    public bool Rasterize(int glyphKey, out byte[] alpha, out int width, out int height,
        out float bearingX, out float bearingY, int phase = 0)
    {
        ushort glyph = (ushort)glyphKey;
        alpha = Array.Empty<byte>();
        width = height = 0;
        bearingX = bearingY = 0f;

        float advance = GetAdvance(glyph);
        float phaseShift = phase * 0.25f;

        GlyphRun run = default;
        run.FontFace = _face;
        run.FontEmSize = _size;
        run.GlyphCount = 1;
        run.GlyphIndices = &glyph;
        run.GlyphAdvances = &advance;
        run.GlyphOffsets = null;
        run.IsSideways = 0;
        run.BidiLevel = 0;

        nint factory2 = EnsureFactory();
        if (factory2 == 0) return false;
        nint analysis = 0;
        var createAnalysis = (delegate* unmanaged[Stdcall]<nint, GlyphRun*, void*, int, int, int, int, float, float, nint*, int>)
            VTable(factory2)[Factory2SlotCreateGlyphRunAnalysis];
        int hr = createAnalysis(factory2, &run, null, RenderingModeNatural, MeasuringModeNatural,
            GridFitModeEnabled, TextAntialiasModeGrayscale, phaseShift, 0f, &analysis);
        if (hr < 0 || analysis == 0) return false;

        try
        {
            TextureRect bounds;
            var getBounds = (delegate* unmanaged[Stdcall]<nint, int, TextureRect*, int>)
                VTable(analysis)[GlyphRunAnalysisSlotGetAlphaTextureBounds];
            if (getBounds(analysis, TextureTypeAliased1x1, &bounds) < 0) return false;

            int bw = bounds.Right - bounds.Left;
            int bh = bounds.Bottom - bounds.Top;
            if (bw <= 0 || bh <= 0) return false;

            int maskLen = bw * bh;
            if (_mask.Length < maskLen) _mask = new byte[maskLen];
            byte[] mask = _mask;
            fixed (byte* p = mask)
            {
                var createTexture = (delegate* unmanaged[Stdcall]<nint, int, TextureRect*, byte*, uint, int>)
                    VTable(analysis)[GlyphRunAnalysisSlotCreateAlphaTexture];
                if (createTexture(analysis, TextureTypeAliased1x1, &bounds, p, (uint)mask.Length) < 0)
                    return false;
            }

            int minX = bw, minY = bh, maxX = -1, maxY = -1;
            for (int y = 0; y < bh; y++)
            {
                for (int x = 0; x < bw; x++)
                {
                    if (mask[y * bw + x] == 0) continue;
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
                Buffer.BlockCopy(mask, (minY + y) * bw + minX, alpha, y * width, width);

            bearingX = bounds.Left + minX - phaseShift;
            bearingY = -(bounds.Top + minY);
            return true;
        }
        finally
        {
            Release(analysis);
        }
    }

    public bool TryGetKerning(int leftCodepoint, int rightCodepoint, out int kerning)
    {
        kerning = 0;
        if (!_supportsKerning) return false;
        if (!ResolveGlyphId(leftCodepoint, out int left) || !ResolveGlyphId(rightCodepoint, out int right))
            return false;

        ushort* glyphs = stackalloc ushort[2];
        glyphs[0] = (ushort)left;
        glyphs[1] = (ushort)right;
        int* adjustments = stackalloc int[2];
        var getKerning = (delegate* unmanaged[Stdcall]<nint, uint, ushort*, int*, int>)
            VTable(_face1)[FontFace1SlotGetKerningPairAdjustments];
        if (getKerning(_face1, 2, glyphs, adjustments) < 0) return false;

        int pixels = (int)MathF.Round(adjustments[0] * _scale);
        if (pixels == 0) return false;
        kerning = pixels;
        return true;
    }

    private bool ResolveGlyphId(int codepoint, out int glyph)
    {
        if (_glyphIds is not null && _glyphIds.TryGetValue(codepoint, out glyph)) return true;
        return HasGlyph(codepoint, out glyph);
    }

    public void Dispose()
    {
        if (_face1 != 0)
        {
            Release(_face1);
        }
        if (_face != 0)
        {
            Release(_face);
        }
    }

    private static void** VTable(nint obj) => *(void***)obj;

    private static void Release(nint obj)
    {
        if (obj == 0) return;
        var release = (delegate* unmanaged[Stdcall]<nint, uint>)VTable(obj)[ComSlotRelease];
        release(obj);
    }
}
