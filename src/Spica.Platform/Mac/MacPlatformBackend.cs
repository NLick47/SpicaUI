using System;
using System.Runtime.InteropServices;
using Spica.Runtime;

namespace Spica.Platform;

internal sealed class MacPlatformBackend : PlatformBackend
{
    public override string Name => "macos";

    public override bool PrimaryModifierIsGui => true;

    // Ctrl+点击按右键处理，macOS 上这是系统级的右键方式
    public override void ConfigureHints()
    {
        base.ConfigureHints();
        SetSdlHint("SDL_MAC_SCROLL_MOMENTUM", "1");
        SetSdlHint("SDL_MAC_CTRL_CLICK_EMULATE_RIGHT_CLICK", "1");
    }

    public override ITrayIcon? CreateTray(TrayIconOptions options) => MacTrayIcon.TryCreate(options);

    public override void SetReopenHandler(Action? handler) => MacApplication.SetReopenHandler(handler);

    public override unsafe void SetApplicationIcon(ReadOnlySpan<byte> png)
    {
        if (png.IsEmpty) return;
        nint nsData = 0, image = 0, app = 0;
        nint pool = MacObjC.PushPool();
        try
        {
            fixed (byte* data = png)
                nsData = MacObjC.MsgDataBytes(MacObjC.objc_getClass("NSData"),
                    MacObjC.Sel("dataWithBytes:length:"), data, (nuint)png.Length);
            if (nsData == 0) return;
            nint imageCls = MacObjC.objc_getClass("NSImage");
            image = MacObjC.MsgNintArg(MacObjC.Msg(imageCls, MacObjC.Sel("alloc")),
                MacObjC.Sel("initWithData:"), nsData);
            if (image == 0) return;
            app = MacObjC.SharedApplication();
            if (app != 0) MacObjC.MsgVoid(app, MacObjC.Sel("setApplicationIconImage:"), image);
        }
        finally
        {
            if (image != 0) MacObjC.Release(image);
            MacObjC.PopPool(pool);
        }
    }

    public override void Activate(nint sdlWindow)
    {
        base.Activate(sdlWindow);
        MacApplication.Activate();
        // 应用激活后把目标窗口设为 key 并前置，确保从托盘/Dock 恢复的窗口能立刻接收输入
        MacWindowChrome.TryMakeKeyAndOrderFront(sdlWindow);
    }

    public override void ConfigureWindow(nint sdlWindow, in WindowOptions options)
    {
        // SDL 的 NOT_FOCUSABLE 在 macOS 上只阻止窗口成为 key/main，点击仍会激活整个应用；
        // Focusable=false 的窗口应当点击后保持原应用前台
        if (!options.Focusable) MacWindowChrome.TrySetPreventsActivation(sdlWindow, true);
    }

    public override bool SetClickThrough(nint sdlWindow, bool enabled)
        => MacWindowChrome.TrySetIgnoresMouseEvents(sdlWindow, enabled);

    public override void ReapplyClickThrough(nint sdlWindow)
        => MacWindowChrome.TrySetIgnoresMouseEvents(sdlWindow, true);

    public override IWindowChrome CreateChrome(nint sdlWindow, Action afterApply,
        Func<float> getDpiScale, Func<int> getLogicalWidth, Func<int> getLogicalHeight)
        => MacWindowChrome.TryCreate(sdlWindow, afterApply) ?? NullWindowChrome.Instance;
}
