using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Render;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

internal static partial class Program
{
    private sealed class FakeStyleAtlas : IStyleAtlas
    {
        public readonly AtlasRect GlowRect = new(0, 0, 16, 16, 256, 256);
        public NineSlice RoundedFill(float radius, float borderWidth) => default;
        public NineSlice RoundedBorder(float radius, float borderWidth) => default;
        public NineSlice Shadow(float radius, float spread)
            => new(new AtlasRect(0, 0, 16, 16, 256, 256), 4, 4, 4, 4, 1f);
        public float ShadowSpread(float spread) => spread;
        public AtlasRect Glow() => GlowRect;
    }

    private static void LayerAndDeferChecks()
    {
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var r = new Rect(0, 0, 100, 100);

        ui.Fill(r, Color.White);
        using (ui.PushOpacity(0.5f))
        {
            ui.Fill(r, Color.White);
            using (ui.PushOpacity(0.5f)) ui.Fill(r, Color.White);
            ui.Fill(r, Color.White);
        }
        ui.Fill(r, Color.White);
        var verts = ui.Vertices;
        Check("opacity scope multiplies vertex alpha", MathF.Abs(verts[0].A - 1f) < 0.001f
            && MathF.Abs(verts[4].A - 0.5f) < 0.001f
            && MathF.Abs(verts[8].A - 0.25f) < 0.001f
            && MathF.Abs(verts[12].A - 0.5f) < 0.001f
            && MathF.Abs(verts[16].A - 1f) < 0.001f,
            $"{verts[0].A}/{verts[4].A}/{verts[8].A}/{verts[16].A}");

        int beforeZero = ui.VertexCount;
        using (ui.PushOpacity(0f)) ui.Fill(r, Color.White);
        Check("opacity zero skips geometry", ui.VertexCount == beforeZero);

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        var bounds = new Rect(0, 0, 100, 100);
        using (ui.PushTransform(bounds, 0.5f, 10f, 20f))
        {
            ui.Fill(bounds, Color.White);
            using (ui.PushTransform(bounds, 0.5f, 0f, 0f)) ui.Fill(bounds, Color.White);
        }
        verts = ui.Vertices;
        Check("transform scales around bounds center and offsets", MathF.Abs(verts[0].X - 35f) < 0.01f
            && MathF.Abs(verts[0].Y - 45f) < 0.01f && MathF.Abs(verts[2].X - 85f) < 0.01f
            && MathF.Abs(verts[2].Y - 95f) < 0.01f,
            $"bl=({verts[0].X},{verts[0].Y}) tr=({verts[2].X},{verts[2].Y})");
        // 内层再缩 0.5：合成后 x' = 0.25x + 47.5，y' = 0.25y + 57.5
        Check("nested transform composes", MathF.Abs(verts[4].X - 47.5f) < 0.01f
            && MathF.Abs(verts[4].Y - 57.5f) < 0.01f && MathF.Abs(verts[6].X - 72.5f) < 0.01f
            && MathF.Abs(verts[6].Y - 82.5f) < 0.01f,
            $"bl=({verts[4].X},{verts[4].Y}) tr=({verts[6].X},{verts[6].Y})");
        ui.Fill(bounds, Color.White);
        Check("transform scope restores", MathF.Abs(ui.Vertices[8].X - 0f) < 0.01f);

        // 命中测试跟着变换走
        int hitId = WidgetId.Mix(77, 1);
        ctx.BeginFrame(0.2, 400f, 300f);
        ctx.Input.MouseX = 60f; ctx.Input.MouseY = 70f;
        ctx.Input.LeftPressed = true; ctx.Input.LeftDown = true;
        ui = new Ui(ctx);
        WidgetState st;
        using (ui.PushTransform(new Rect(0, 0, 100, 100), 0.5f, 10f, 20f)) st = ui.Action(hitId, new Rect(0, 0, 100, 100));
        Check("hover/hit uses transformed rect", st.Hovered && st.Held, $"hovered={st.Hovered} held={st.Held}");

        ctx.BeginFrame(0.3, 400f, 300f);
        ctx.Input.MouseX = 60f; ctx.Input.MouseY = 70f;
        ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        using (ui.PushTransform(new Rect(0, 0, 100, 100), 0.5f, 10f, 20f)) st = ui.Action(hitId, new Rect(0, 0, 100, 100));
        Check("click fires inside transformed rect", st.Clicked);

        ctx.BeginFrame(0.4, 400f, 300f);
        ctx.Input.MouseX = 20f; ctx.Input.MouseY = 20f;
        ui = new Ui(ctx);
        using (ui.PushTransform(new Rect(0, 0, 100, 100), 0.5f, 10f, 20f)) st = ui.Action(hitId, new Rect(0, 0, 100, 100));
        Check("untransformed point no longer hits", !st.Hovered);

        // 帧末提交
        int painted = 0;
        ctx.BeginFrame(0.5, 400f, 300f);
        ui = new Ui(ctx);
        ui.Post(() => painted = 42);
        Check("posted command does not run mid-frame", painted == 0);
        ctx.MeasureOnly = true;
        ui.Post(() => painted = 99);
        ctx.MeasureOnly = false;
        ui.EndFrame();
        Check("EndFrame flushes posted command once", painted == 42, painted.ToString());
        Check("deferred command requests next frame", ctx.NeedsAnotherFrame);

        ctx.BeginFrame(0.6, 400f, 300f);
        ui = new Ui(ctx);
        ui.Post(() => painted = 7);
        ctx.ResetFrameContent();
        ui.EndFrame();
        Check("reset drops pending commands", painted == 42, painted.ToString());

        // 测量阶段 Hit 一律不命中
        ctx.BeginFrame(0.7, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 50f;
        ctx.MeasureOnly = true;
        Check("HitTest is false while measuring", !ui.Hit(new Rect(0, 0, 100, 100)));
    }

    private static void HoverAndScrollChecks()
    {
        var ctx = new UiContext();
        int id = WidgetId.Mix(900, 1);
        var r = new Rect(0, 0, 100, 60);
        ctx.BeginFrame(0, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 30f;
        var ui = new Ui(ctx);
        var st = ui.Hover(id, r);
        Check("hover primitive reports hover without focus or capture",
            st.Hovered && !st.Held && !st.Clicked && ctx.FocusedId == 0 && ctx.ActiveId == 0,
            $"hovered={st.Hovered} active={ctx.ActiveId}");

        ctx.BeginFrame(0.016, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 30f;
        ctx.Input.LeftPressed = true; ctx.Input.LeftDown = true;
        ui = new Ui(ctx);
        st = ui.Hover(id, r);
        Check("hover primitive ignores mouse press", ctx.ActiveId == 0 && !st.Held);

        ctx.BeginFrame(0.032, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 30f;
        ctx.Input.LeftDown = false; ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        st = ui.Hover(id, r);
        Check("hover primitive ignores release click", !st.Clicked);

        // 滚动中不认悬停
        ctx.BeginFrame(0.05, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 30f;
        ctx.ScrollActive = true;
        ui = new Ui(ctx);
        st = ui.Hover(id, r);
        Check("hover suppressed while scrolling", !st.Hovered);

        ctx.BeginFrame(0.07, 400f, 300f);
        Check("scroll active resets next frame", !ctx.ScrollActive);

        // 交互控件同样在滚动中不认悬停
        int actionId = WidgetId.Mix(900, 2);
        ctx.BeginFrame(0.08, 400f, 300f);
        ctx.Input.MouseX = 50f; ctx.Input.MouseY = 30f;
        ctx.ScrollActive = true;
        ui = new Ui(ctx);
        Check("actions suppress hover while scrolling", !ui.Action(actionId, r, focusable: false).Hovered);
    }

    private struct StripCapture
    {
        public int Count;
        public ChoiceSlot[] Slots;
        public int[] Indices;
        public float[] Selects;
    }

    private static void ChoiceStripChecks()
    {
        var ctx = new UiContext();
        var slots = new ChoiceSlot[16];
        var indices = new int[16];
        var selects = new float[16];
        var capture = new StripCapture { Slots = slots, Indices = indices, Selects = selects };
        ChoiceStripPainter painter = (ref Ui ui, in ChoiceSlot slot) =>
        {
            capture.Slots[capture.Count] = slot;
            capture.Indices[capture.Count] = slot.Index;
            capture.Selects[capture.Count] = slot.SelectT;
            capture.Count++;
        };
        var options = new ChoiceStripOptions
        {
            IdBase = 5000, ItemWidth = 40f, MaxVisible = 5, MaxWidth = 400f, SidePadding = 4f,
        };
        var area = new Rect(0, 0, 400, 60);

        int selected = 6;
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var result = ui.ChoiceStrip(area, 12, ref selected, options, painter);
        Check("strip windows around selection", capture.Count == 5
            && indices[0] == 4 && indices[1] == 5 && indices[2] == 6 && indices[3] == 7 && indices[4] == 8,
            $"{indices[0]},{indices[1]},{indices[2]},{indices[3]},{indices[4]}");
        Check("strip centers and spaces slots", MathF.Abs(slots[0].Rect.X - 4f) < 0.01f
            && MathF.Abs(slots[1].Rect.X - 92f) < 0.01f && slots[2].Active
            && MathF.Abs(selects[2] - 1f) < 0.001f && selects[0] < 0.001f,
            $"x0={slots[0].Rect.X} x1={slots[1].Rect.X} sel={selects[2]}");
        Check("strip reports no change without input", !result.Changed && selected == 6);

        // 环绕开窗
        capture.Count = 0;
        selected = 0;
        ctx.BeginFrame(0.02, 400f, 300f);
        ui = new Ui(ctx);
        ui.ChoiceStrip(area, 12, ref selected, options, painter);
        Check("strip wraps window at ends", indices[0] == 10 && indices[1] == 11 && indices[2] == 0 && indices[4] == 2,
            $"{indices[0]},{indices[1]},{indices[2]},{indices[4]}");

        // 点击非选中项
        selected = 6;
        float slot0X = 4f + 20f;
        float midY = 30f;
        ctx.BeginFrame(0.05, 400f, 300f);
        ctx.Input.MouseX = slot0X; ctx.Input.MouseY = midY;
        ctx.Input.LeftPressed = true; ctx.Input.LeftDown = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        ui.ChoiceStrip(area, 12, ref selected, options, painter);
        ctx.BeginFrame(0.07, 400f, 300f);
        ctx.Input.MouseX = slot0X; ctx.Input.MouseY = midY;
        ctx.Input.LeftDown = false; ctx.Input.LeftReleased = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        result = ui.ChoiceStrip(area, 12, ref selected, options, painter);
        Check("clicking inactive slot selects it", result.Changed && selected == 4, $"selected={selected}");

        // 点击选中项返回 Activated
        int activeSlot = 2;
        float activeX = 4f + activeSlot * 88f + 20f;
        var selForActive = 6;
        ctx.BeginFrame(0.1, 400f, 300f);
        ctx.Input.MouseX = activeX; ctx.Input.MouseY = midY;
        ctx.Input.LeftPressed = true; ctx.Input.LeftDown = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        ui.ChoiceStrip(area, 12, ref selForActive, options, painter);
        ctx.BeginFrame(0.12, 400f, 300f);
        ctx.Input.MouseX = activeX; ctx.Input.MouseY = midY;
        ctx.Input.LeftDown = false; ctx.Input.LeftReleased = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        result = ui.ChoiceStrip(area, 12, ref selForActive, options, painter);
        Check("clicking active slot activates", result.Activated && result.ActivatedIndex == 6 && selForActive == 6,
            $"activated={result.Activated} index={result.ActivatedIndex}");

        // 焦点内左右键
        int keySel = 6;
        ctx.BeginFrame(0.2, 400f, 300f);
        capture.Count = 0;
        ui = new Ui(ctx);
        ui.ChoiceStrip(area, 12, ref keySel, options, painter);
        ctx.BeginFrame(0.22, 400f, 300f);
        ctx.FocusedId = 5000 + keySel;
        ctx.Input.RightPressedKey = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        result = ui.ChoiceStrip(area, 12, ref keySel, options, painter);
        Check("arrows move selection and focus inside strip",
            result.Changed && keySel == 7 && ctx.FocusedId == 5000 + 7,
            $"sel={keySel} focus={ctx.FocusedId}");
        ctx.BeginFrame(0.24, 400f, 300f);
        ctx.FocusedId = 5000 + keySel;
        ctx.Input.LeftPressedKey = true;
        capture.Count = 0;
        ui = new Ui(ctx);
        result = ui.ChoiceStrip(area, 12, ref keySel, options, painter);
        Check("left arrow moves back", result.Changed && keySel == 6 && ctx.FocusedId == 5000 + 6);

        // 横向滚轮
        int wheelSel = 6;
        ctx.FocusedId = 0;
        ctx.BeginFrame(0.3, 400f, 300f);
        ctx.Input.MouseX = 200f; ctx.Input.MouseY = 30f;
        capture.Count = 0;
        ui = new Ui(ctx);
        ui.ChoiceStrip(area, 12, ref wheelSel, options, painter);
        ctx.BeginFrame(0.32, 400f, 300f);
        ctx.Input.MouseX = 200f; ctx.Input.MouseY = 30f;
        ctx.Input.WheelPixelsX = 90f;
        capture.Count = 0;
        ui = new Ui(ctx);
        result = ui.ChoiceStrip(area, 12, ref wheelSel, options, painter);
        Check("horizontal wheel switches selection", result.Changed && wheelSel == 7, $"sel={wheelSel}");
    }

    private static void TransitionChecks()
    {
        var ctx = new UiContext { AnimationsEnabled = true };
        int id = 7001;
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        float t0 = ui.KeyFade(id, 1, 0.3f);
        Check("key fade returns 1 on first key", MathF.Abs(t0 - 1f) < 0.001f, t0.ToString());

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        float t1 = ui.KeyFade(id, 2, 0.3f);
        Check("key fade starts at 0 on key change", t1 < 0.01f, t1.ToString());

        ctx.BeginFrame(0.25, 400f, 300f);
        ui = new Ui(ctx);
        float t2 = ui.KeyFade(id, 2, 0.3f);
        Check("key fade progresses", t2 > 0.3f && t2 < 1f, t2.ToString());

        ctx.BeginFrame(0.5, 400f, 300f);
        ui = new Ui(ctx);
        float t3 = ui.KeyFade(id, 2, 0.3f);
        Check("key fade completes", MathF.Abs(t3 - 1f) < 0.001f, t3.ToString());

        ctx.BeginFrame(0.6, 400f, 300f);
        ctx.MeasureOnly = true;
        ui = new Ui(ctx);
        Check("key fade is inert while measuring", MathF.Abs(ui.KeyFade(7002, 5, 0.3f) - 1f) < 0.001f);
        ctx.MeasureOnly = false;

        var a = new AtlasRect(0, 0, 16, 16, 256, 256);
        var b = new AtlasRect(16, 0, 16, 16, 256, 256);
        int imgId = 7100;
        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        bool f0 = ui.CrossFadeImage(imgId, new Rect(0, 0, 64, 64), a, 1);
        Check("crossfade first draw shows only current", !f0 && ui.VertexCount == 4, ui.VertexCount.ToString());

        ctx.BeginFrame(0.1, 400f, 300f);
        ui = new Ui(ctx);
        bool f1 = ui.CrossFadeImage(imgId, new Rect(0, 0, 64, 64), b, 2);
        Check("crossfade draws previous plus fading current", f1 && ui.VertexCount == 8, $"fading={f1} verts={ui.VertexCount}");
        var verts = ui.Vertices;
        Check("crossfade previous is opaque and current starts clear", MathF.Abs(verts[0].A - 1f) < 0.001f
            && verts[4].A < 0.01f, $"{verts[0].A}/{verts[4].A}");

        ctx.BeginFrame(0.25, 400f, 300f);
        ui = new Ui(ctx);
        bool f12 = ui.CrossFadeImage(imgId, new Rect(0, 0, 64, 64), b, 2);
        Check("crossfade current is partial mid-fade", f12 && ui.VertexCount == 8
            && ui.Vertices[4].A > 0.1f && ui.Vertices[4].A < 1f, ui.Vertices[4].A.ToString());

        ctx.BeginFrame(0.6, 400f, 300f);
        ui = new Ui(ctx);
        bool f2 = ui.CrossFadeImage(imgId, new Rect(0, 0, 64, 64), b, 2);
        Check("crossfade settles to current only", !f2 && ui.VertexCount == 4
            && MathF.Abs(ui.Vertices[0].A - 1f) < 0.001f, $"fading={f2} verts={ui.VertexCount}");

        ctx.AnimationsEnabled = false;
        ctx.BeginFrame(0.7, 400f, 300f);
        ui = new Ui(ctx);
        bool f3 = ui.CrossFadeImage(imgId, new Rect(0, 0, 64, 64), a, 3);
        Check("crossfade is instant when animations disabled", !f3 && ui.VertexCount == 4);
    }

    private static void GraphicsExtrasChecks()
    {
        var stops = new[]
        {
            new GradientStop(0f, Color.Black),
            new GradientStop(0.5f, new Color(255, 0, 0)),
            new GradientStop(1f, Color.White),
        };
        var quarter = GradientStops.Sample(stops, 0.25f);
        Check("gradient stops interpolate between stops", quarter.R == 127 && quarter.G == 0 && quarter.B == 0,
            quarter.ToString());
        Check("gradient stops hit exact stop", GradientStops.Sample(stops, 0.5f) == new Color(255, 0, 0));
        Check("gradient stops clamp ends", GradientStops.Sample(stops, -1f) == Color.Black
            && GradientStops.Sample(stops, 2f) == Color.White);

        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        ui.GradientRect(new Rect(0, 0, 100, 20), stops, 1f, 0f);
        Check("multi-stop horizontal gradient splits strips", ui.VertexCount == 8, ui.VertexCount.ToString());
        Check("first strip ends at middle stop", ui.Vertices[1].R > 0.95f && ui.Vertices[1].G < 0.05f,
            $"r={ui.Vertices[1].R} g={ui.Vertices[1].G}");

        ctx.BeginFrame(0.02, 400f, 300f);
        ui = new Ui(ctx);
        ui.GradientRect(new Rect(0, 0, 100, 100), stops, 1f, 1f);
        Check("diagonal multi-stop gradient uses grid", ui.VertexCount > 8, ui.VertexCount.ToString());

        ctx.BeginFrame(0.03, 400f, 300f);
        ui = new Ui(ctx);
        ui.RadialGradient(new Rect(0, 0, 80, 60), Color.White, Color.Transparent);
        Check("radial gradient emits mesh", ui.VertexCount == 8 * 6 * 4, ui.VertexCount.ToString());
        bool centerWhite = false, edgeClear = false;
        var rv = ui.Vertices;
        for (int i = 0; i < rv.Length; i++)
        {
            if (MathF.Abs(rv[i].X - 40f) < 0.01f && MathF.Abs(rv[i].Y - 30f) < 0.01f && rv[i].A > 0.99f) centerWhite = true;
            if (rv[i].X == 0f && rv[i].Y == 0f && rv[i].A < 0.01f) edgeClear = true;
        }
        Check("radial gradient center is inner and corner is outer", centerWhite && edgeClear,
            $"center={centerWhite} edge={edgeClear}");

        ctx.StyleAtlas = new FakeStyleAtlas();
        ctx.BeginFrame(0.04, 400f, 300f);
        ui = new Ui(ctx);
        ui.GlowEllipse(100f, 50f, 30f, 20f, Color.White.WithAlpha(0.5f));
        Check("glow ellipse maps center and radii to quad", ui.VertexCount == 4
            && MathF.Abs(ui.Vertices[0].X - 70f) < 0.01f && MathF.Abs(ui.Vertices[0].Y - 30f) < 0.01f
            && MathF.Abs(ui.Vertices[2].X - 130f) < 0.01f && MathF.Abs(ui.Vertices[2].Y - 70f) < 0.01f,
            $"bl=({ui.Vertices[0].X},{ui.Vertices[0].Y}) tr=({ui.Vertices[2].X},{ui.Vertices[2].Y})");

        ctx.BeginFrame(0.05, 400f, 300f);
        ui = new Ui(ctx);
        ui.Shadow(new Rect(10, 10, 40, 20), 8f, Color.Black.WithAlpha(0.5f), 4f, 6f, 8f);
        Check("shadow with offset draws geometry", ui.VertexCount > 0, ui.VertexCount.ToString());

        var light = ColorTone.OnMedia(new Color(230, 230, 230));
        var dark = ColorTone.OnMedia(new Color(25, 25, 30));
        Check("tone picks dark ink on light media", light.Light && light.Ink.R < 60 && light.InkDim.A < 255);
        Check("tone picks white ink on dark media", !dark.Light && dark.Ink == Color.White && dark.ChipFill.A > 0);
        Check("luminance classifies mid gray", ColorTone.IsLight(new Color(200, 200, 200))
            && !ColorTone.IsLight(new Color(40, 40, 40)));
    }


    private static void ShortcutRoutingChecks()
    {
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        ctx.Input.Push(InputEvent.KeyDown(KeyCode.K, KeyModifiers.Primary | KeyModifiers.Gui, false));
        var ui = new Ui(ctx);
        int fired = 0;
        bool first = ui.Shortcut(KeyCode.K, KeyModifiers.Primary, () => fired++);
        bool second = ui.Shortcut(KeyCode.K, KeyModifiers.Primary, () => fired++);
        Check("shortcut consumes keydown once per frame", first && !second && fired == 1, $"{first}/{second}/{fired}");

        ctx.BeginFrame(0.016, 400f, 300f);
        ctx.Input.SpacePressed = true;
        ui = new Ui(ctx);
        int space = 0;
        bool hitSpace = ui.Shortcut(KeyCode.Space, () => space++);
        Check("shortcut consumes legacy key flag", hitSpace && space == 1 && !ctx.Input.SpacePressed,
            $"{hitSpace}/{space}/{ctx.Input.SpacePressed}");

        ctx.BeginFrame(0.032, 400f, 300f);
        ctx.FocusedId = 42;
        ctx.InputStateId = 42;
        ctx.Input.SpacePressed = true;
        ui = new Ui(ctx);
        bool inText = ui.Shortcut(KeyCode.Space, () => space++);
        Check("shortcut yields to focused text input", !inText && space == 1 && ctx.Input.SpacePressed,
            $"{inText}/{space}/{ctx.Input.SpacePressed}");

        ctx.BeginFrame(0.048, 400f, 300f);
        ctx.Input.Push(InputEvent.KeyDown(KeyCode.K, KeyModifiers.Primary, false));
        ui = new Ui(ctx);
        int search = 0;
        bool textShortcut = ui.Shortcut(KeyCode.K, KeyModifiers.Primary, () => search++, allowInTextInput: true);
        Check("shortcut can explicitly allow text input", textShortcut && search == 1);

        ctx.BeginFrame(0.064, 400f, 300f);
        ctx.FocusedId = 0;
        ctx.InputStateId = 0;
        ui = new Ui(ctx);
        ui.Context.CaptureKey(KeyCode.Left);
        ctx.BeginFrame(0.08, 400f, 300f);
        ctx.Input.LeftPressedKey = true;
        ui = new Ui(ctx);
        int nav = 0;
        bool captured = ui.Shortcut(KeyCode.Left, () => nav++);
        Check("shortcut yields to previous frame key capture", !captured && nav == 0 && ctx.Input.LeftPressedKey);

        ctx.BeginFrame(0.096, 400f, 300f);
        ctx.Input.LeftPressedKey = true;
        ui = new Ui(ctx);
        bool arrow = ui.Shortcut(KeyCode.Left, () => nav++);
        Check("shortcut fires after key capture releases", arrow && nav == 1 && !ctx.Input.LeftPressedKey);

        bool Probe(KeyModifiers actual, KeyModifiers required)
        {
            ctx.BeginFrame(0.1, 400f, 300f);
            ctx.Input.Push(InputEvent.KeyDown(KeyCode.K, actual, false));
            return ctx.Input.ConsumeShortcut(KeyCode.K, required);
        }
        Check("primary shortcut matches platform primary events",
            Probe(KeyModifiers.Gui | KeyModifiers.Primary, KeyModifiers.Primary)
            && Probe(KeyModifiers.Ctrl | KeyModifiers.Primary, KeyModifiers.Primary));
        Check("primary shortcut ignores non-primary physical modifiers",
            !Probe(KeyModifiers.Ctrl, KeyModifiers.Primary)
            && !Probe(KeyModifiers.Gui, KeyModifiers.Primary));
        Check("explicit ctrl and gui stay distinguishable",
            Probe(KeyModifiers.Ctrl, KeyModifiers.Ctrl)
            && Probe(KeyModifiers.Ctrl | KeyModifiers.Primary, KeyModifiers.Ctrl)
            && !Probe(KeyModifiers.Gui | KeyModifiers.Primary, KeyModifiers.Ctrl)
            && Probe(KeyModifiers.Gui | KeyModifiers.Primary, KeyModifiers.Gui)
            && !Probe(KeyModifiers.Ctrl | KeyModifiers.Primary, KeyModifiers.Gui));
        Check("unmodified shortcut rejects extra modifiers",
            Probe(KeyModifiers.None, KeyModifiers.None)
            && !Probe(KeyModifiers.Primary, KeyModifiers.None)
            && !Probe(KeyModifiers.Gui, KeyModifiers.None)
            && !Probe(KeyModifiers.Shift, KeyModifiers.None));
        Check("shortcut requires all requested modifiers",
            Probe(KeyModifiers.Primary | KeyModifiers.Shift, KeyModifiers.Primary | KeyModifiers.Shift)
            && !Probe(KeyModifiers.Primary | KeyModifiers.Shift, KeyModifiers.Primary)
            && !Probe(KeyModifiers.Primary, KeyModifiers.Primary | KeyModifiers.Shift));
    }

    private static void TrayIconFactoryChecks()
    {
        var rgba = new byte[]
        {
            255, 0, 0, 255, 0, 0, 255, 0,
            255, 0, 0, 0, 255, 0, 0, 255,
        };
        var source = PngImage.FromRgba(2, 2, rgba);
        var scaled = TrayIconImageFactory.CreateSquare(source, 1);
        Check("tray icon scales with alpha weighting", scaled.Width == 1 && scaled.Height == 1
            && scaled.Pixels.Span[0].A == 128,
            scaled.Pixels.Span[0].ToString());
        var template = TrayIconImageFactory.CreateSquare(source, 2, new Color(10, 20, 30));
        var pixels = template.Pixels.Span;
        Check("tray template color preserves alpha", pixels[0] == new Color(10, 20, 30, 255)
            && pixels[1].A == 0 && pixels[2].A == 0
            && pixels[3] == new Color(10, 20, 30, 255),
            $"{pixels[0]}/{pixels[1]}/{pixels[2]}/{pixels[3]}");
    }

    private static void ImagePaletteChecks()
    {
        var rgba = new byte[]
        {
            255, 0, 0, 255, 0, 0, 255, 255,
            255, 0, 0, 255, 0, 0, 255, 255,
        };
        var img = PngImage.FromRgba(2, 2, rgba);
        Check("png image pixel reads true RGBA", img.Pixel(0, 0) == new Color(255, 0, 0)
            && img.Pixel(1, 0) == new Color(0, 0, 255), img.Pixel(1, 0).ToString());
        var back = img.ToRgba();
        bool same = back.Length == rgba.Length;
        for (int i = 0; same && i < back.Length; i++) same = back[i] == rgba[i];
        Check("png image rgba round-trips", same);

        var wide = new byte[64 * 32 * 4];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                int o = (y * 64 + x) * 4;
                if (x < 32) { wide[o] = 240; wide[o + 1] = 60; wide[o + 2] = 40; wide[o + 3] = 255; }
                else { wide[o] = 30; wide[o + 1] = 70; wide[o + 2] = 220; wide[o + 3] = 255; }
            }
        }
        var twoTone = PngImage.FromRgba(64, 32, wide);
        var (top, bottom) = twoTone.DominantColors();
        bool hasRed = (top.R > 200 && bottom.R > 200) || (top.R > 200 || bottom.R > 200);
        bool hasBlue = top.B > 180 || bottom.B > 180;
        Check("dominant colors separate two-tone image", hasRed && hasBlue
            && (top.R * 0.299f + top.G * 0.587f + top.B * 0.114f) >= (bottom.R * 0.299f + bottom.G * 0.587f + bottom.B * 0.114f),
            $"{top}/{bottom}");
    }
}
