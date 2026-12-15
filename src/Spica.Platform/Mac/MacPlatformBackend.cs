using System;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed class MacPlatformBackend : PlatformBackend
{
    public override string Name => "macos";

    public override bool PrimaryModifierIsGui => true;

    public override void ConfigureHints() => SetSdlHint("SDL_MAC_SCROLL_MOMENTUM", "1");

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => MacWindowChrome.TryCreate(sdlWindow, afterApply) ?? NullWindowChrome.Instance;
}
