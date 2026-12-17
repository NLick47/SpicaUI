using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

// 测试按主题拆文件：Program.cs 只留入口与断言，具体用例在 Cases/ 下。
internal static partial class Program
{
    private static void WindowChromeChecks()
    {
        Console.WriteLine("[Window chrome]");

        Check("default chrome is the null implementation", new UiContext().Chrome is NullWindowChrome);

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var chrome = new RecordingChrome();
        ctx.Chrome = chrome;
        chrome.Apply(WindowChromeOptions.Overlay);

        ctx.BeginFrame(0, 800f, 600f);
        var ui = new Ui(ctx);
        Rect caption = default;
        Rect button = default;
        using (var bar = ui.TitleBar(new Rect(0f, 0f, 800f, 34f)))
        {
            caption = bar.CaptionBounds;
            button = bar.RightButton(0);
            ui.CaptionButton("close", IconId.Close, button);
        }
        Check("title bar reserves system buttons", caption.X == 72f && caption.W == 728f, caption.ToString());
        Check("caption region registered",
            chrome.CaptionCount == 1 && chrome.LastCaption == caption, chrome.LastCaption.ToString());
        Check("caption button registers interactive region",
            chrome.InteractiveCount == 1 && chrome.LastInteractive == button, chrome.LastInteractive.ToString());
        Check("no drag without pointer events", chrome.DragCount == 0);

        ctx.BeginFrame(0, 800f, 600f);
        Check("begin frame clears regions", chrome.CaptionCount == 0 && chrome.InteractiveCount == 0);
        ctx.Input.Push(InputEvent.PointerDown(300f, 10f, MouseButton.Left, 1, KeyModifiers.None));
        using (ui.TitleBar(new Rect(0f, 0f, 800f, 34f))) { }
        Check("single click starts drag",
            chrome.DragCount == 1 && chrome.DragX == 300f && chrome.DragY == 10f);

        ctx.BeginFrame(0, 800f, 600f);
        ctx.Input.Push(InputEvent.PointerDown(300f, 10f, MouseButton.Left, 2, KeyModifiers.None));
        using (ui.TitleBar(new Rect(0f, 0f, 800f, 34f))) { }
        Check("double click toggles maximize", chrome.ZoomCount == 1 && chrome.DragCount == 1);

        ctx.BeginFrame(0, 800f, 600f);
        ctx.Input.Push(InputEvent.PointerDown(20f, 10f, MouseButton.Left, 1, KeyModifiers.None));
        using (ui.TitleBar(new Rect(0f, 0f, 800f, 34f))) { }
        Check("press on system buttons does not drag", chrome.DragCount == 1);

        ctx.BeginFrame(0, 800f, 600f);
        ctx.Input.MouseX = 790f;
        ctx.Input.MouseY = 10f;
        ctx.Input.LeftPressed = true;
        ctx.Input.Push(InputEvent.PointerDown(790f, 10f, MouseButton.Left, 1, KeyModifiers.None));
        using (var bar = ui.TitleBar(new Rect(0f, 0f, 800f, 34f)))
        {
            ui.CaptionButton("close", IconId.Close, bar.RightButton(0));
        }
        Check("press on caption button does not drag", chrome.DragCount == 1 && ctx.ActiveId != 0);

        ctx.BeginFrame(0, 800f, 600f);
        ctx.MeasureOnly = true;
        ctx.Input.Push(InputEvent.PointerDown(300f, 10f, MouseButton.Left, 1, KeyModifiers.None));
        using (ui.TitleBar(new Rect(0f, 0f, 800f, 34f))) { }
        ctx.MeasureOnly = false;
        Check("measure pass registers nothing", chrome.CaptionCount == 0 && chrome.DragCount == 1);

        // 系统按钮在右侧（Windows）：从右边扣除按钮区
        chrome.SystemButtons = new Rect(662f, 0f, 138f, 32f);
        ctx.BeginFrame(0, 800f, 600f);
        using (var bar = ui.TitleBar(new Rect(0f, 0f, 800f, 34f)))
        {
            caption = bar.CaptionBounds;
            button = bar.RightButton(0);
            ui.CaptionButton("close", IconId.Close, button);
        }
        Check("right-side system buttons reserve from the right",
            caption.X == 0f && caption.W == 662f, caption.ToString());
        Check("right-side caption button still registers",
            chrome.InteractiveCount == 1 && chrome.LastInteractive == button, chrome.LastInteractive.ToString());

        chrome.SystemButtons = default;
        ctx.BeginFrame(0, 800f, 600f);
        using (var bar = ui.TitleBar(new Rect(0f, 0f, 800f, 34f)))
        {
            button = bar.RightButton(0);
            ui.CaptionButton("close", IconId.Close, button, CaptionButtonKind.Close);
        }
        Check("typed caption button registers system button region",
            chrome.SystemButtonCount == 1 && chrome.LastSystemButtonKind == CaptionButtonKind.Close
            && chrome.LastSystemButton == button, chrome.LastSystemButton.ToString());

        // 标题栏里的普通控件也要登记交互区，否则 Windows 覆盖标题栏会把点击当 HTCAPTION
        ctx.BeginFrame(0, 800f, 600f);
        var barButton = new Rect(100f, 0f, 80f, 34f);
        using (ui.TitleBar(new Rect(0f, 0f, 800f, 34f)))
        {
            ui.Button("titlebar-action", "动作", barButton);
        }
        Check("controls inside title bar register interactive region",
            chrome.InteractiveCount == 1 && chrome.LastInteractive == barButton,
            chrome.LastInteractive.ToString());
    }

