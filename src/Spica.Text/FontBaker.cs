using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;
using Spica.Render;

namespace Spica.Text;

public sealed unsafe class FontBaker : IDisposable
{
    private readonly nint _font;
    private readonly CoreTextBaker? _ct;
    private readonly Atlas _atlas;
    private readonly GlyphTable _table;
    private readonly bool _useCoreText;
    private readonly int _phaseCount;
    private readonly bool _isBold;

    public GlyphTable Table => _table;

    public static FontBaker CreateSibling(Atlas atlas, string fontPath, float size,
        ReadOnlySpan<char> textToBake, int codepointCapacity = 65536,
        int phaseCount = GlyphTable.PhaseCount)
    {
        var b = new FontBaker(atlas, fontPath, size, codepointCapacity, phaseCount);
        b.BakeText(textToBake);
        b.BakeKerning();
        b.EnableOnDemand();
        return b;
    }
    public float Size { get; }

    private bool _onDemandEnabled;
    private static bool _atlasFullReported;

    // 图集的字形区满了：宿主据此回收按需烘的字形
    private readonly System.Collections.Generic.List<int> _evictable = new();
    private int _startupCount;

    // 图集的字形区满了：宿主据此回收按需烘的字形
    public static bool EvictRequested { get; set; }

    public void EnableOnDemand()
    {
        if (_onDemandEnabled) return;
        _onDemandEnabled = true;
        _table.OnDemandBaker = cp => Bake(cp);
    }

    // 之后的字形都可回收
    public void MarkStartup() => _startupCount = _evictable.Count;

    // 回收后的字形由调用方回卷图集
    public void RewindOnDemand()
    {
        for (int i = _evictable.Count - 1; i >= _startupCount; i--) _table.Clear(_evictable[i]);
        _evictable.RemoveRange(_startupCount, _evictable.Count - _startupCount);
    }

    public FontBaker(Atlas atlas, string fontPath, float size, int codepointCapacity = 65536,
        int phaseCount = GlyphTable.PhaseCount, bool isBold = false)
    {
        _atlas = atlas;
        _isBold = isBold;
        Size = size;
        _phaseCount = Math.Clamp(phaseCount, 1, GlyphTable.PhaseCount);

        // Linux/Windows 上 CoreText 不可用，统一走 SDL_ttf
        string? forced = Environment.GetEnvironmentVariable("SPICA_RASTER");
        _useCoreText = OperatingSystem.IsMacOS() && forced != "ttf";

        if (_useCoreText)
        {
            _ct = new CoreTextBaker(fontPath, size);
            _table = new GlyphTable(codepointCapacity, _ct.LineHeight, _ct.Ascent, size, _phaseCount, _isBold);
            return;
        }

        if (!Ttf.TTF_Init())
            throw new InvalidOperationException("TTF_Init failed");

        _font = OpenTtf(fontPath, size);
        if (_font == 0) throw new InvalidOperationException($"TTF_OpenFont failed: {fontPath}");

        int lineH = Ttf.TTF_GetFontHeight(_font);
        int ascent = Ttf.TTF_GetFontAscent(_font);
        _table = new GlyphTable(codepointCapacity, lineH, ascent, size, _phaseCount, _isBold);
    }

    private static readonly nint PropFilename = Ansi("SDL_ttf.font.create.filename");
    private static readonly nint PropSize = Ansi("SDL_ttf.font.create.size");
    private static readonly nint PropFace = Ansi("SDL_ttf.font.create.face");
    private static bool _diagReported;

    private static nint Ansi(string s) => Marshal.StringToHGlobalAnsi(s);

    private static nint OpenTtf(string fontPath, float size)
    {
        int face = TtcFaces.PickFace(fontPath, TtcFaces.CurrentLanguageTag());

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

    public unsafe void BakeKerning()
    {
        // CoreText 没有 kern 查询 API，CTLine/CTRun 反推太慢
        if (_useCoreText) return;

        var used = new System.Collections.Generic.List<int>();
        for (int cp = 0; cp < _table.Capacity; cp++)
            if (_table.Get(cp).IsBaked) used.Add(cp);

        if (used.Count == 0) return;

        foreach (int a in used)
        {
            foreach (int b in used)
            {
                int k;
                if (Ttf.TTF_GetGlyphKerning(_font, (uint)a, (uint)b, &k) && k != 0)
                    _table.AddKern(a, b, k);
            }
        }
    }

    public void BakeRange(int from, int to)
    {
        for (int cp = from; cp <= to; cp++) Bake(cp);
    }

    public void BakeText(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n' || c == '\r') continue;
            Bake(c);
        }
    }

    public bool Bake(int codepoint)
    {
        ref readonly var existing = ref _table.Get(codepoint);
        if (existing.IsBaked) return true;
        // 字体没有这个字就不再重试，否则每帧都问一遍
        if (existing.Missing) return false;
        // 空白字形（空格）没有位图，但宽度已经量过；不拦住的话每帧都会重烘并再记一次可回收
        if (existing.Advance > 0f) return true;

        if (codepoint < 0 || codepoint > _table.Capacity - 1) return false;

        bool baked = _useCoreText ? BakeCoreText(codepoint) : BakeTtf(codepoint);
        // 部分相位烘了也要记上，回收时才不会留下失效矩形
        if (baked || _table.Get(codepoint).IsBaked)
        {
            _evictable.Add(codepoint);
            return baked;
        }

        // 图集满了标缺失，避免每帧反复光栅化
        // 记进可回收列表，宿主回收后会自动重烘
        if (EvictRequested && !_table.Get(codepoint).Missing)
        {
            _table.Set(codepoint, new Glyph { Missing = true });
            _evictable.Add(codepoint);
        }
        return false;
    }

