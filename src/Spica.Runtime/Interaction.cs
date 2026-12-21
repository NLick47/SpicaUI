using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

public static class WidgetId
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Hash(ReadOnlySpan<char> s)
    {
        uint h = 2166136261u;
        for (int i = 0; i < s.Length; i++)
        {
            h ^= s[i];
            h *= 16777619u;
        }
        return h == 0 ? 1 : (int)h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Hash(string s) => Hash(s.AsSpan());

    public static int Mix(int id, int part)
    {
        uint x = (uint)id;
        uint y = (uint)(part + 1) * 0x9E3779B1u;
        x ^= y;
        x ^= x >> 16;
        x *= 0x85EBCA6Bu;
        x ^= x >> 13;
        x *= 0xC2B2AE35u;
        x ^= x >> 16;
        int result = (int)x;
        return result == 0 ? 1 : result;
    }

    public static int Combine(int parent, ReadOnlySpan<char> local)
        => Mix(parent, Hash(local));

    public static int Combine(int parent, string local)
        => Mix(parent, Hash(local));

    public static int Combine(int parent, int local)
        => Mix(parent, local);
}

public ref struct WidgetIdScope
{
    private readonly UiContext _ctx;
    private readonly int _savedDepth;

    public WidgetIdScope(UiContext ctx, int scopeId)
    {
        _ctx = ctx;
        _savedDepth = ctx.IdScopeDepth;
        ctx.PushIdScope(scopeId);
    }

    public readonly int Id(string local) => _ctx.ScopedHash(local);

    public readonly int Id(ReadOnlySpan<char> local) => _ctx.ScopedId(WidgetId.Hash(local));

    public readonly int Id(int local) => _ctx.ScopedId(local);

    public readonly int Mix(string local, int part) => WidgetId.Mix(Id(local), part);

    public readonly int Mix(int local, int part) => WidgetId.Mix(Id(local), part);

    public readonly void Dispose() => _ctx.PopIdScope(_savedDepth);
}

public ref struct PriorityScope
{
    private readonly UiContext _ctx;
    private readonly int _saved;

    public PriorityScope(UiContext ctx, int priorityOver)
    {
        _ctx = ctx;
        _saved = ctx.PriorityOverId;
        ctx.PriorityOverId = priorityOver;
    }

    public readonly void Dispose() => _ctx.PriorityOverId = _saved;
}

public ref struct ActionGroupScope
{
    private readonly UiContext _ctx;
    private readonly int _savedPriority;

    public ActionGroupScope(UiContext ctx, int id)
    {
        _ctx = ctx;
        _savedPriority = ctx.PriorityOverId;
        ctx.PriorityOverId = id;
    }

    public readonly void Dispose() => _ctx.PriorityOverId = _savedPriority;
}

public ref struct InteractionScope
{
    private readonly UiContext _ctx;
    private readonly bool _saved;

    public InteractionScope(UiContext ctx, bool disabled)
    {
        _ctx = ctx;
        _saved = ctx.InteractionDisabled;
        if (disabled) ctx.InteractionDisabled = true;
    }

    public readonly void Dispose() => _ctx.InteractionDisabled = _saved;
}

public readonly struct WidgetState
{
    public readonly bool Hovered;
    public readonly bool Held;
    public readonly bool Clicked;
    public readonly bool Focused;
    public readonly bool DoubleClicked;
    public readonly float HoverT;
    public readonly float PressT;

    public readonly bool Activated;

    public WidgetState(bool hovered, bool held, bool clicked, bool focused,
        bool doubleClicked = false, float hoverT = 0f, float pressT = 0f, bool activated = false)
    {
        Hovered = hovered;
        Held = held;
        Clicked = clicked;
        Focused = focused;
        DoubleClicked = doubleClicked;
        HoverT = hoverT;
        PressT = pressT;
        Activated = activated;
    }
}

