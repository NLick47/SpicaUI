using System;

namespace Spica.Runtime;

public struct TransitionState
{
    internal float Value;
    internal float From;
    internal float To;
    internal double Start;
    internal double Duration;
    internal bool Open;
    internal bool Initialized;

    public void Snap(bool open)
    {
        Initialized = true;
        Open = open;
        Value = open ? 1f : 0f;
        From = Value;
        To = Value;
        Start = 0;
        Duration = 0;
    }
}

public readonly record struct TransitionResult(float Value, bool Visible, bool Animating, bool Open);

public static class Transitions
{
    extension(ref Ui ui)
    {
        public TransitionResult Transition(ref TransitionState state, bool open,
            float enterSeconds = 0.2f, float exitSeconds = 0.15f,
            EaseKind enterEase = EaseKind.OutCubic, EaseKind exitEase = EaseKind.InCubic)
        {
            var ctx = ui.Context;
            if (!state.Initialized)
            {
                state.Initialized = true;
                state.Open = open;
                state.Value = 0f;
                state.From = 0f;
                state.To = open ? 1f : 0f;
                state.Start = ctx.Now;
                state.Duration = open ? Math.Max(0f, enterSeconds) : 0f;
            }
            else if (open != state.Open)
            {
                state.Open = open;
                state.From = state.Value;
                state.To = open ? 1f : 0f;
                state.Start = ctx.Now;
                state.Duration = Math.Max(0f, open ? enterSeconds : exitSeconds);
            }

            bool animating = false;
            float value;
            if (!ctx.AnimationsEnabled || state.Duration <= 0f)
            {
                value = state.To;
            }
            else
            {
                double t = (ctx.Now - state.Start) / state.Duration;
                if (t >= 1.0)
                {
                    value = state.To;
                }
                else
                {
                    if (t < 0.0) t = 0.0;
                    float eased = Ease.Apply(state.Open ? enterEase : exitEase, (float)t);
                    value = state.From + (state.To - state.From) * eased;
                    animating = true;
                    ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
                }
            }

            state.Value = value;
            bool visible = open || value > 0.0005f;
            return new TransitionResult(value, visible, animating, open);
        }
    }
}
