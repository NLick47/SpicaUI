using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;

namespace Spica.Text;

internal static unsafe class Ttf
{
    // 模块初始化器保证第一次 P/Invoke 前注册解析器 CA2255
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void RegisterNativeLoader() => NativeLoader.Register(typeof(Ttf).Assembly);
#pragma warning restore CA2255

    internal const string Lib = "SDL3_ttf";
    internal const string SdlLib = "SDL3";

    // arm64 SDL 3.4.20 实测偏移，format 是 4B 枚举不是指针
    [StructLayout(LayoutKind.Sequential)]
    internal struct Surface
    {
        public uint Flags;
        public uint Format;
        public int W;
        public int H;
        public int Pitch;
        public void* Pixels;
        public int RefCount;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SDLColor
    {
        public byte R, G, B, A;
    }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool TTF_Init();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void TTF_Quit();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint TTF_OpenFont(byte* file, float ptsize);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint TTF_OpenFontWithProperties(uint props);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* TTF_GetFontFamilyName(nint font);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_CreateProperties();

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetStringProperty(uint props, byte* name, byte* value);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetFloatProperty(uint props, byte* name, float value);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetNumberProperty(uint props, byte* name, long value);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyProperties(uint props);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void TTF_CloseFont(nint font);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int TTF_GetFontHeight(nint font);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int TTF_GetFontAscent(nint font);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool TTF_GetGlyphMetrics(nint font, uint ch, int* minx, int* maxx, int* miny, int* maxy, int* advance);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern Surface* TTF_RenderGlyph_Blended(nint font, uint ch, SDLColor fg);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroySurface(Surface* surface);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool TTF_FontHasGlyph(nint font, uint ch);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool TTF_GetGlyphKerning(nint font, uint prev, uint cur, int* kerning);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool TTF_SetFontHinting(nint font, int hinting);

    internal const int HintingNormal = 0;
    internal const int HintingLight = 1;
    internal const int HintingNone = 3;

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* SDL_GetError();

    // format 是枚举不是指针，ConvertSurface 到 RGBA8888 后 pitch 确定
    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern Surface* SDL_ConvertSurface(Surface* surface, uint format);

    internal const uint PixelFormatRGBA8888 = 0x16462004u;
}