    private bool BakeCoreText(int codepoint)
    {
        if (!_ct!.HasGlyph(codepoint, out ushort glyph))
        {
            _table.Set(codepoint, new Glyph { Advance = Size * 0.5f, Width = 0, Height = 0, Missing = true });
            return false;
        }

        float advance = _ct.Advance(glyph);

        int phases = codepoint >= 32 && codepoint < 127 ? _phaseCount : 1;
        for (int phase = 0; phase < phases; phase++)
        {
            if (phase > 0 && _table.IsPhaseBaked(codepoint, phase)) continue;

            if (!_ct.Rasterize(glyph, out byte[] alpha, out int gw, out int gh,
                    out float bearingX, out float bearingY, phase))
            {
                // Missing 只留给字体缺字，否则空格会被量成 0
                if (phase == 0) _table.Set(codepoint, new Glyph { Advance = advance, Width = 0, Height = 0 });
                continue;
            }

            AtlasRect dst;
            try
            {
                dst = _atlas.Allocate(gw, gh);
            }
            catch (InvalidOperationException)
            {
                if (!_atlasFullReported)
                {
                    _atlasFullReported = true;
                    Console.WriteLine("[FontBaker] glyph region full; on-demand glyphs will be recycled.");
                }
                // 不标缺失，宿主回收后会重烘
                EvictRequested = true;
                return false;
            }

            var rgba = new byte[gw * gh * 4];
            for (int i = 0; i < gw * gh; i++)
            {
                rgba[i * 4 + 0] = alpha[i];
                rgba[i * 4 + 1] = 255;
                rgba[i * 4 + 2] = 255;
                rgba[i * 4 + 3] = 255;
            }
            _atlas.Blit(dst, rgba, gw, gh);

            var g = new Glyph
            {
                Atlas = dst,
                Advance = advance,
                BearingX = bearingX,
                BearingY = bearingY,
                Width = gw,
                Height = gh,
            };
            if (phases == 1) _table.Set(codepoint, g);
            else _table.SetPhase(codepoint, phase, g);
        }
        return true;
    }

    private bool BakeTtf(int codepoint)
    {
        if (!Ttf.TTF_FontHasGlyph(_font, (uint)codepoint))
        {
            _table.Set(codepoint, new Glyph { Advance = Size * 0.5f, Width = 0, Height = 0, Missing = true });
            return false;
        }

        int minx, maxx, miny, maxy, advance;
        if (!Ttf.TTF_GetGlyphMetrics(_font, (uint)codepoint, &minx, &maxx, &miny, &maxy, &advance))
            return false;

        if (maxx <= minx || maxy <= miny)
        {
            _table.Set(codepoint, new Glyph { Advance = advance, Width = 0, Height = 0, BearingX = minx, BearingY = maxy });
            return true;
        }

        var fg = new Ttf.SDLColor { R = 255, G = 255, B = 255, A = 255 };
        var raw = Ttf.TTF_RenderGlyph_Blended(_font, (uint)codepoint, fg);
        if (raw == null) return false;

        var surf = Ttf.SDL_ConvertSurface(raw, Ttf.PixelFormatRGBA8888);
        Ttf.SDL_DestroySurface(raw);
        if (surf == null) return false;

        try
        {
            int gx = Math.Max(0, minx);
            int gy = Math.Max(0, _table.Ascent - maxy);
            int gx1 = Math.Min(surf->W, maxx);
            int gy1 = Math.Min(surf->H, _table.Ascent - miny);

            int gw = gx1 - gx;
            int gh = gy1 - gy;
            if (gw <= 0 || gh <= 0) return false;

            AtlasRect dst;
            try
            {
                dst = _atlas.Allocate(gw, gh);
            }
            catch (InvalidOperationException)
            {
                if (!_atlasFullReported)
                {
                    _atlasFullReported = true;
                    Console.WriteLine("[FontBaker] glyph region full; on-demand glyphs will be recycled.");
                }
                // 不标缺失，宿主回收后会重烘
                EvictRequested = true;
                return false;
            }

            var rgba = new byte[gw * gh * 4];
            for (int y = 0; y < gh; y++)
            {
                byte* row = (byte*)surf->Pixels + (gy + y) * (surf->W * 4);
                for (int x = 0; x < gw; x++)
                {
                    int o = (y * gw + x) * 4;
                    rgba[o + 0] = row[(gx + x) * 4 + 0];
                    rgba[o + 1] = 255;
                    rgba[o + 2] = 255;
                    rgba[o + 3] = 255;
                }
            }

            _atlas.Blit(dst, rgba, gw, gh);
            _table.Set(codepoint, new Glyph
            {
                Atlas = dst,
                Advance = advance,
                BearingX = gx,
                BearingY = _table.Ascent - gy,
                Width = gw,
                Height = gh,
            });
            return true;
        }
        finally
        {
            Ttf.SDL_DestroySurface(surf);
        }
    }

    // 不调用 TTF_Quit，它会在 SDL_Quit 前拆掉状态导致 SIGSEGV
    public void Dispose()
    {
        _table.OnDemandBaker = null;
        if (_ct is not null) { _ct.Dispose(); return; }
        if (_font != 0) Ttf.TTF_CloseFont(_font);
    }
}
