using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public delegate void PopoverContent(ref Ui ui, in Rect panel);

public readonly record struct PopoverOptions
{
    public float Width { get; init; }
    public float Height { get; init; }
    public PopoverSide Side { get; init; }
    public PopoverAlign Align { get; init; }
    public float Offset { get; init; }
    public float Margin { get; init; }
    public float Radius { get; init; }
    public float Slide { get; init; }
    public BoxStyle Panel { get; init; }
    public GlassStyle? Glass { get; init; }
    public Color Scrim { get; init; }
    public bool DismissOnOutside { get; init; }
    public bool DismissOnEscape { get; init; }
    public bool ExemptAnchor { get; init; }
    public bool Modal { get; init; }
    public float EnterSeconds { get; init; }
    public float ExitSeconds { get; init; }
    public EaseKind EnterEase { get; init; }
    public EaseKind ExitEase { get; init; }

    public static PopoverOptions Default => new()
    {
        Side = PopoverSide.Auto,
        Align = PopoverAlign.Start,
        Offset = 6f,
        Margin = 8f,
        DismissOnOutside = true,
        DismissOnEscape = true,
        Modal = true,
        EnterSeconds = 0.16f,
        ExitSeconds = 0.12f,
        EnterEase = EaseKind.OutCubic,
        ExitEase = EaseKind.InCubic,
        Slide = 6f,
    };
}

public readonly record struct PopoverResult(bool Visible, float Progress, bool Dismissed);

public static class PopoverWidgets
{
    private struct State
    {
        public TransitionState Transition;
        public bool LastOpen;
        public long LastFrame;
    }

    private static readonly ConditionalWeakTable<UiContext, Dictionary<int, State>> States = new();
    private static readonly List<int> StaleKeys = new(16);

    private static Dictionary<int, State> Table(UiContext ctx)
        => States.GetValue(ctx, static _ => new Dictionary<int, State>());

    private static void Sweep(UiContext ctx, Dictionary<int, State> table)
    {
        if (table.Count == 0) return;
        var stale = StaleKeys;
        stale.Clear();
        foreach (var pair in table)
        {
            if (ctx.FrameIndex - pair.Value.LastFrame > 600) stale.Add(pair.Key);
        }
        for (int i = 0; i < stale.Count; i++) table.Remove(stale[i]);
        stale.Clear();
    }

    extension(ref Ui ui)
    {
        public PopoverResult Popover(int id, ref bool open, in Rect anchor,
            PopoverOptions options, PopoverContent content)
        {
            var ctx = ui.Context;
            var table = Table(ctx);
            if (table.Count >= 64 && ctx.FrameIndex % 300 == 0) Sweep(ctx, table);
            ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(table, id, out _);
            state.LastFrame = ctx.FrameIndex;

            if (anchor.IsEmpty)
            {
                if (open) open = false;
                state.LastOpen = false;
                state.Transition.Snap(false);
                return default;
            }

            float width = options.Width > 0f ? options.Width : 200f;
            float height = options.Height > 0f ? options.Height : 100f;
            var viewport = new Rect(0f, 0f, ctx.ViewportW, ctx.ViewportH);
            var panel = PopoverLayout.Place(anchor, width, height, viewport,
                options.Side, options.Align, options.Offset, options.Margin);

            bool wasOpen = state.LastOpen;
            bool dismissed = false;
            if (open && wasOpen)
            {
                var input = ctx.Input;
                if (options.DismissOnEscape && input.EscapePressed)
                {
                    open = false;
                    dismissed = true;
                }
                else if (options.DismissOnOutside && input.LeftPressed
                         && !panel.Contains(input.MouseX, input.MouseY)
                         && (!options.ExemptAnchor || !anchor.Contains(input.MouseX, input.MouseY)))
                {
                    open = false;
                    dismissed = true;
                }
            }

            var tr = ui.Transition(ref state.Transition, open,
                options.EnterSeconds, options.ExitSeconds, options.EnterEase, options.ExitEase);
            state.LastOpen = open;
            if (!tr.Visible) return new PopoverResult(false, tr.Value, dismissed);

            panel.Y += (1f - tr.Value) * options.Slide;

            int layer = ctx.InputLayer + 1;
            if (options.Modal)
                ctx.AddOccluder(viewport, layer, modal: true);
            else
                ctx.AddOccluder(panel, layer);

            if (options.Scrim.A > 0 && tr.Value > 0f)
                ui.Fill(viewport, options.Scrim.MultiplyAlpha(tr.Value));

            float radius;
            if (options.Radius > 0f) radius = options.Radius;
            else if (options.Glass is { } gs && gs.Radius > 0f) radius = gs.Radius;
            else if (options.Panel.Radius > 0f) radius = options.Panel.Radius;
            else radius = 14f;

            if (options.Glass is { } glass)
            {
                ui.Glass(panel, glass with { Radius = radius });
            }
            else
            {
                var style = options.Panel;
                if (style.Fill.A == 0 && style.Border.A == 0 && style.BorderWidth == 0f)
                    style = ctx.Styles.Modal().Body.Normal;
                ui.Surface(panel, style with { Radius = radius }, SurfaceLevel.Overlay);
            }

            using var noHit = ui.NoInteraction(!tr.Open);
            bool savedBlocked = ctx.InputBlocked;
            bool savedClicks = ctx.ClicksBlocked;
            int savedInputLayer = ctx.InputLayer;
            int savedFocusLayer = ctx.FocusLayer;
            ctx.InputBlocked = false;
            ctx.ClicksBlocked = false;
            ctx.InputLayer = layer;
            ctx.FocusLayer = savedFocusLayer + 1;
            content(ref ui, in panel);
            ctx.FocusLayer = savedFocusLayer;
            ctx.InputLayer = savedInputLayer;
            ctx.ClicksBlocked = savedClicks;
            ctx.InputBlocked = savedBlocked;

            return new PopoverResult(true, tr.Value, dismissed);
        }
    }
}
