using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public enum PopoverSide
{
    Below,
    Above,
    Left,
    Right,
    Auto,
}

public enum PopoverAlign
{
    Start,
    Center,
    End,
}

public static class PopoverLayout
{
    public static Rect Place(in Rect anchor, float width, float height, in Rect viewport,
        PopoverSide side = PopoverSide.Below, PopoverAlign align = PopoverAlign.Start,
        float offset = 6f, float margin = 8f)
    {
        if (margin < 0f) margin = 0f;
        if (offset < 0f) offset = 0f;

        if (side == PopoverSide.Auto)
        {
            float below = viewport.Bottom - margin - (anchor.Bottom + offset);
            float above = anchor.Y - offset - margin - viewport.Y;
            float right = viewport.Right - margin - (anchor.Right + offset);
            float left = anchor.X - offset - margin - viewport.X;
            if (height <= below) side = PopoverSide.Below;
            else if (height <= above) side = PopoverSide.Above;
            else if (width <= right) side = PopoverSide.Right;
            else if (width <= left) side = PopoverSide.Left;
            else side = below >= above ? PopoverSide.Below : PopoverSide.Above;
        }

        float x, y;
        switch (side)
        {
            case PopoverSide.Above:
                y = anchor.Y - offset - height;
                x = CrossX(in anchor, width, align);
                break;
            case PopoverSide.Left:
                x = anchor.X - offset - width;
                y = CrossY(in anchor, height, align);
                break;
            case PopoverSide.Right:
                x = anchor.Right + offset;
                y = CrossY(in anchor, height, align);
                break;
            default:
                y = anchor.Bottom + offset;
                x = CrossX(in anchor, width, align);
                break;
        }

        float maxX = viewport.Right - margin - width;
        float maxY = viewport.Bottom - margin - height;
        x = Clamp(x, viewport.X + margin, MathF.Max(viewport.X + margin, maxX));
        y = Clamp(y, viewport.Y + margin, MathF.Max(viewport.Y + margin, maxY));
        return new Rect(x, y, width, height);
    }

    private static float CrossX(in Rect anchor, float width, PopoverAlign align) => align switch
    {
        PopoverAlign.Center => anchor.CenterX - width * 0.5f,
        PopoverAlign.End => anchor.Right - width,
        _ => anchor.X,
    };

    private static float CrossY(in Rect anchor, float height, PopoverAlign align) => align switch
    {
        PopoverAlign.Center => anchor.CenterY - height * 0.5f,
        PopoverAlign.End => anchor.Bottom - height,
        _ => anchor.Y,
    };

    private static float Clamp(float value, float min, float max)
        => value < min ? min : value > max ? max : value;
}
