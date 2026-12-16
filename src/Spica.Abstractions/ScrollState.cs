using System;

namespace Spica.Abstractions;

public enum ScrollAxis : byte
{
    Vertical,
    Horizontal,
    Both,
}

public struct ScrollState
{
    public float Velocity;
    public float Y;
    public float? Goal;

    public float VelocityX;
    public float X;
    public float? GoalX;

    public double InputAt;
    public double SteppedAt;

    public void ScrollBy(float delta)
    {
        Goal = (Goal ?? Y) + delta;
        Velocity = 0f;
    }

    public void ScrollByX(float delta)
    {
        GoalX = (GoalX ?? X) + delta;
        VelocityX = 0f;
    }

    public void Follow(float delta)
    {
        Y += delta;
        Goal = null;
        Velocity = 0f;
    }

    public void FollowX(float delta)
    {
        X += delta;
        GoalX = null;
        VelocityX = 0f;
    }

    public void Fling(float velocity)
    {
        Velocity = velocity;
        Goal = null;
    }

    public void FlingX(float velocity)
    {
        VelocityX = velocity;
        GoalX = null;
    }

    public void JumpTo(float y, float max)
    {
        Y = Math.Clamp(y, 0f, max);
        Goal = null;
        Velocity = 0f;
    }

    public void JumpToX(float x, float max)
    {
        X = Math.Clamp(x, 0f, max);
        GoalX = null;
        VelocityX = 0f;
    }

    public void Reset()
    {
        Y = 0f;
        Goal = null;
        Velocity = 0f;
        X = 0f;
        GoalX = null;
        VelocityX = 0f;
    }

    public void EnsureVisible(float top, float height, float viewport, float max)
    {
        float y = Goal ?? Y;
        if (top < y) y = top;
        else if (top + height > y + viewport) y = top + height - viewport;
        Goal = Math.Clamp(y, 0f, max);
        Velocity = 0f;
    }

    public void EnsureVisibleX(float left, float width, float viewport, float max)
    {
        float x = GoalX ?? X;
        if (left < x) x = left;
        else if (left + width > x + viewport) x = left + width - viewport;
        GoalX = Math.Clamp(x, 0f, max);
        VelocityX = 0f;
    }

    public bool Step(in Motion motion, float dt, float max, double now)
    {
        float gap = (float)(now - SteppedAt);
        bool stale = SteppedAt > 0 && gap > 0.25;
        StepAxis(ref Y, ref Velocity, ref Goal, motion, dt, max, stale);
        SteppedAt = now;
        return Velocity != 0f || Goal is not null;
    }

    public bool Step2D(in Motion motion, float dt, float maxX, float maxY, double now)
    {
        float gap = (float)(now - SteppedAt);
        bool stale = SteppedAt > 0 && gap > 0.25;
        StepAxis(ref X, ref VelocityX, ref GoalX, motion, dt, maxX, stale);
        StepAxis(ref Y, ref Velocity, ref Goal, motion, dt, maxY, stale);
        SteppedAt = now;
        return VelocityX != 0f || GoalX is not null || Velocity != 0f || Goal is not null;
    }

    private static bool StepAxis(ref float pos, ref float velocity, ref float? goal,
        in Motion motion, float dt, float max, bool stale)
    {
        if (velocity != 0f)
        {
            // 隔太久没推进时惯性早停，别等回来时自己滚
            if (stale) velocity = 0f;
            else
            {
                pos += velocity * dt;
                velocity *= MathF.Pow(0.5f, dt / MathF.Max(1e-4f, (float)motion.ScrollFlingHalfLife));
                // 一帧走不到半像素就停
                if (MathF.Abs(velocity) < 30f) velocity = 0f;
            }
        }

        if (pos <= 0f) { pos = 0f; velocity = 0f; }
        else if (pos >= max) { pos = max; velocity = 0f; }

        if (goal is not { } target) return velocity != 0f;

        target = Math.Clamp(target, 0f, max);
        goal = target;
        float d = target - pos;
        // 首帧就动，最后几像素定速收尾
        float half = MathF.Max(1e-4f, (float)motion.ScrollHalfLife);
        float move = d * (1f - MathF.Pow(0.5f, dt / half));
        float tail = (float)motion.ScrollTailSpeed * dt;
        if (MathF.Abs(move) < tail) move = MathF.Sign(d) * MathF.Min(MathF.Abs(d), tail);
        pos += move;

        if (MathF.Abs(target - pos) < 0.5f)
        {
            pos = target;
            goal = null;
            return false;
        }
        return true;
    }
}
