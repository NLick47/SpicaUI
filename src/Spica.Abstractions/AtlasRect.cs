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
        // 取整像素边界：quad 铺满 w×h 物理像素时像素中心正好落在纹素中心。
        // 若两端各内缩半纹素，双线性过滤会在每个像素混入相邻纹素，整段文字发虚。
        U0 = x * iw;
        V0 = y * ih;
        U1 = (x + w) * iw;
        V1 = (y + h) * ih;
    }

    public bool IsValid => W > 0 && H > 0;
}