    private static void PlatformAbstractionChecks()
    {
        Console.WriteLine("[Platform abstractions]");

        // ---- 输入事件缓冲 ----
        var input = new InputSnapshot();
        input.BeginFrame();
        input.Push(InputEvent.KeyDown(KeyCode.A, KeyModifiers.Primary, false));
        input.Push(InputEvent.PointerDown(10f, 20f, MouseButton.Middle, 2, KeyModifiers.None));
        input.Push(InputEvent.Wheel(10f, 20f, 0f, 1.5f, KeyModifiers.None));
        Check("input buffer keeps event order", input.Events.Length == 3 &&
            input.Events[0].Kind == InputEventKind.KeyDown &&
            input.Events[1].Kind == InputEventKind.PointerDown &&
            input.Events[2].Kind == InputEventKind.Wheel,
            input.Events.Length.ToString());
        Check("pointer event carries button and click count",
            input.Events[1].Button == MouseButton.Middle && input.Events[1].Clicks == 2);
        Check("key event carries primary modifier",
            (input.Events[0].Modifiers & KeyModifiers.Primary) != 0);

        var copy = new InputSnapshot();
        copy.BeginFrame();
        copy.CopyFrom(input);
        Check("snapshot copy carries events", copy.Events.Length == 3, copy.Events.Length.ToString());

        input.BeginFrame();
        Check("begin frame clears events", input.Events.Length == 0, input.Events.Length.ToString());

        input.AppendText("ab".AsSpan());
        input.AppendText("cd".AsSpan());
        Check("text events record buffer offsets",
            input.Events.Length == 2 && input.Events[1].TextStart == 2 && input.Events[1].TextLength == 2);
        Check("text slice reads back", input.GetText(2, 2).SequenceEqual("cd".AsSpan()));

        // ---- 整形边界：替换 ITextShaper 后测量走新实现 ----
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        ctx.Shaper = new FixedWidthShaper(10f);
        Check("measure text routes through shaper",
            MathF.Abs(ui.MeasureText("abc".AsSpan()) - 30f) < 0.001f,
            ui.MeasureText("abc".AsSpan()).ToString());

        Span<Spica.Runtime.ShapedGlyph> shaped = stackalloc Spica.Runtime.ShapedGlyph[8];
        int shapedCount = ctx.Shaper.Shape("abcd".AsSpan(), default, shaped);
        Check("shaper emits one glyph per char", shapedCount == 4 && shaped[3].SourceIndex == 3,
            shapedCount.ToString());

        // ---- 平台服务空实现 ----
        var ctx2 = new UiContext();
        Check("appearance defaults to unknown", ctx2.SystemColorScheme == ColorScheme.Unknown);
        ctx2.Platform = NullPlatformServices.Instance;
        ctx2.Platform.SetCursor(CursorShape.Hand);
        Check("null platform services are safe",
            !ctx2.Platform.TryGetClipboardText(out _) && !ctx2.SystemReduceMotion);

        // ---- 托盘模型 ----
        var icon = new TrayIconImage(2, 1, new Color[2]);
        Check("tray icon image keeps pixels and size",
            icon.Width == 2 && icon.Height == 1 && icon.Pixels.Length == 2);
        bool threw = false;
        try { _ = new TrayIconImage(2, 2, new Color[3]); }
        catch (ArgumentException) { threw = true; }
        Check("tray icon image rejects short pixel buffer", threw);
        Action noop = () => { };
        TrayMenuEntry item = TrayMenuEntry.Item("播放", noop, isDefault: true);
        TrayMenuEntry check = TrayMenuEntry.Check("桌面歌词", true, noop);
        TrayMenuEntry sep = TrayMenuEntry.Separator();
        Check("tray menu factories fill their fields",
            item.Label == "播放" && item.Enabled && item.Default && !item.Checked && item.Action == noop
            && check.Checked && !check.IsSeparator
            && sep.IsSeparator && !sep.Enabled);
    }

