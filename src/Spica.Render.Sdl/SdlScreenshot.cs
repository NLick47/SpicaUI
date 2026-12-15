using System;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Native.Sdl;

namespace Spica.Render.Sdl;

internal static unsafe class SdlScreenshot
{
    internal static bool Save(nint renderer, string path, int w, int h)
    {
        if (w <= 0 || h <= 0) return false;

        var rect = new SdlTextures.Rect { X = 0, Y = 0, W = w, H = h };
        var surf = SdlTextures.SDL_RenderReadPixels(renderer, &rect);
        if (surf == null) return false;

        int n = Encoding.UTF8.GetByteCount(path);
        byte* p = (byte*)Marshal.AllocHGlobal(n + 1);
        bool ok;
        try
        {
            fixed (char* src = path) Encoding.UTF8.GetBytes(src, path.Length, p, n);
            p[n] = 0;
            var bgr = SdlTextures.SDL_ConvertSurface(surf, SdlTextures.PixelFormatBGR24);
            try { ok = SdlTextures.SDL_SaveBMP(bgr != null ? bgr : surf, p); }
            finally
            {
                if (bgr != null) SdlTextures.SDL_DestroySurface(bgr);
            }
        }
        finally
        {
            Marshal.FreeHGlobal((nint)p);
            SdlTextures.SDL_DestroySurface(surf);
        }
        return ok;
    }
}
