using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

internal static partial class Program
{
    private static void TextSemanticsChecks()
    {
        Console.WriteLine("[Text semantics]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var rect = new Rect(10f, 10f, 200f, 30f);

        int before = ui.VertexCount;
        ui.Text("A", rect, new TextStyle { Color = Color.White.WithAlpha(0f) });
        Check("transparent text still draws", ui.VertexCount > before);
        Check("transparent stays transparent",
            ui.Vertices[ui.VertexCount - 1].A == 0f, ui.Vertices[ui.VertexCount - 1].A.ToString());

        before = ui.VertexCount;
        ui.Text("A", rect);
        Check("default style falls back to theme text",
            ui.Vertices[ui.VertexCount - 1].A > 0.9f, ui.Vertices[ui.VertexCount - 1].A.ToString());

        Check("MultiplyAlpha scales existing alpha",
            new Color(100, 100, 100, 200).MultiplyAlpha(0.5f).A == 100);

        // 透明到浅色的淡入不能在中间帧把 RGB 拉向黑色（悬停淡入发黑的根源）。
        var fadeIn = Color.Lerp(Color.Transparent, new Color(245, 245, 247), 0.5f);
        Check("transparent fade-in keeps rgb",
            fadeIn.R == 245 && fadeIn.G == 245 && fadeIn.B == 247 && fadeIn.A is 127 or 128, fadeIn.ToString());
        var fadeOut = Color.Lerp(new Color(245, 245, 247), Color.Transparent, 0.5f);
        Check("transparent fade-out keeps rgb",
            fadeOut.R == 245 && fadeOut.A is 127 or 128, fadeOut.ToString());
        var opaqueMid = Color.Lerp(new Color(10, 20, 30), new Color(110, 120, 130), 0.5f);
        Check("opaque lerp stays exact",
            opaqueMid.R == 60 && opaqueMid.G == 70 && opaqueMid.B == 80 && opaqueMid.A == 255, opaqueMid.ToString());

        float width = ui.MeasureText("AB", 1f);
        Check("FitLength exact width keeps all chars", ui.FitLength("AB", width) == 2);
        Check("FitLength narrower drops last char", ui.FitLength("AB", width - 0.1f) == 1);
        Check("FitLength handler overload", ui.FitLength($"{"AB"}", width) == 2);

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        ui.Text("AB", new Rect(0f, 0f, width, 20f), new TextStyle { Color = Color.White });
        int direct = ui.VertexCount;

        ctx.BeginFrame(0.2, 400f, 300f);
        ui = new Ui(ctx);
        ui.TextFit("AB", new Rect(0f, 0f, width, 20f), new TextStyle { Color = Color.White });
        Check("TextFit exact width does not truncate", ui.VertexCount == direct,
            $"direct={direct} fit={ui.VertexCount}");

        ctx.BeginFrame(0.3, 400f, 300f);
        ui = new Ui(ctx);
        ui.Text("A", rect, new TextStyle { Color = Color.White });
        int plain = ui.VertexCount;

        ctx.BeginFrame(0.4, 400f, 300f);
        ui = new Ui(ctx);
        ui.Text("A", rect, new TextStyle
        {
            Color = Color.White,
            OutlineColor = Color.Black,
            OutlineWidth = 1.5f,
        });
        Check("outline emits eight extra passes", ui.VertexCount == plain * 9,
            $"plain={plain} outline={ui.VertexCount}");

        ctx.BeginFrame(0.5, 400f, 300f);
        var buffer = new TextBuffer(ctx, 16);
        buffer.Append("HP: ");
        buffer.Append(42);
        buffer.Append('/');
        buffer.Append(100);
        Check("TextBuffer builds mixed text", buffer.Text.SequenceEqual("HP: 42/100".AsSpan()));
    }

    private static void AnimationPrimitiveChecks()
    {
        Console.WriteLine("[Animation primitives]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(10, 400f, 300f);
        var ui = new Ui(ctx);

        Check("negative start is treated as finished", ui.Anim(-10, 1.0) == 1f);
        Check("finished anim does not wake", !ctx.NeedsAnotherFrame);
        Check("ease OutCubic", MathF.Abs(Ease.Apply(EaseKind.OutCubic, 0.5f) - 0.875f) < 1e-5f);
        Check("ease InCubic", MathF.Abs(Ease.Apply(EaseKind.InCubic, 0.5f) - 0.125f) < 1e-5f);

        ctx.BeginFrame(10, 400f, 300f);
        ui = new Ui(ctx);
        float eased = ui.Anim(9.5, 1.0, EaseKind.OutCubic);
        Check("Anim applies easing", MathF.Abs(eased - 0.875f) < 1e-5f, eased.ToString());

        var st = new TransitionState();
        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        var r0 = ui.Transition(ref st, true, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition starts hidden", r0.Value == 0f && r0.Visible && r0.Animating);
        Check("transition requests wake", ctx.NeedsAnotherFrame);

        ctx.BeginFrame(0.5, 400f, 300f);
        ui = new Ui(ctx);
        var r1 = ui.Transition(ref st, true, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition eases in", MathF.Abs(r1.Value - 0.875f) < 1e-5f, r1.Value.ToString());

        ctx.BeginFrame(1.0, 400f, 300f);
        ui = new Ui(ctx);
        var r2 = ui.Transition(ref st, true, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition finishes", r2.Value == 1f && !r2.Animating);

        ctx.BeginFrame(1.25, 400f, 300f);
        ui = new Ui(ctx);
        var r3 = ui.Transition(ref st, false, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition starts exit at current value", r3.Value == 1f && r3.Visible && !r3.Open);

        ctx.BeginFrame(1.75, 400f, 300f);
        ui = new Ui(ctx);
        var r4 = ui.Transition(ref st, false, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition eases out", MathF.Abs(r4.Value - 0.875f) < 1e-5f, r4.Value.ToString());

        ctx.BeginFrame(2.25, 400f, 300f);
        ui = new Ui(ctx);
        var r5 = ui.Transition(ref st, false, 1f, 1f, EaseKind.OutCubic, EaseKind.InCubic);
        Check("transition hides after exit", r5.Value == 0f && !r5.Visible && !r5.Animating);

        ctx.AnimationsEnabled = false;
        var snap = new TransitionState();
        ctx.BeginFrame(3.0, 400f, 300f);
        ui = new Ui(ctx);
        var snapRes = ui.Transition(ref snap, true, 1f, 1f);
        Check("disabled animations snap transition", snapRes.Value == 1f && !snapRes.Animating);

        ctx.AnimationsEnabled = true;
        var snapCtx = new UiContext();
        snapCtx.Glyphs = FakeGlyphs.Create();
        snapCtx.AnimationsEnabled = false;
        snapCtx.BeginFrame(0, 400f, 300f);
        ui = new Ui(snapCtx);
        Check("disabled animations snap AnimValue", ui.AnimValue(5, 1f, 0.1f) == 1f);
        Check("disabled animations snap SpringValue", ui.SpringValue(6, 1f) == 1f);
        Check("disabled animations snap AnimColor",
            ui.AnimColor(7, new Color(10, 20, 30, 255), 0.1f) == new Color(10, 20, 30, 255));

        var cctx = new UiContext();
        cctx.Glyphs = FakeGlyphs.Create();
        cctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(cctx);
        Color first = ui.AnimColor(1, new Color(255, 0, 0, 255), 0.1f);
        Check("AnimColor first call snaps", first == new Color(255, 0, 0, 255));
        for (int i = 1; i <= 12; i++)
        {
            cctx.BeginFrame(i * 0.1, 400f, 300f);
            ui = new Ui(cctx);
            ui.AnimColor(1, new Color(0, 0, 255, 255), 0.1f);
        }
        Color done = cctx.Colors.Get(1);
        Check("AnimColor converges to target", done.B == 255 && done.R <= 1, done.ToString());

        var vctx = new UiContext();
        vctx.Glyphs = FakeGlyphs.Create();
        vctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(vctx);
        ui.SetAnimValue(77, 0f);
        float manual = 0f, maxDiff = 0f, angleManual = 0f, angleAnim = 0f;
        for (int i = 1; i <= 90; i++)
        {
            float dt = 1f / 60f;
            vctx.BeginFrame(i * dt, 400f, 300f);
            ui = new Ui(vctx);
            manual += (1f - manual) * (1f - MathF.Pow(0.5f, dt / 0.3f));
            float anim = ui.AnimValue(77, 1f, 0.3f);
            float d = MathF.Abs(manual - anim);
            if (d > maxDiff) maxDiff = d;
            angleManual += manual * 0.55f * dt;
            angleAnim += anim * 0.55f * dt;
        }
        Check("AnimValue matches analytic smoothing", maxDiff < 1e-4f,
            $"maxDiff={maxDiff} angleDiff={angleManual - angleAnim}");
    }

    private static void InteractionScopeChecks()
    {
        Console.WriteLine("[Interaction scopes]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var outer = new Rect(0f, 0f, 200f, 100f);
        var inner = new Rect(10f, 10f, 50f, 50f);

        ctx.BeginFrame(0.1, 400f, 300f);
        var ui = new Ui(ctx);
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 20f;
        ctx.Input.LeftPressed = true;
        ui.Action(1, outer);
        using (ui.PriorityOver(1)) ui.Action(2, inner);

        ctx.BeginFrame(0.2, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 20f;
        ctx.Input.LeftReleased = true;
        var parent = ui.Action(1, outer);
        WidgetState child;
        using (ui.PriorityOver(1)) child = ui.Action(2, inner);
        Check("priority scope captures nested click", child.Clicked && !parent.Clicked);

        ctx.BeginFrame(0.3, 400f, 300f);
        ui = new Ui(ctx);
        ctx.InputBlocked = true;
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 20f;
        ctx.Input.LeftPressed = false;
        var blocked = ui.Action(1, outer);
        Check("InputBlocked suppresses hits", !blocked.Hovered && !blocked.Held);

        var layout = PopoverLayout.Place(
            new Rect(50f, 200f, 40f, 40f), 120f, 100f, new Rect(0f, 0f, 400f, 300f),
            PopoverSide.Auto, PopoverAlign.Start);
        Check("auto placement flips above", layout.Y == 94f && layout.X == 50f, layout.ToString());

        var clamped = PopoverLayout.Place(
            new Rect(380f, 10f, 10f, 20f), 120f, 50f, new Rect(0f, 0f, 400f, 300f),
            PopoverSide.Below, PopoverAlign.Start);
        Check("placement clamps to viewport", clamped.X == 272f, clamped.ToString());

        var centered = PopoverLayout.Place(
            new Rect(100f, 10f, 40f, 20f), 100f, 50f, new Rect(0f, 0f, 400f, 300f),
            PopoverSide.Below, PopoverAlign.Center);
        Check("placement centers on anchor", centered.X == 70f, centered.ToString());

        FocusTrapChecks();
        DialogChecks();
        PopoverAndMenuChecks();
        InputLayerChecks();
        MenuSubmenuChecks();
        LayoutAndButtonChecks();
    }

    private static void MenuSubmenuChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var m = ctx.Theme.Metrics;
        MenuEntry[] entries =
        [
            new("父项", static () => { }),
            new("更多", null, submenu: new MenuEntry[]
            {
                new("子项 A", static () => { }),
                new("子项 B", static () => { }),
            }),
        ];
        int key = WidgetId.Hash("submenu-test");
        float rowH = m.ControlHeight * 0.85f;
        float pad = m.Padding * 0.5f;
        var bounds = new Rect(50f, 50f, 160f, rowH * entries.Length + m.Padding);
        float mx = bounds.X + pad + 20f;
        float parentY = bounds.Y + pad + rowH * 1.5f;

        ctx.BeginFrame(0.0, 400f, 300f);
        ctx.Input.MouseX = bounds.X;
        ctx.Input.MouseY = bounds.Y;
        ctx.Input.RightPressed = true;
        var ui = new Ui(ctx);
        ui.ContextMenu("submenu-test", entries);
        ui.EndFrame();

        // 悬停「更多」等子菜单展开
        for (int i = 1; i <= 2; i++)
        {
            ctx.BeginFrame(i == 1 ? 0.05 : 0.30, 400f, 300f);
            ctx.Input.MouseX = mx;
            ctx.Input.MouseY = parentY;
            ui = new Ui(ctx);
            ui.ContextMenu("submenu-test", entries);
            ui.EndFrame();
        }

        // 移进子菜单第一项
        float erRight = bounds.X + pad + (bounds.W - pad * 2f);
        float erY = bounds.Y + pad + rowH;
        float sx = Math.Clamp(erRight - 4f, 0f, 400f - 160f - 2f);
        float sy = Math.Clamp(erY, 0f, Math.Max(0f, 300f - (rowH * 2f + m.Padding) - 2f));
        float subX = sx + pad + 30f;
        float subY = sy + pad + rowH * 0.5f;
        for (int i = 0; i < 20; i++)
        {
            ctx.BeginFrame(0.35 + i * 0.05, 400f, 300f);
            ctx.Input.MouseX = subX;
            ctx.Input.MouseY = subY;
            ui = new Ui(ctx);
            ui.ContextMenu("submenu-test", entries);
            ui.EndFrame();
        }

        int subKey = Interaction.Mix(key, 4096 + 1);
        float parentFirst = ctx.Values.Get(Interaction.Mix(key, 0), 0f);
        float subFirst = ctx.Values.Get(Interaction.Mix(subKey, 0), 0f);
        Check("submenu hover does not highlight parent row", parentFirst < 0.05f,
            $"parent={parentFirst} sub={subFirst}");
        Check("submenu hover animates its own row", subFirst > 0.9f, subFirst.ToString());
        float parentOpen = ctx.Values.Get(Interaction.Mix(key, 1), 0f);
        Check("submenu parent row stays marked", parentOpen > 0.9f, parentOpen.ToString());
    }

    private static void InputLayerChecks()
    {
        Console.WriteLine("[Input layers]");
        var anchor = new Rect(100f, 100f, 40f, 20f);
        var options = PopoverOptions.Default with
        {
            Width = 100f,
            Height = 50f,
            Side = PopoverSide.Below,
            Align = PopoverAlign.Start,
            Offset = 0f,
            Margin = 0f,
            DismissOnOutside = false,
            DismissOnEscape = false,
            EnterSeconds = 0.01f,
            ExitSeconds = 0.01f,
        };

        // 模态浮层：下一帧开始底层不亮、不接收按下和键盘；浮层内容照常交互
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        bool open = true;
        var under = new Rect(100f, 100f, 200f, 100f);
        var inner = new Rect(110f, 130f, 60f, 30f);
        WidgetState underState = default, innerState = default;
        int innerClicks = 0;
        PopoverContent content = (ref Ui ui, in Rect panel) =>
        {
            innerState = ui.Action(2002, inner, focusable: true);
            if (innerState.Clicked) innerClicks++;
        };

        ctx.BeginFrame(0.0, 400f, 300f);
        ctx.Input.MouseX = 120f;
        ctx.Input.MouseY = 140f;
        var ui = new Ui(ctx);
        ui.Action(2001, under);
        ui.Popover(0x4C415945, ref open, anchor, options, content);

        ctx.BeginFrame(0.1, 400f, 300f);
        ctx.Input.MouseX = 120f;
        ctx.Input.MouseY = 140f;
        ctx.Input.LeftPressed = true;
        ctx.Input.EnterPressed = true;
        ctx.FocusedId = 2001;
        ui = new Ui(ctx);
        underState = ui.Action(2001, under);
        ui.Popover(0x4C415945, ref open, anchor, options, content);
        Check("modal popover blocks underlying hover", !underState.Hovered);
        Check("modal popover blocks underlying press and keys",
            !underState.Held && !underState.Activated);
        Check("popover content stays interactive", innerState.Hovered && innerState.Held,
            $"hovered={innerState.Hovered} held={innerState.Held}");

        ctx.BeginFrame(0.2, 400f, 300f);
        ctx.Input.MouseX = 120f;
        ctx.Input.MouseY = 140f;
        ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        underState = ui.Action(2001, under);
        ui.Popover(0x4C415945, ref open, anchor, options, content);
        Check("release does not click occluded control", innerClicks == 1 && !underState.Hovered,
            $"clicks={innerClicks} hovered={underState.Hovered}");

        open = false;
        ctx.BeginFrame(0.4, 400f, 300f);
        ui = new Ui(ctx);
        ui.Popover(0x4C415945, ref open, anchor, options, content);
        ctx.BeginFrame(0.6, 400f, 300f);
        ui = new Ui(ctx);
        ui.Popover(0x4C415945, ref open, anchor, options, content);
        ctx.BeginFrame(0.8, 400f, 300f);
        ctx.Input.MouseX = 120f;
        ctx.Input.MouseY = 140f;
        ui = new Ui(ctx);
        underState = ui.Action(2001, under);
        Check("occlusion lifts after popover exits", underState.Hovered, underState.Hovered.ToString());

        // 非模态浮层只遮挡面板矩形，面板外底层照常响应
        var nctx = new UiContext();
        nctx.Glyphs = FakeGlyphs.Create();
        bool nopen = true;
        var noptions = options with { Modal = false };
        WidgetState nUnder = default;
        PopoverContent empty = (ref Ui ui, in Rect panel) => { };
        nctx.BeginFrame(0.0, 400f, 300f);
        nctx.Input.MouseX = 120f;
        nctx.Input.MouseY = 140f;
        ui = new Ui(nctx);
        ui.Popover(0x4E4D4F44, ref nopen, anchor, noptions, empty);

        nctx.BeginFrame(0.1, 400f, 300f);
        nctx.Input.MouseX = 120f;
        nctx.Input.MouseY = 140f;
        ui = new Ui(nctx);
        nUnder = ui.Action(2001, under);
        ui.Popover(0x4E4D4F44, ref nopen, anchor, noptions, empty);
        Check("non-modal popover occludes its panel", !nUnder.Hovered);

        nctx.BeginFrame(0.2, 400f, 300f);
        nctx.Input.MouseX = 20f;
        nctx.Input.MouseY = 20f;
        ui = new Ui(nctx);
        nUnder = ui.Action(2001, new Rect(0f, 0f, 400f, 300f));
        ui.Popover(0x4E4D4F44, ref nopen, anchor, noptions, empty);
        Check("non-modal popover leaves outside interactive", nUnder.Hovered);

        // 非模态浮层：点击外部按钮在同一个手势里既关闭弹层又触发下方按钮
        var cctx = new UiContext();
        cctx.Glyphs = FakeGlyphs.Create();
        bool copen = true;
        int outsideClicks = 0;
        var outsideRect = new Rect(10f, 10f, 80f, 30f);
        var coptions = options with { Modal = false, ExemptAnchor = true, DismissOnOutside = true };
        WidgetState outsideState = default;
        cctx.BeginFrame(0.0, 400f, 300f);
        cctx.Input.MouseX = 20f;
        cctx.Input.MouseY = 20f;
        ui = new Ui(cctx);
        ui.Popover(0x50415353, ref copen, anchor, coptions, empty);

        cctx.BeginFrame(0.1, 400f, 300f);
        cctx.Input.MouseX = 20f;
        cctx.Input.MouseY = 20f;
        cctx.Input.LeftPressed = true;
        ui = new Ui(cctx);
        outsideState = ui.Action(3001, outsideRect);
        ui.Popover(0x50415353, ref copen, anchor, coptions, empty);
        Check("non-modal popover press reaches underlying and dismisses",
            outsideState.Held && !copen, $"held={outsideState.Held} open={copen}");

        cctx.BeginFrame(0.2, 400f, 300f);
        cctx.Input.MouseX = 20f;
        cctx.Input.MouseY = 20f;
        cctx.Input.LeftReleased = true;
        ui = new Ui(cctx);
        outsideState = ui.Action(3001, outsideRect);
        if (outsideState.Clicked) outsideClicks++;
        ui.Popover(0x50415353, ref copen, anchor, coptions, empty);
        Check("non-modal popover outside click-through completes in one gesture",
            outsideClicks == 1, $"clicks={outsideClicks}");

        // ExemptAnchor：点锚点不触发 outside dismiss，由锚点按钮自己切换
        bool aopen = true;
        cctx.BeginFrame(0.3, 400f, 300f);
        ui = new Ui(cctx);
        ui.Popover(0x414E4348, ref aopen, anchor, coptions, empty);
        cctx.BeginFrame(0.4, 400f, 300f);
        cctx.Input.MouseX = 110f;
        cctx.Input.MouseY = 105f;
        cctx.Input.LeftPressed = true;
        ui = new Ui(cctx);
        ui.Popover(0x414E4348, ref aopen, anchor, coptions, empty);
        Check("non-modal popover exempts anchor press", aopen, aopen.ToString());

        // 模态浮层打开时滚轮不再滚动底层列表
        var wctx = new UiContext();
        wctx.Glyphs = FakeGlyphs.Create();
        var wheelTable = new TableView
        {
            Columns = new[] { TableColumn.Flexible("标题") },
            RowHeight = 40f,
            HeaderHeight = 0f,
            RowCount = 1000,
            InteractionId = 0x57484545,
        };
        bool wopen = true;
        wctx.BeginFrame(0.0, 400f, 300f);
        ui = new Ui(wctx);
        ui.Popover(0x574F50, ref wopen, anchor, options, empty);
        wctx.BeginFrame(0.05, 400f, 300f);
        wctx.Input.MouseX = 50f;
        wctx.Input.MouseY = 50f;
        wctx.Input.WheelNotches = -1f;
        ui = new Ui(wctx);
        ui.Table(wheelTable, new Rect(0f, 0f, 300f, 200f));
        ui.Popover(0x574F50, ref wopen, anchor, options, empty);
        Check("modal popover blocks wheel under it",
            wheelTable.Scroll.Goal is null && wheelTable.Scroll.Y == 0f,
            $"y={wheelTable.Scroll.Y} goal={wheelTable.Scroll.Goal?.ToString() ?? "null"}");

        // 模态 Dialog 整窗遮挡底层，包含键盘激活
        var dctx = new UiContext();
        dctx.Glyphs = FakeGlyphs.Create();
        bool dopen = true;
        var doptions = DialogOptions.New with
        {
            Width = 200f,
            Height = 100f,
            EnterSeconds = 0.01f,
            ExitSeconds = 0.01f,
        };
        var dcontent = new DialogContent(DrawDialogContent);
        dctx.BeginFrame(0.0, 400f, 300f);
        ui = new Ui(dctx);
        ui.Dialog(0x444C47, ref dopen, doptions, dcontent);

        dctx.BeginFrame(0.1, 400f, 300f);
        dctx.Input.MouseX = 20f;
        dctx.Input.MouseY = 20f;
        dctx.Input.EnterPressed = true;
        dctx.FocusedId = 3001;
        ui = new Ui(dctx);
        var dUnder = ui.Action(3001, new Rect(0f, 0f, 100f, 100f), focusable: true);
        ui.Dialog(0x444C47, ref dopen, doptions, dcontent);
        Check("dialog blocks underlying hover and keys",
            !dUnder.Hovered && !dUnder.Activated, $"hovered={dUnder.Hovered} activated={dUnder.Activated}");
    }

    private static void FocusTrapChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        DrawFocusFrame(ctx);
        int a = WidgetId.Hash("fa");
        int b = WidgetId.Hash("fb");
        int c = WidgetId.Hash("fc");

        ctx.BeginFrame(1.0, 400f, 300f);
        ctx.FocusedId = a;
        ctx.Input.TabPressed = true;
        var ui = new Ui(ctx);
        ui.HandleFocusNavigation();
        Check("tab enters modal layer", ctx.FocusedId == b, ctx.FocusedId.ToString());
        DrawFocusFrame(ctx);

        ctx.BeginFrame(2.0, 400f, 300f);
        ctx.FocusedId = b;
        ctx.Input.TabPressed = true;
        ui = new Ui(ctx);
        ui.HandleFocusNavigation();
        Check("tab stays inside modal layer", ctx.FocusedId == c, ctx.FocusedId.ToString());
    }

    private static void DrawFocusFrame(UiContext ctx)
    {
        ctx.BeginFrame(ctx.Now + 0.1, 400f, 300f);
        var ui = new Ui(ctx);
        using (ui.Column(new Rect(0f, 0f, 300f, 300f), 4f))
        {
            ui.Button("fa", "A");
            ctx.FocusLayer = 1;
            ui.Button("fb", "B");
            ui.Button("fc", "C");
            ctx.FocusLayer = 0;
            ui.Button("fd", "D");
        }
    }

    private static void DrawDialogContent(ref Ui ui, in Rect panel)
    {
        var r = new Rect(panel.X + 10f, panel.Y + 10f, 60f, 30f);
        ui.Action(0x4449414C, r, focusable: true);
    }

    private static void DialogChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        bool open = true;
        var options = DialogOptions.New with { Width = 200f, Height = 100f };
        var content = new DialogContent(DrawDialogContent);

        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var d0 = ui.Dialog(0x444C47, ref open, options, content);
        Check("dialog starts entering", d0.Visible && d0.Progress == 0f);

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        var d1 = ui.Dialog(0x444C47, ref open, options, content);
        Check("dialog entered", d1.Visible && d1.Progress > 0f && d1.Progress < 1f,
            d1.Progress.ToString());

        ctx.BeginFrame(0.5, 400f, 300f);
        ui = new Ui(ctx);
        ui.Dialog(0x444C47, ref open, options, content);
        ctx.BeginFrame(0.6, 400f, 300f);
        ctx.Input.EscapePressed = true;
        ui = new Ui(ctx);
        var d2 = ui.Dialog(0x444C47, ref open, options, content);
        Check("dialog closes on escape", !open && d2.Dismissed);

        ctx.BeginFrame(1.0, 400f, 300f);
        ui = new Ui(ctx);
        var d3 = ui.Dialog(0x444C47, ref open, options, content);
        Check("dialog hides after exit", !d3.Visible);
    }

    private static int _menuClicks;
    private static void OnMenuA() => _menuClicks++;
    private static void OnMenuB() => _menuClicks += 10;
    private static void PopoverTestContent(ref Ui ui, in Rect panel) { }

    private static void PopoverAndMenuChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var content = new PopoverContent(PopoverTestContent);
        bool open = true;
        var options = PopoverOptions.Default with { Width = 100f, Height = 50f };
        var anchor = new Rect(100f, 100f, 40f, 20f);

        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var r0 = ui.Popover(0x504F50, ref open, anchor, options, content);
        Check("popover starts entering", r0.Visible && r0.Progress == 0f);

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        var r1 = ui.Popover(0x504F50, ref open, anchor, options, content);
        Check("popover animates in", r1.Visible && r1.Progress > 0f && r1.Progress < 1f);

        ctx.BeginFrame(0.3, 400f, 300f);
        ctx.Input.EscapePressed = true;
        ui = new Ui(ctx);
        var r2 = ui.Popover(0x504F50, ref open, anchor, options, content);
        Check("popover closes on escape", !open && r2.Dismissed);

        ctx.BeginFrame(0.6, 400f, 300f);
        ui = new Ui(ctx);
        var r3 = ui.Popover(0x504F50, ref open, anchor, options, content);
        Check("popover hides after exit", !r3.Visible);

        bool open2 = true;
        ctx.BeginFrame(0.7, 400f, 300f);
        ui = new Ui(ctx);
        ui.Popover(0x504F51, ref open2, anchor, options, content);
        ctx.BeginFrame(0.9, 400f, 300f);
        ctx.Input.LeftPressed = true;
        ctx.Input.MouseX = 10f;
        ctx.Input.MouseY = 10f;
        ui = new Ui(ctx);
        var r4 = ui.Popover(0x504F51, ref open2, anchor, options, content);
        Check("popover closes on outside press", !open2 && r4.Dismissed);

        bool open3 = true;
        ctx.BeginFrame(1.0, 400f, 300f);
        ui = new Ui(ctx);
        var r5 = ui.Popover(0x504F52, ref open3, default, options, content);
        Check("popover hides without anchor", !open3 && !r5.Visible);

        bool menuOpen = true;
        _menuClicks = 0;
        MenuEntry[] entries =
        [
            new MenuEntry("A", OnMenuA),
            new MenuEntry("", separator: true),
            new MenuEntry("B", OnMenuB),
        ];
        var menuOptions = PopupMenuOptions.Default with
        {
            Width = 120f,
            RowHeight = 30f,
            PaddingY = 4f,
            SidePadding = 0f,
            SeparatorHeight = 6f,
            IconSize = 16f,
            IconInset = 8f,
            TextInset = 12f,
            TextRightPad = 12f,
            HoverRadius = 6f,
            Side = PopoverSide.Below,
            Align = PopoverAlign.Start,
            Offset = 0f,
            Margin = 0f,
            EnterSeconds = 0.01f,
            ExitSeconds = 0.01f,
        };
        var menuAnchor = new Rect(10f, 10f, 10f, 10f);
        ctx.BeginFrame(2.0, 400f, 300f);
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 30f;
        ui = new Ui(ctx);
        var m0 = ui.PopupMenu(0x4D454E55, ref menuOpen, menuAnchor, entries, menuOptions);
        Check("popup menu opens", m0.Visible);

        ctx.BeginFrame(2.1, 400f, 300f);
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 30f;
        ctx.Input.LeftPressed = true;
        ui = new Ui(ctx);
        ui.PopupMenu(0x4D454E55, ref menuOpen, menuAnchor, entries, menuOptions);

        ctx.BeginFrame(2.2, 400f, 300f);
        ctx.Input.MouseX = 20f;
        ctx.Input.MouseY = 30f;
        ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        ui.PopupMenu(0x4D454E55, ref menuOpen, menuAnchor, entries, menuOptions);
        Check("popup menu click invokes entry", _menuClicks == 1 && !menuOpen, $"clicks={_menuClicks}");

        bool menuOpen2 = true;
        _menuClicks = 0;
        ctx.BeginFrame(3.0, 400f, 300f);
        ui = new Ui(ctx);
        ui.PopupMenu(0x4D454E56, ref menuOpen2, menuAnchor, entries, menuOptions);
        ctx.BeginFrame(3.1, 400f, 300f);
        ctx.Input.DownPressedKey = true;
        ui = new Ui(ctx);
        ui.PopupMenu(0x4D454E56, ref menuOpen2, menuAnchor, entries, menuOptions);
        ctx.BeginFrame(3.2, 400f, 300f);
        ctx.Input.EnterPressed = true;
        ui = new Ui(ctx);
        ui.PopupMenu(0x4D454E56, ref menuOpen2, menuAnchor, entries, menuOptions);
        Check("popup menu keyboard selects and activates", _menuClicks == 1 && !menuOpen2, $"clicks={_menuClicks}");

        var clipCtx = new UiContext();
        clipCtx.Glyphs = FakeGlyphs.Create();
        clipCtx.BeginFrame(4.0, 400f, 300f);
        ui = new Ui(clipCtx);
        using (ui.Clip(new Rect(0f, 0f, 100f, 100f)))
        {
            Check("IsVisible inside clip", ui.IsVisible(new Rect(10f, 10f, 50f, 50f)));
            Check("IsVisible rejects outside clip", !ui.IsVisible(new Rect(150f, 10f, 50f, 50f)));
        }

        var blockCtx = new UiContext();
        blockCtx.Glyphs = FakeGlyphs.Create();
        blockCtx.BeginFrame(5.0, 400f, 300f);
        ui = new Ui(blockCtx);
        blockCtx.ClicksBlocked = true;
        blockCtx.Input.MouseX = 20f;
        blockCtx.Input.MouseY = 20f;
        blockCtx.Input.LeftPressed = true;
        var blocked = ui.Action(99, new Rect(0f, 0f, 200f, 100f));
        Check("ClicksBlocked keeps hover but blocks press", blocked.Hovered && !blocked.Held);
    }

    private static void LayoutAndButtonChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        Rect slot;
        using (ui.Row(new Rect(0f, 0f, 300f, 28f), 0f))
            slot = ui.Slot(SizeSpec.Fixed(114f), SizeSpec.Fixed(28f)).Rect;
        Check("Slot keeps fixed width in row", slot.W == 114f && slot.H == 28f, slot.ToString());

        var style = new ButtonStyle
        {
            Body = Look.Of(new BoxStyle { Fill = Color.White, Radius = 8f }),
            Label = Look.Of(new TextStyle { Color = Color.White, Scale = 1f }),
        };
        float labelW = ui.MeasureText("AB", 1f);
        var options = new ButtonOptions { Icon = IconId.Add, IconSize = 16f, IconGap = 6f, PadX = 20f };
        float width = ui.ButtonWidth("AB", options, style);
        Check("ButtonWidth includes icon and padding", MathF.Abs(width - (labelW + 22f + 40f)) < 0.01f,
            width.ToString());
    }
}
