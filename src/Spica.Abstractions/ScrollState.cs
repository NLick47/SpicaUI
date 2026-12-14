using System;

namespace Spica.Abstractions;

public struct ScrollState
{
    public float Velocity;

    public float Y;

    public float? Goal;

    public double InputAt;

    public double SteppedAt;

    public void ScrollBy(float delta)
    {
        Goal = (Goal ?? Y) + delta;
        Velocity = 0f;
    }

    public void Follow(float delta)
    {
        Y += delta;
        Goal = null;
        Velocity = 0f;
    }

    public void Fling(float velocity)
    {
        Velocity = velocity;
        Goal = null;
    }

    public void JumpTo(float y, float max)
    {
        Y = Math.Clamp(y, 0f, max);
        Goal = null;
        Velocity = 0f;
    }

    public void Reset()
    {
        Y = 0f;
        Goal = null;
        Velocity = 0f;
    }

    public void EnsureVisible(float top, float height, float viewport, float max)
    {
        float y = Goal ?? Y;
        if (top < y) y = top;
        else if (top + height > y + viewport) y = top + height - viewport;
        Goal = Math.Clamp(y, 0f, max);
        Velocity = 0f;
    }

    public bool Step(in Motion motion, float dt, float max, double now)
    {
        if (Velocity != 0f)
        {
            // 隔太久没推进时惯性早停，别等回来时自己滚
            if (SteppedAt > 0 && now - SteppedAt > 0.25) Velocity = 0f;
            else
            {
                Y += Velocity * dt;
                Velocity *= MathF.Pow(0.5f, dt / MathF.Max(1e-4f, (float)motion.ScrollFlingHalfLife));
                // 一帧走不到半像素就停
                if (MathF.Abs(Velocity) < 30f) Velocity = 0f;
            }
        }
        SteppedAt = now;

        if (Y <= 0f) { Y = 0f; Velocity = 0f; }
        else if (Y >= max) { Y = max; Velocity = 0f; }

        if (Goal is not { } goal) return Velocity != 0f;

        goal = Math.Clamp(goal, 0f, max);
        Goal = goal;
        float d = goal - Y;
        // 首帧就动，最后几像素定速收尾
        float half = MathF.Max(1e-4f, (float)motion.ScrollHalfLife);
        float move = d * (1f - MathF.Pow(0.5f, dt / half));
        float tail = (float)motion.ScrollTailSpeed * dt;
        if (MathF.Abs(move) < tail) move = MathF.Sign(d) * MathF.Min(MathF.Abs(d), tail);
        Y += move;

        if (MathF.Abs(goal - Y) < 0.5f)
        {
            Y = goal;
            Goal = null;
            return false;
        }
        return true;
    }
}
