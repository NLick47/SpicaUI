namespace Spica.Abstractions;

public enum SizeClass
{
    Compact = 0,
    Regular = 1,
    Wide = 2,
}

public readonly record struct Breakpoints
{
    public readonly float CompactMax;
    public readonly float RegularMax;

    public Breakpoints() : this(1100f, 1400f)
    {
    }

    public Breakpoints(float compactMax, float regularMax)
    {
        CompactMax = compactMax > 0f ? compactMax : 1100f;
        RegularMax = regularMax > CompactMax ? regularMax : CompactMax + 100f;
    }

    public static Breakpoints Default => new();

    public SizeClass Classify(float width)
        => width < CompactMax ? SizeClass.Compact
            : width < RegularMax ? SizeClass.Regular
            : SizeClass.Wide;
}

public readonly record struct ResponsiveValue<T>(T Compact, T Regular, T Wide)
{
    public T For(SizeClass size)
        => size == SizeClass.Compact ? Compact : size == SizeClass.Wide ? Wide : Regular;
}
