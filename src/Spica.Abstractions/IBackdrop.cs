namespace Spica.Abstractions;

public interface IBackdrop
{
    bool TryGet(in Rect rect, out AtlasRect src, out Rect area);

    void Request(in Rect rect);
}
