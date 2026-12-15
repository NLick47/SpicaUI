using System;

namespace Spica.Runtime;

public enum EaseKind
{
    Linear,
    InQuad,
    OutQuad,
    InOutQuad,
    InCubic,
    OutCubic,
    InOutCubic,
    SmoothStep,
    OutBack,
    OutElastic,
}

public static class Ease
{
    public static float Apply(EaseKind kind, float t) => kind switch
    {
        EaseKind.InQuad => InQuad(t),
        EaseKind.OutQuad => OutQuad(t),
        EaseKind.InOutQuad => InOutQuad(t),
        EaseKind.InCubic => InCubic(t),
        EaseKind.OutCubic => OutCubic(t),
        EaseKind.InOutCubic => InOutCubic(t),
        EaseKind.SmoothStep => SmoothStep(t),
        EaseKind.OutBack => OutBack(t),
        EaseKind.OutElastic => OutElastic(t),
        _ => t,
    };

    public static float Linear(float t) => t;

    public static float InQuad(float t) => t * t;
    public static float OutQuad(float t) => t * (2f - t);
    public static float InOutQuad(float t) => t < 0.5f ? 2f * t * t : -1f + (4f - 2f * t) * t;

    public static float InCubic(float t) => t * t * t;
    public static float OutCubic(float t)
    {
        float f = t - 1f;
        return f * f * f + 1f;
    }
    public static float InOutCubic(float t)
        => t < 0.5f ? 4f * t * t * t : (t - 1f) * (2f * t - 2f) * (2f * t - 2f) + 1f;

    public static float OutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float f = t - 1f;
        return 1f + c3 * f * f * f + c1 * f * f;
    }

    public static float OutElastic(float t)
    {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        const float c4 = 2f * MathF.PI / 3f;
        return MathF.Pow(2f, -10f * t) * MathF.Sin((t * 10f - 0.75f) * c4) + 1f;
    }

    public static float SmoothStep(float t) => t * t * (3f - 2f * t);

    // 不吸附会一直微动，空闲休眠进不去
    public static float Exp(float current, float target, float dt, float halfLife)
    {
        if (halfLife <= 0f) return target;
        float diff = target - current;
        if (MathF.Abs(diff) < 0.001f) return target;
        float k = MathF.Pow(0.5f, dt / halfLife);
        return target - diff * k;
    }

    public static float Clamp01(float t) => t < 0f ? 0f : (t > 1f ? 1f : t);
}
