namespace Spica.Abstractions;

public readonly struct NineSlice
{
    public readonly AtlasRect Source;
    public readonly int Left, Top, Right, Bottom;

    public readonly float Scale;

    public readonly float Corner;

    public NineSlice(in AtlasRect source, int left, int top, int right, int bottom, float scale = 1f, float corner = 0f)
    {
        Source = source;
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
        Scale = scale <= 0f ? 1f : scale;
        Corner = corner;
    }

    public NineSlice WithCorner(float corner) => new(Source, Left, Top, Right, Bottom, Scale, corner);

    public bool IsValid => Source.IsValid;
}

public readonly struct TextureHandle
{
    public readonly nint Value;

    public TextureHandle(nint value) => Value = value;

    public bool IsNull => Value == 0;
    public static readonly TextureHandle Null = default;
}
