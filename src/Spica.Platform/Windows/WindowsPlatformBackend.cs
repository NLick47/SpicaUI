using System;
using System.Runtime.InteropServices;
using Spica.Native.Sdl;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed unsafe class WindowsPlatformBackend : PlatformBackend
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(uint action, uint param, int* value, uint winIni);

    public override string Name => "windows";

    public override bool UsesPixelWindowCoordinates => true;

    public override float CreateWindowScale(bool lowDpi)
    {
        if (lowDpi) return 1f;
        uint display = Sdl.SDL_GetPrimaryDisplay();
        float scale = display != 0 ? Sdl.SDL_GetDisplayContentScale(display) : 0f;
        return scale > 0f ? scale : 1f;
    }

    public override float PointerScale(float dpiScale, bool lowDpi)
        => !lowDpi && dpiScale > 0f ? 1f / dpiScale : 1f;

    public override float ImeAreaScale(float dpiScale, bool lowDpi)
        => !lowDpi ? dpiScale : 1f;

    public override float MinimumSizeScale(float dpiScale, bool lowDpi)
        => !lowDpi ? dpiScale : 1f;

    public override bool ReduceMotion
    {
        get
        {
            int animations = 1;
            return SystemParametersInfoW(SpiGetClientAreaAnimation, 0, &animations, 0) && animations == 0;
        }
    }

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => WindowsWindowChrome.TryCreate(sdlWindow, afterApply, getDpiScale, getLogicalWidth, getLogicalHeight)
            ?? NullWindowChrome.Instance;
}
