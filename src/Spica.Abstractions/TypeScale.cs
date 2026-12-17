using System;

namespace Spica.Abstractions;

public sealed class TypeScale
{
    public static readonly TypeScale Default = new(14f, new float[] { 11f, 12f, 13f, 14f, 16f, 18f, 22f, 28f });

    private readonly float[] _sizes;

    public TypeScale(float baseSize, float[] sizes)
    {
        if (sizes is null || sizes.Length == 0)
            throw new ArgumentException("Type scale needs at least one size.", nameof(sizes));

        BaseSize = baseSize > 0f ? baseSize : sizes[0];

        var sorted = new float[sizes.Length];
        Array.Copy(sizes, sorted, sizes.Length);
        Array.Sort(sorted);

        int unique = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            if (i > 0 && MathF.Abs(sorted[i] - sorted[unique - 1]) < 0.01f) continue;
            sorted[unique++] = sorted[i];
        }
        _sizes = new float[unique];
        Array.Copy(sorted, _sizes, unique);
    }

    public float BaseSize { get; }

    public ReadOnlySpan<float> Sizes => _sizes;

    public int Count => _sizes.Length;

    public float Smallest => _sizes[0];

    public float Largest => _sizes[_sizes.Length - 1];

    public float SizeAt(int index)
    {
        if (index < 0) index = 0;
        if (index >= _sizes.Length) index = _sizes.Length - 1;
        return _sizes[index];
    }

    public int BaseIndex
    {
        get
        {
            int best = 0;
            float bestDiff = MathF.Abs(_sizes[0] - BaseSize);
            for (int i = 1; i < _sizes.Length; i++)
            {
                float d = MathF.Abs(_sizes[i] - BaseSize);
                if (d >= bestDiff) continue;
                bestDiff = d;
                best = i;
            }
            return best;
        }
    }

    public float ScaleFor(float logicalSize) => logicalSize / BaseSize;

    public float SnapLogical(float logicalSize)
    {
        float best = _sizes[0];
        float bestDiff = MathF.Abs(logicalSize - best);
        for (int i = 1; i < _sizes.Length; i++)
        {
            float d = MathF.Abs(logicalSize - _sizes[i]);
            if (d >= bestDiff) continue;
            bestDiff = d;
            best = _sizes[i];
        }
        return best;
    }

    // 梯度外的 Scale 会重烘整个字符集
    public float SnapScale(float scale)
    {
        if (scale <= 0f) return 1f;
        return ScaleFor(SnapLogical(scale * BaseSize));
    }

    public TypeScale Scaled(float scale)
    {
        if (scale <= 0f || MathF.Abs(scale - 1f) < 0.0001f) return this;
        var sizes = new float[_sizes.Length];
        for (int i = 0; i < _sizes.Length; i++) sizes[i] = _sizes[i] * scale;
        return new TypeScale(BaseSize * scale, sizes);
    }

    // 物理字号取整：125%/150% 等分数缩放下，分数像素的 em 会让字形发虚
    public static float SnapPhysical(float size)
        => size <= 0f ? size : MathF.Floor(size + 0.5f);

    public float[] PhysicalSizes(float dpiScale)
    {
        float s = dpiScale <= 0f ? 1f : dpiScale;
        var result = new float[_sizes.Length];
        for (int i = 0; i < _sizes.Length; i++) result[i] = SnapPhysical(_sizes[i] * s);
        return result;
    }
}
