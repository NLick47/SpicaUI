using System;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed class LinuxPlatformBackend : PlatformBackend
{
    public override string Name => "linux";

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => LinuxWindowChrome.Create(sdlWindow, afterApply);
}