public static class Interaction
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Mix(int id, int part) => WidgetId.Mix(id, part);

    public static int Combine(int parent, ReadOnlySpan<char> local)
        => WidgetId.Mix(parent, WidgetId.Hash(local));

    public static int Combine(int parent, string local)
        => WidgetId.Mix(parent, WidgetId.Hash(local));

    public static int Combine(int parent, int local)
        => WidgetId.Mix(parent, local);

    public static bool HitTest(UiContext ctx, in Rect r) => HitTest(ctx, r, menuExempt: false);

    public static bool HitTest(UiContext ctx, in Rect r, bool menuExempt)
    {
        if (ctx.MeasureOnly) return false;
        // 菜单开着时它是模态的：底下的控件不接收悬停和点击，关菜单的那一下也不穿透
        if (!menuExempt && ctx.Menu.OpenKey != 0) return false;
        if (ctx.InputBlocked) return false;
        if (ctx.InputOccluded) return false;
        if (ctx.ClipDepth > 0 && !ctx.ClipStack[ctx.ClipDepth - 1].Contains(ctx.Input.MouseX, ctx.Input.MouseY))
            return false;
        // 内容在玻璃条下时，那一截不该接收点击
        if (ctx.HitClip is { } hit && !hit.Contains(ctx.Input.MouseX, ctx.Input.MouseY))
            return false;
        return ctx.ToScreen(r).Contains(ctx.Input.MouseX, ctx.Input.MouseY);
    }

    private static bool HitTestScreen(UiContext ctx, in Rect screenRect, bool menuExempt)
    {
        if (!menuExempt && ctx.Menu.OpenKey != 0) return false;
        if (ctx.InputBlocked) return false;
        if (ctx.InputOccluded) return false;
        if (ctx.ClipDepth > 0 && !ctx.ClipStack[ctx.ClipDepth - 1].Contains(ctx.Input.MouseX, ctx.Input.MouseY))
            return false;
        if (ctx.HitClip is { } hit && !hit.Contains(ctx.Input.MouseX, ctx.Input.MouseY))
            return false;
        return screenRect.Contains(ctx.Input.MouseX, ctx.Input.MouseY);
    }

    /// <summary>只出悬停动画值，不参与点击、焦点和捕获；滚动中自动不认悬停</summary>
    public static WidgetState Hover(UiContext ctx, int id, in Rect r, bool hoverSuppressed = false)
    {
        if (ctx.MeasureOnly || ctx.InteractionDisabled) return default;
        if (ctx.IdCollisionChecks) ctx.TrackInteractionId(id);
        bool hovered = !ctx.InputOccluded && HitTest(ctx, r, menuExempt: false);
        bool hoverVisual = hovered && !hoverSuppressed && !ctx.ScrollActive;
        ctx.Anim.Advance(ctx, id, hoverVisual, false, (float)(ctx.Now - ctx.PrevNow), ctx.Theme.Motion,
            out float hoverT, out _);
        return new WidgetState(hoverVisual, false, false, false, false, hoverT, 0f, false);
    }

    public static WidgetState Update(UiContext ctx, int id, in Rect r, bool focusable = false,
        int priorityOver = 0, bool tabStop = true, bool hoverSuppressed = false, bool menuExempt = false)
    {
        // 否则同一帧 hover/press/click 会被推进两次
        if (ctx.MeasureOnly || ctx.InteractionDisabled) return default;
        int over = priorityOver != 0 ? priorityOver : ctx.PriorityOverId;
        var screenRect = ctx.ToScreen(r);

        // 标题栏里的普通控件也算交互区，Windows 覆盖标题栏据此把 HTCAPTION 让出来
        ctx.Chrome.AddInteractiveRegion(screenRect);

        if (UiProbe.Enabled) ctx.Probe.Hit(id, in r);
        if (ctx.IdCollisionChecks) ctx.TrackInteractionId(id);

        var input = ctx.Input;
        bool layerBlocked = ctx.InputOccluded;
        bool hovered = !layerBlocked && HitTestScreen(ctx, screenRect, menuExempt);

        if (input.LeftPressed) ctx.KeyboardNavActive = false;

        if (hovered)
        {
            if (ctx.ActiveId == 0 || ctx.ActiveId == id || over == ctx.ActiveId)
            {
                ctx.HotId = id;
                ctx.HotIdTouched = true;
            }
        }
        else if (ctx.HotId == id) ctx.HotId = 0;

        bool held = ctx.ActiveId == id;

        bool canCapture = ctx.ActiveId == 0
                          || (over != 0 && ctx.ActiveId == over);
        if (hovered && input.LeftPressed && canCapture && !ctx.ClicksBlocked && !layerBlocked)
        {
            ctx.ActiveId = id;
            held = true;
            if (focusable) ctx.FocusedId = id;
        }

        // 没有控件认领捕获时，下一帧开头要清掉残留 ActiveId
        if (held) ctx.ActiveIdTouched = true;

        bool clicked = false;
        bool doubleClicked = false;

        // 释放必须清掉捕获，否则遮罩期间没送出点击的按下会变成残留 ActiveId
        if (input.LeftReleased && ctx.ActiveId == id && !ctx.ClicksBlocked)
        {
            clicked = hovered;
            ctx.ActiveId = 0;
            held = false;

            if (clicked)
            {
                const double interval = 0.4;
                if (ctx.LastClickId == id && ctx.Now - ctx.LastClickAt <= interval)
                {
                    doubleClicked = true;
                    ctx.LastClickAt = 0;
                }
                else
                {
                    ctx.LastClickId = id;
                    ctx.LastClickAt = ctx.Now;
                }
            }
        }

        if (focusable && tabStop) RegisterFocusOrder(ctx, id);

        // 滚动中的内容不认悬停：滑过指针底下的行不该变成悬停行
        bool hoverVisual = hovered && !hoverSuppressed && !ctx.ScrollActive;
        ctx.Anim.Advance(ctx, id, hoverVisual, held, (float)(ctx.Now - ctx.PrevNow), ctx.Theme.Motion,
            out float hoverT, out float pressT);

        bool focused = ctx.FocusedId == id;
        bool activated = focusable && focused && !ctx.ClicksBlocked && !layerBlocked
            && (input.EnterPressed || input.SpacePressed);

        return new WidgetState(hoverVisual, held, clicked, focused, doubleClicked, hoverT, pressT, activated);
    }

    public static void RegisterFocusOrder(UiContext ctx, int id)
    {
        int[] ids = ctx.FocusHashIds;
        int[] gens = ctx.FocusHashGens;
        int gen = ctx.FocusGen;
        int mask = ids.Length - 1;
        int slot = (int)((uint)id * 2654435761u) & mask;
        for (int probe = 0; probe < ids.Length; probe++)
        {
            int at = (slot + probe) & mask;
            if (gens[at] != gen) break;
            if (ids[at] == id) return;
        }

        var order = ctx.FocusOrder;
        if (ctx.FocusOrderCount >= order.Length)
        {
            int newLength = order.Length * 2;
            Array.Resize(ref ctx.FocusOrder, newLength);
            Array.Resize(ref ctx.FocusOrderLayers, newLength);
            ctx.Diagnostics.FocusOrderGrowths++;
            order = ctx.FocusOrder;
        }
        if (ctx.FocusOrderCount * 2 >= ids.Length)
        {
            GrowFocusHash(ctx);
            ids = ctx.FocusHashIds;
            gens = ctx.FocusHashGens;
            mask = ids.Length - 1;
            slot = (int)((uint)id * 2654435761u) & mask;
            for (int probe = 0; probe < ids.Length; probe++)
            {
                int at = (slot + probe) & mask;
                if (gens[at] != gen) { slot = at; break; }
            }
        }
        else
        {
            slot = -1;
        }

        if (slot < 0)
        {
            slot = (int)((uint)id * 2654435761u) & mask;
            while (gens[slot] == gen) slot = (slot + 1) & mask;
        }
        ids[slot] = id;
        gens[slot] = gen;
        ctx.FocusOrderLayers[ctx.FocusOrderCount] = ctx.FocusLayer;
        order[ctx.FocusOrderCount++] = id;
        if (ctx.FocusLayer > ctx.FocusMaxLayer) ctx.FocusMaxLayer = ctx.FocusLayer;
    }

    private static void GrowFocusHash(UiContext ctx)
    {
        int size = ctx.FocusHashIds.Length * 2;
        var ids = new int[size];
        var gens = new int[size];
        int gen = ctx.FocusGen;
        int mask = size - 1;
        var order = ctx.FocusOrder;
        for (int i = 0; i < ctx.FocusOrderCount; i++)
        {
            int id = order[i];
            int slot = (int)((uint)id * 2654435761u) & mask;
            while (gens[slot] == gen) slot = (slot + 1) & mask;
            ids[slot] = id;
            gens[slot] = gen;
        }
        ctx.FocusHashIds = ids;
        ctx.FocusHashGens = gens;
    }

    // Tab 是帧首事件，控件还没注册，顺序只能取上一帧
    public static void HandleTabNavigation(UiContext ctx, bool reverse)
    {
        int count = ctx.FocusOrderPreviousCount;
        // 菜单开着时键盘归菜单
        if (ctx.Menu.OpenKey != 0) return;
        if (!ctx.Input.TabPressed || count == 0) return;

        int layer = ctx.FocusOrderPreviousMaxLayer;
        if (ctx.TopModalLayer > 0 && layer < ctx.TopModalLayer) return;
        int cur = -1;
        for (int i = 0; i < count; i++)
        {
            if (ctx.FocusOrderLayers[i] != layer) continue;
            if (ctx.FocusOrder[i] == ctx.FocusedId) { cur = i; break; }
        }

        int next = -1;
        if (cur >= 0)
        {
            for (int n = 1; n <= count; n++)
            {
                int idx = ((cur + (reverse ? -n : n)) % count + count) % count;
                if (ctx.FocusOrderLayers[idx] == layer) { next = idx; break; }
            }
        }
        else if (reverse)
        {
            for (int i = count - 1; i >= 0; i--)
                if (ctx.FocusOrderLayers[i] == layer) { next = i; break; }
        }
        else
        {
            for (int i = 0; i < count; i++)
                if (ctx.FocusOrderLayers[i] == layer) { next = i; break; }
        }

        if (next < 0) return;

        ctx.FocusedId = ctx.FocusOrder[next];
        ctx.CaretPos = 0;
        ctx.SelectionStart = 0;
        ctx.KeyboardNavActive = true;
    }

    public static void ClearFocusIfClickedOutside(UiContext ctx)
    {
        if (ctx.Input.LeftPressed)
        {
            ctx.KeyboardNavActive = false;
            if (ctx.HotId == 0) ctx.FocusedId = 0;
        }
    }

    public static void SetCursor(UiContext ctx, CursorShape shape) => ctx.Platform?.SetCursor(shape);

    public static WidgetState Widget(UiContext ctx, string id, in Rect r, bool focusable = true)
        => Update(ctx, ctx.ScopedHash(id), r, focusable);

    public static BoxStyle LerpBox(in BoxStyle a, in BoxStyle b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;

        Gradient? gradient = null;
        if (a.Gradient.HasValue || b.Gradient.HasValue)
        {
            var ga = a.Gradient ?? new Gradient(a.Fill, a.Fill, 1f, 0f);
            var gb = b.Gradient ?? new Gradient(b.Fill, b.Fill, 1f, 0f);
            gradient = Gradient.Lerp(ga, gb, t);
        }

        return new BoxStyle
        {
            Fill = Color.Lerp(a.Fill, b.Fill, t),
            Border = Color.Lerp(a.Border, b.Border, t),
            BorderWidth = a.BorderWidth + (b.BorderWidth - a.BorderWidth) * t,
            Radius = a.Radius + (b.Radius - a.Radius) * t,
            Padding = a.Padding + (b.Padding - a.Padding) * t,
            Gradient = gradient,
        };
    }

    public static BoxStyle ResolveAnimated(in Look<BoxStyle> look, VisualState state,
        float hoverT, float pressT, float selectT = 0f, float focusT = 0f)
    {
        if (state.Disabled) return look.Disabled;

        // 焦点压在选中之下，悬停和按下对选中态只做淡染；否则没定义焦点/按下样式的控件一点就丢掉选中样式
        var baseline = look.Normal;
        if (state.Focused || focusT > 0f)
            baseline = focusT > 0f ? LerpBox(look.Normal, look.Focused, focusT) : look.Focused;
        if (state.Selected && selectT <= 0f) baseline = look.Selected;
        else if (selectT > 0f) baseline = LerpBox(baseline, look.Selected, selectT);

        bool selected = state.Selected || selectT > 0.001f;
        float hoverWeight = selected ? hoverT * 0.35f : hoverT;
        float pressWeight = selected ? pressT * 0.35f : pressT;
        var hovered = LerpBox(baseline, look.Hover, hoverWeight);
        return LerpBox(hovered, look.Pressed, pressWeight);
    }

    public static Color ResolveAnimated(in Look<Color> look, VisualState state,
        float hoverT, float pressT, float selectT = 0f, float focusT = 0f)
    {
        if (state.Disabled) return look.Disabled;

        // 焦点压在选中之下，悬停和按下对选中态只做淡染；否则没定义焦点/按下样式的控件一点就丢掉选中样式
        var baseline = look.Normal;
        if (state.Focused || focusT > 0f)
            baseline = focusT > 0f ? Color.Lerp(look.Normal, look.Focused, focusT) : look.Focused;
        if (state.Selected && selectT <= 0f) baseline = look.Selected;
        else if (selectT > 0f) baseline = Color.Lerp(baseline, look.Selected, selectT);

        bool selected = state.Selected || selectT > 0.001f;
        float hoverWeight = selected ? hoverT * 0.35f : hoverT;
        float pressWeight = selected ? pressT * 0.35f : pressT;
        var hovered = Color.Lerp(baseline, look.Hover, hoverWeight);
        return Color.Lerp(hovered, look.Pressed, pressWeight);
    }

    public static TextStyle ResolveAnimated(in Look<TextStyle> look, VisualState state,
        float hoverT, float pressT, float selectT = 0f, float focusT = 0f)
    {
        if (state.Disabled) return look.Disabled;

        // 焦点压在选中之下，悬停和按下对选中态只做淡染；否则没定义焦点/按下样式的控件一点就丢掉选中样式
        var baseline = look.Normal;
        if (state.Focused || focusT > 0f)
            baseline = focusT > 0f ? BlendTextStyle(look.Normal, look.Focused, focusT) : look.Focused;
        if (state.Selected && selectT <= 0f) baseline = look.Selected;
        else if (selectT > 0f) baseline = BlendTextStyle(baseline, look.Selected, selectT);

        bool selected = state.Selected || selectT > 0.001f;
        float hoverWeight = selected ? hoverT * 0.35f : hoverT;
        float pressWeight = selected ? pressT * 0.35f : pressT;
        var hovered = BlendTextStyle(baseline, look.Hover, hoverWeight);
        return BlendTextStyle(hovered, look.Pressed, pressWeight);
    }

    // 取权重大的一侧保字号字重，只连续混颜色
    public static TextStyle BlendTextStyle(in TextStyle a, in TextStyle b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        return (t >= 0.5f ? b : a) with { Color = Color.Lerp(a.Color, b.Color, t) };
    }

    public static TextStyle LerpTextStyle(in TextStyle a, in TextStyle b, float t)
        => a with { Color = Color.Lerp(a.Color, b.Color, t) };

    public static void DrawFocusRing(UiContext ctx, ref Ui ui, in Rect r, float radius)
    {
        DrawFocusRing(ctx, ref ui, r, radius, keyboardOnly: true);
    }

    public static void DrawFocusRing(UiContext ctx, ref Ui ui, in Rect r, float radius,
        bool keyboardOnly)
    {
        bool keyboard = ctx.KeyboardNavActive;
        if (keyboardOnly && !keyboard) return;

        float w = ctx.Theme.Metrics.FocusRingWidth;
        float alpha = keyboard ? 0.82f : 0.20f;
        var color = ctx.Theme.Palette.Accent.WithAlpha(alpha);

        float gap = keyboard ? 1f : 0f;
        float spread = keyboard ? w + gap : w * 0.75f;
        var ring = new Rect(r.X - spread, r.Y - spread, r.W + spread * 2f, r.H + spread * 2f);
        ui.Box(ring, new BoxStyle
        {
            Fill = Color.Transparent,
            Border = color,
            BorderWidth = w,
            Radius = radius + spread,
            Padding = 0,
        });
    }
}
