using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Spica.Native.Sdl;

internal static unsafe class SdlTextures
{
    internal const string Lib = "SDL3";

    internal const uint PixelFormatRGBA8888 = 0x16462004u;
    internal const int TextureAccessStatic = 0;
    // SDL_TextureAccess: 0=静态, 1=流式, 2=target。写成 1 得到可锁定纹理，不能当渲染目标。
    internal const int TextureAccessTarget = 2;
    // SDL_BLENDMODE_BLEND = 0x1。写成 2 会变成 SDL_BLENDMODE_ADD（加法混合），
    // 所有颜色 = 源色 + 背景色，深色面板整块发亮。
    internal const int BlendModeBlend = 0x1;

    // SDL_BlendFactor / SDL_BlendOperation（SDL3 枚举从 1 开始）
    internal const int BlendFactorZero = 0x1;
    internal const int BlendFactorOneMinusSrcAlpha = 0x6;
    internal const int BlendOperationAdd = 0x1;

    internal const int ScaleModeLinear = 1;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SDL_ComposeCustomBlendMode(int srcColorFactor, int dstColorFactor, int colorOperation,
        int srcAlphaFactor, int dstAlphaFactor, int alphaOperation);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateTexture(nint renderer, uint format, int access, int w, int h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint SDL_CreateProperties();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetNumberProperty(uint props, byte* name, long value);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyProperties(uint props);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint SDL_CreateTextureWithProperties(nint renderer, uint props);

    // 纹理默认 SRGB，而顶点色是 linear；两者混用会让所有 tint 变亮。
    // 显式把纹理设为 SRGB_LINEAR，使采样值与顶点色处于同一空间。
    internal const uint ColorspaceSrgbLinear = 0x12000500u;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyTexture(nint texture);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_UpdateTexture(nint texture, void* rect, void* pixels, int pitch);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetTextureBlendMode(nint texture, int blendMode);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetTextureScaleMode(nint texture, int scaleMode);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderDrawBlendMode(nint renderer, int blendMode);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* SDL_GetRendererName(nint renderer);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderDrawColor(nint renderer, byte r, byte g, byte b, byte a);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_RenderClear(nint renderer);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_RenderPresent(nint renderer);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderVSync(nint renderer, int vsync);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetRenderLogicalPresentation(nint renderer, int* w, int* h, int* mode);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetRenderOutputSize(nint renderer, int* w, int* h);

    // 当前渲染目标（可能是离屏纹理）的像素尺寸；GetRenderOutputSize 只看窗口
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_GetCurrentRenderOutputSize(nint renderer, int* w, int* h);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderLogicalPresentation(nint renderer, int w, int h, int mode);

    // SDL_RendererLogicalPresentation: 0=禁用, 1=拉伸, 2=信箱, 3=overscan, 4=整数缩放。
    internal const int LogicalPresentationDisabled = 0;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroyRenderer(nint renderer);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_RenderGeometry(nint renderer, nint texture, void* vertices, int numVertices, void* indices, int numIndices);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SetRenderClipRect(nint renderer, Rect* rect);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* SDL_GetError();

    internal static string GetError()
    {
        unsafe
        {
            byte* e = SDL_GetError();
            if (e == null) return "(null)";
            int n = 0; while (e[n] != 0) n++;
            return System.Text.Encoding.UTF8.GetString(e, n);
        }
    }

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern Surface* SDL_RenderReadPixels(nint renderer, Rect* rect);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern bool SDL_SaveBMP(Surface* surface, byte* file);

    // ReadPixels 回来是 ARGB8888，直接 SaveBMP 会把首像素写进 V4 掩码，存图前统一转 BGR24。
    internal const uint PixelFormatBGR24 = 0x17401803u;

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern Surface* SDL_ConvertSurface(Surface* surface, uint format);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SDL_DestroySurface(Surface* surface);

    [StructLayout(LayoutKind.Sequential)]
    // format 是 SDL_PixelFormat 枚举(4B)，不是指针；写成 nint 会让 w/h/pitch/pixels 全部错位。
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
    internal struct Rect
    {
        public int X, Y, W, H;
    }
}
