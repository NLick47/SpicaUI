using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public delegate void DialogContent(ref Ui ui, in Rect panel);

public readonly record struct DialogOptions
{
    public float Width { get; init; }
    public float Height { get; init; }
    public float Radius { get; init; }
    public BoxStyle Panel { get; init; }
    public GlassStyle? Glass { get; init; }
    public Color Shadow { get; init; }
    public Color Scrim { get; init; }
    public bool DismissOnOutside { get; init; }
    public bool DismissOnEscape { get; init; }
    public float EnterSeconds { get; init; }
    public float ExitSeconds { get; init; }
    public EaseKind EnterEase { get; init; }
    public EaseKind ExitEase { get; init; }

    public static DialogOptions New => new()
    {
        Radius = 16f,
        DismissOnOutside = true,
        DismissOnEscape = true,
        EnterSeconds = 0.2f,
        ExitSeconds = 0.15f,
        EnterEase = EaseKind.OutCubic,
        ExitEase = EaseKind.InCubic,
    };
}

public readonly record struct DialogResult(bool Visible, float Progress, bool Dismissed);

public static class DialogWidgets
{
    private struct State
    {
        public TransitionState Transition;
        public bool LastOpen;
        public int SavedFocus;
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
        public DialogResult Dialog(int id, ref bool open, DialogOptions options, DialogContent content)
        {
            var ctx = ui.Context;
            var table = Table(ctx);
            if (table.Count >= 64 && ctx.FrameIndex % 300 == 0) Sweep(ctx, table);
            ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(table, id, out _);
            state.LastFrame = ctx.FrameIndex;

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
                else if (options.DismissOnOutside && input.LeftPressed)
                {
                    float testW = options.Width > 0f ? options.Width : 360f;
                    float testH = options.Height > 0f ? options.Height : 200f;
                    var test = new Rect((ctx.ViewportW - testW) * 0.5f, (ctx.ViewportH - testH) * 0.5f, testW, testH);
                    if (!test.Contains(input.MouseX, input.MouseY))
                    {
                        open = false;
                        dismissed = true;
                    }
                }
            }

            if (open && !wasOpen) state.SavedFocus = ctx.FocusedId;
            bool closingNow = !open && wasOpen;

            var tr = ui.Transition(ref state.Transition, open,
                options.EnterSeconds, options.ExitSeconds, options.EnterEase, options.ExitEase);
            state.LastOpen = open;

            if (closingNow)
            {
                ctx.FocusedId = state.SavedFocus;
                state.SavedFocus = 0;
            }

            if (!tr.Visible || (!tr.Open && tr.Value <= 0.0005f))
                return new DialogResult(tr.Visible, tr.Value, dismissed);

            float appear = Math.Clamp(tr.Value, 0f, 1f);
            float width = options.Width > 0f ? options.Width : 360f;
            float height = options.Height > 0f ? options.Height : 200f;
            var panel = new Rect((ctx.ViewportW - width) * 0.5f,
                (ctx.ViewportH - height) * 0.5f + (1f - appear) * 12f, width, height);

            int layer = ctx.InputLayer + 1;
            ctx.AddOccluder(new Rect(0f, 0f, ctx.ViewportW, ctx.ViewportH), layer, modal: true);
            var scrim = options.Scrim.A > 0 ? options.Scrim : ui.Theme.Palette.Overlay;
            if (appear > 0f) ui.Fill(new Rect(0f, 0f, ctx.ViewportW, ctx.ViewportH), scrim.MultiplyAlpha(appear));

            var glass = options.Glass;
            var panelStyle = options.Panel;
            float radius;
            if (options.Radius > 0f) radius = options.Radius;
            else if (glass is { } gs && gs.Radius > 0f) radius = gs.Radius;
            else if (panelStyle.Radius > 0f) radius = panelStyle.Radius;
            else radius = 16f;
            if (glass is { } glassStyle)
            {
                ui.Glass(panel, glassStyle with { Radius = radius });
            }
            else
            {
                if (panelStyle.Fill.A == 0 && panelStyle.Border.A == 0 && panelStyle.BorderWidth == 0f)
                    panelStyle = ui.Context.Styles.Modal().Body.Normal;
                if (options.Shadow.A > 0)
                {
                    ui.Shadow(panel, radius, options.Shadow, 16f, 4f);
                    ui.Box(panel, panelStyle with { Radius = radius });
                }
                else ui.Surface(panel, panelStyle with { Radius = radius }, SurfaceLevel.Overlay);
            }

            if (!open)
            {
                bool savedDisabled = ctx.InteractionDisabled;
                int savedInputLayer = ctx.InputLayer;
                ctx.InteractionDisabled = true;
                ctx.InputLayer = layer;
                content(ref ui, in panel);
                ctx.InputLayer = savedInputLayer;
                ctx.InteractionDisabled = savedDisabled;
            }
            else
            {
                bool savedBlocked = ctx.InputBlocked;
                bool savedClicks = ctx.ClicksBlocked;
                int savedInputLayer = ctx.InputLayer;
                ctx.InputBlocked = false;
                ctx.ClicksBlocked = false;
                ctx.InputLayer = layer;
                int savedLayer = ctx.FocusLayer;
                ctx.FocusLayer = savedLayer + 1;
                content(ref ui, in panel);
                ctx.FocusLayer = savedLayer;
                ctx.InputLayer = savedInputLayer;
                ctx.ClicksBlocked = savedClicks;
                ctx.InputBlocked = savedBlocked;
            }

            return new DialogResult(true, tr.Value, dismissed);
        }
    }
}
