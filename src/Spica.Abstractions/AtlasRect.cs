namespace Spica.Abstractions;

public readonly struct AtlasRect
{
    public readonly int X, Y, W, H;
    public readonly float U0, V0, U1, V1;

    public AtlasRect(int x, int y, int w, int h, int atlasWidth, int atlasHeight)
    {
        X = x;
        Y = y;
        W = w;
        H = h;
        float iw = 1f / atlasWidth;
        float ih = 1f / atlasHeight;
        U0 = (x + 0.5f) * iw;
        V0 = (y + 0.5f) * ih;
        U1 = (x + w - 0.5f) * iw;
        V1 = (y + h - 0.5f) * ih;
    }

    public bool IsValid => W > 0 && H > 0;
}
