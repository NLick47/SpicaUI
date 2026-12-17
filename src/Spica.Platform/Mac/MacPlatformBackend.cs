using System;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed class MacPlatformBackend : PlatformBackend
{
    public override string Name => "macos";

    public override bool PrimaryModifierIsGui => true;

    // Ctrl+点击按右键处理，macOS 上这是系统级的右键方式
    public override void ConfigureHints()
    {
        SetSdlHint("SDL_MAC_SCROLL_MOMENTUM", "1");
        SetSdlHint("SDL_MAC_CTRL_CLICK_EMULATE_RIGHT_CLICK", "1");
    }

    public override bool SetClickThrough(nint sdlWindow, bool enabled)
        => MacWindowChrome.TrySetIgnoresMouseEvents(sdlWindow, enabled);

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => MacWindowChrome.TryCreate(sdlWindow, afterApply) ?? NullWindowChrome.Instance;
}