    private static void BackendCapsChecks()
    {
        Console.WriteLine("[Backend/caps]");
        var caps = BackendCaps.Standard;
        Check("standard caps are top-left", caps.TopLeftOrigin && caps.SupportsScissor && caps.SupportsVertexColor);
        Check("caps are immutable copies", !caps.WithFlipU(true).FlipU == false && !caps.FlipU);
        Check("caps can flip V independently", caps.WithFlipV(true).FlipV && !caps.WithFlipV(true).FlipU);
    }

    private static void AnimationSwitchChecks()
    {
        Console.WriteLine("[Anim/switch]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(10, 400f, 300f);
        var ui = new Ui(ctx);
        float t = ui.Anim(9.5, 1.0);
        Check("anim normal runs", t > 0f && t < 1f, t.ToString("F2"));

        ctx.AnimationsEnabled = false;
        ctx.BeginFrame(10, 400f, 300f);
        ui = new Ui(ctx);
        t = ui.Anim(9.5, 1.0);
        Check("anim disabled snaps to final", t == 1f, t.ToString("F2"));
        Check("anim disabled requests no wake", !ctx.NeedsAnotherFrame);
    }

    private static void ThemeComposition()
    {
        Console.WriteLine("[Theme]");
        var dark = Theme.Dark;
        var light = Theme.Light;
        Check("dark/light differ", dark.Palette.Background != light.Palette.Background);

        var custom = dark.With(m: Metrics.Compact, name: "MyTheme");
        Check("With preserves palette", custom.Palette.Surface == dark.Palette.Surface);
        Check("With swaps metrics", custom.Metrics.ControlHeight == Metrics.Compact.ControlHeight);
        Check("With sets name", custom.Name == "MyTheme");

        var derived = Theme.From(Palette.Midnight, Metrics.Comfortable, Motion.Snappy, "Derived");
        Check("From builds theme", derived.Palette.Accent == Palette.Midnight.Accent && derived.Name == "Derived");
        Check("primary button uses accent",
            dark.Styles.GetButton(Variants.Primary).Body.Normal.Fill == dark.Palette.Accent);
        Check("danger button uses danger",
            dark.Styles.GetButton(Variants.Danger).Body.Normal.Fill == dark.Palette.Danger);
    }

    private static void EaseSmoothing()
    {
        Console.WriteLine("[Ease]");
        float v = 0f;
        for (int i = 0; i < 600; i++) v = Ease.Exp(v, 1f, 1f / 120f, 0.08f);
        Check("exp smoothing converges", MathF.Abs(v - 1f) < 1e-4f, v.ToString());

        Check("exp snaps when close", Ease.Exp(0.9995f, 1f, 0.01f, 0.08f) == 1f);
    }
}
