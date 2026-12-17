using System;

namespace Spica.Abstractions;

public enum IconShapeKind : byte
{
    Segment,
    Arc,
    Circle,
    Box,
    Triangle,
    Heart,
    Star,
}

public struct IconShape
{
    public IconShapeKind Kind;
    public float Stroke;
    public float A, B, C, D, E, F, G;
}

public static class IconGeometry
{
    public const float Grid = 24f;
    public const int MaxShapes = 16;
    public const float Stroke = 2f;

    public static int Build(IconId id, Span<IconShape> shapes)
    {
        int n = 0;
        switch (id)
        {
            case IconId.Search:
                Ring(shapes, ref n, 10.5f, 10.5f, 6.5f);
                Line(shapes, ref n, 15.3f, 15.3f, 20.5f, 20.5f);
                break;

            case IconId.Settings:
                for (int i = 0; i < 3; i++)
                {
                    float ky = 7f + i * 5f;
                    Line(shapes, ref n, 4f, ky, 20f, ky);
                    Dot(shapes, ref n, i == 0 ? 9f : i == 1 ? 14.5f : 10.5f, ky, 2.3f);
                }
                break;

            case IconId.Sidebar:
                Frame(shapes, ref n, 3f, 4f, 18f, 16f, 3f);
                Line(shapes, ref n, 9f, 4f, 9f, 20f);
                break;

            case IconId.Play:
                Tri(shapes, ref n, 8f, 4.8f, 8f, 19.2f, 19.4f, 12f, 1.1f);
                break;

            case IconId.Pause:
                Solid(shapes, ref n, 6.4f, 4.5f, 4.2f, 15f, 1.2f);
                Solid(shapes, ref n, 13.4f, 4.5f, 4.2f, 15f, 1.2f);
                break;

            case IconId.Previous:
                Tri(shapes, ref n, 18.5f, 5f, 18.5f, 19f, 7.6f, 12f, 1f);
                Solid(shapes, ref n, 4.4f, 5f, 2.6f, 14f, 1.2f);
                break;

            case IconId.Next:
                Tri(shapes, ref n, 5.5f, 5f, 5.5f, 19f, 16.4f, 12f, 1f);
                Solid(shapes, ref n, 17f, 5f, 2.6f, 14f, 1.2f);
                break;

            case IconId.Like:
            case IconId.Heart:
                Heart(shapes, ref n, 12f, 20.6f, 15f, Stroke);
                break;

            case IconId.LikeFilled:
                Heart(shapes, ref n, 12f, 20.6f, 15f, 0f);
                break;

            case IconId.Lyrics:
                // 歌词栏：窗口右侧分出一条侧栏，栏里两行歌词短线（和桌面歌词的显示器图标成对）
                Frame(shapes, ref n, 2.5f, 4f, 19f, 16f, 3f);
                Line(shapes, ref n, 12.2f, 4f, 12.2f, 20f);
                Line(shapes, ref n, 15f, 9f, 18.8f, 9f);
                Line(shapes, ref n, 15f, 15f, 17.4f, 15f);
                break;

            case IconId.Mic:
                Frame(shapes, ref n, 9.5f, 3f, 5f, 10.5f, 2.5f);
                Arc(shapes, ref n, 12f, 11f, 5.5f, 0f, 180f);
                Line(shapes, ref n, 12f, 16.5f, 12f, 20f);
                Line(shapes, ref n, 8.5f, 20f, 15.5f, 20f);
                break;

            case IconId.More:
                Dot(shapes, ref n, 12f, 5.5f, 1.7f);
                Dot(shapes, ref n, 12f, 12f, 1.7f);
                Dot(shapes, ref n, 12f, 18.5f, 1.7f);
                break;

            case IconId.Add:
                Line(shapes, ref n, 12f, 5f, 12f, 19f);
                Line(shapes, ref n, 5f, 12f, 19f, 12f);
                break;

            case IconId.Close:
                Line(shapes, ref n, 6f, 6f, 18f, 18f);
                Line(shapes, ref n, 18f, 6f, 6f, 18f);
                break;

            case IconId.Minimize:
                Line(shapes, ref n, 5f, 12f, 19f, 12f);
                break;

            case IconId.Maximize:
                Frame(shapes, ref n, 5f, 5f, 14f, 14f, 2f);
                break;

            case IconId.Restore:
                // 还原：两个错位叠放的窗口方框，后面的只画露出的部分，避免线穿过前框内部。
                Line(shapes, ref n, 8.5f, 4.5f, 19.5f, 4.5f);
                Line(shapes, ref n, 19.5f, 4.5f, 19.5f, 15.5f);
                Line(shapes, ref n, 16f, 15.5f, 19.5f, 15.5f);
                Line(shapes, ref n, 8.5f, 4.5f, 8.5f, 8f);
                Frame(shapes, ref n, 4.5f, 8.5f, 11f, 11f, 2f);
                break;

            case IconId.Fullscreen:
            case IconId.Expand:
                Corners(shapes, ref n, 4f, 4f, 20f, 20f, 5f);
                break;

            case IconId.Queue:
                Line(shapes, ref n, 4f, 7f, 14f, 7f);
                Line(shapes, ref n, 4f, 12f, 14f, 12f);
                Line(shapes, ref n, 4f, 17f, 14f, 17f);
                Tri(shapes, ref n, 17f, 6.2f, 17f, 17.8f, 22.2f, 12f, 0.9f);
                break;

            case IconId.QueueAdd:
                Ring(shapes, ref n, 12f, 12f, 9f);
                Line(shapes, ref n, 12f, 7.5f, 12f, 16.5f);
                Line(shapes, ref n, 7.5f, 12f, 16.5f, 12f);
                break;

            case IconId.Repeat:
            case IconId.RepeatOne:
                Line(shapes, ref n, 8.25f, 7.5f, 18.75f, 7.5f);
                Arc(shapes, ref n, 8.25f, 10.5f, 3f, 180f, 90f);
                Line(shapes, ref n, 5.25f, 10.5f, 5.25f, 11.25f);
                Line(shapes, ref n, 15.75f, 4.5f, 18.75f, 7.5f);
                Line(shapes, ref n, 18.75f, 7.5f, 15.75f, 10.5f);
                Line(shapes, ref n, 15.75f, 16.5f, 5.25f, 16.5f);
                Arc(shapes, ref n, 15.75f, 13.5f, 3f, 0f, 90f);
                Line(shapes, ref n, 18.75f, 12.75f, 18.75f, 13.5f);
                Line(shapes, ref n, 8.25f, 19.5f, 5.25f, 16.5f);
                Line(shapes, ref n, 5.25f, 16.5f, 8.25f, 13.5f);
                if (id == IconId.RepeatOne)
                {
                    Line(shapes, ref n, 12f, 9.9f, 12f, 14.1f);
                    Line(shapes, ref n, 10.85f, 10.85f, 12f, 9.9f);
                }
                break;

            case IconId.Shuffle:
                Line(shapes, ref n, 5.25f, 8.25f, 9f, 8.25f);
                Line(shapes, ref n, 9f, 8.25f, 15f, 15.75f);
                Line(shapes, ref n, 15f, 15.75f, 18.75f, 15.75f);
                Line(shapes, ref n, 5.25f, 15.75f, 9f, 15.75f);
                Line(shapes, ref n, 9f, 15.75f, 15f, 8.25f);
                Line(shapes, ref n, 15f, 8.25f, 18.75f, 8.25f);
                Line(shapes, ref n, 16.125f, 5.625f, 18.75f, 8.25f);
                Line(shapes, ref n, 18.75f, 8.25f, 16.125f, 10.875f);
                Line(shapes, ref n, 16.125f, 13.125f, 18.75f, 15.75f);
                Line(shapes, ref n, 18.75f, 15.75f, 16.125f, 18.375f);
                break;

            case IconId.Volume:
                Speaker(shapes, ref n);
                Arc(shapes, ref n, 10.6f, 12f, 3.9f, -45f, 90f);
                Arc(shapes, ref n, 10.6f, 12f, 7.2f, -45f, 90f);
                break;

            case IconId.VolumeOff:
                Speaker(shapes, ref n);
                Line(shapes, ref n, 14f, 9.5f, 20f, 15.5f);
                Line(shapes, ref n, 20f, 9.5f, 14f, 15.5f);
                break;

            case IconId.Music:
                Dot(shapes, ref n, 7.6f, 17.4f, 3.3f);
                Line(shapes, ref n, 10.8f, 17.4f, 10.8f, 5f);
                Line(shapes, ref n, 10.8f, 5f, 18f, 8.2f);
                Line(shapes, ref n, 18f, 8.2f, 18f, 12.4f);
                break;

            case IconId.Home:
                Line(shapes, ref n, 3f, 11f, 12f, 3.2f);
                Line(shapes, ref n, 12f, 3.2f, 21f, 11f);
                Line(shapes, ref n, 5f, 9.2f, 5f, 20f);
                Line(shapes, ref n, 5f, 20f, 19f, 20f);
                Line(shapes, ref n, 19f, 20f, 19f, 9.2f);
                Line(shapes, ref n, 9.7f, 20f, 9.7f, 14.2f);
                Line(shapes, ref n, 9.7f, 14.2f, 14.3f, 14.2f);
                Line(shapes, ref n, 14.3f, 14.2f, 14.3f, 20f);
                break;

            case IconId.History:
                Arc(shapes, ref n, 12f, 12f, 8.5f, 180f, -317f);
                Line(shapes, ref n, 5.8f, 6.2f, 3.5f, 8.5f);
                Line(shapes, ref n, 3.5f, 3.5f, 3.5f, 8.5f);
                Line(shapes, ref n, 3.5f, 8.5f, 8.5f, 8.5f);
                Line(shapes, ref n, 12f, 7.5f, 12f, 12f);
                Line(shapes, ref n, 12f, 12f, 15.3f, 14.2f);
                break;

            case IconId.Folder:
                Line(shapes, ref n, 3f, 19.5f, 3f, 6.5f);
                Line(shapes, ref n, 3f, 6.5f, 9f, 6.5f);
                Line(shapes, ref n, 9f, 6.5f, 11f, 9.5f);
                Line(shapes, ref n, 11f, 9.5f, 21f, 9.5f);
                Line(shapes, ref n, 21f, 9.5f, 21f, 19.5f);
                Line(shapes, ref n, 21f, 19.5f, 3f, 19.5f);
                break;

            case IconId.Compass:
                Ring(shapes, ref n, 12f, 12f, 9f);
                Tri(shapes, ref n, 16.4f, 7.6f, 14.2f, 14.2f, 9.8f, 9.8f);
                Tri(shapes, ref n, 9.8f, 9.8f, 14.2f, 14.2f, 7.6f, 16.4f);
                break;

            case IconId.Cloud:
                Dot(shapes, ref n, 8.5f, 14f, 4.2f);
                Dot(shapes, ref n, 12.5f, 10.5f, 5.4f);
                Dot(shapes, ref n, 16.8f, 14.2f, 3.8f);
                Solid(shapes, ref n, 8.5f, 14f, 8.3f, 4.2f, 0f);
                break;

            case IconId.Radio:
                // 收音机：圆角机身 + 斜天线 + 旋钮和喇叭格栅
                Frame(shapes, ref n, 3f, 8.5f, 18f, 11.5f, 3f);
                Line(shapes, ref n, 7f, 8.5f, 14f, 3.5f);
                Dot(shapes, ref n, 7.2f, 14.2f, 1.6f);
                Line(shapes, ref n, 11.3f, 12.2f, 17.8f, 12.2f);
                Line(shapes, ref n, 11.3f, 15.6f, 15.8f, 15.6f);
                break;

            case IconId.Playlist:
                // 歌单：三行长短递减的列表 + 右下角音符（比单一音符更有歌单语义）
                Line(shapes, ref n, 3.5f, 7f, 12.5f, 7f);
                Line(shapes, ref n, 3.5f, 12f, 11f, 12f);
                Line(shapes, ref n, 3.5f, 17f, 9.5f, 17f);
                Dot(shapes, ref n, 15.6f, 17.4f, 2.3f);
                Line(shapes, ref n, 17.9f, 17.4f, 17.9f, 6.2f);
                Line(shapes, ref n, 17.9f, 6.2f, 21f, 7.8f);
                Line(shapes, ref n, 21f, 7.8f, 21f, 10.2f);
                break;

            case IconId.Sun:
                Ring(shapes, ref n, 12f, 12f, 4f);
                Line(shapes, ref n, 12f, 2.8f, 12f, 5.6f);
                Line(shapes, ref n, 12f, 18.4f, 12f, 21.2f);
                Line(shapes, ref n, 2.8f, 12f, 5.6f, 12f);
                Line(shapes, ref n, 18.4f, 12f, 21.2f, 12f);
                Line(shapes, ref n, 6.9f, 6.9f, 5.2f, 5.2f);
                Line(shapes, ref n, 17.1f, 6.9f, 18.8f, 5.2f);
                Line(shapes, ref n, 6.9f, 17.1f, 5.2f, 18.8f);
                Line(shapes, ref n, 17.1f, 17.1f, 18.8f, 18.8f);
                break;

            case IconId.Moon:
                Arc(shapes, ref n, 12f, 12f, 8.5f, 14.83f, 246.07f);
                Arc(shapes, ref n, 16.2f, 8.2f, 7.2f, 219.64f, -163.55f);
                break;

            case IconId.ChevronDown:
                Line(shapes, ref n, 6f, 9.5f, 12f, 15.5f);
                Line(shapes, ref n, 12f, 15.5f, 18f, 9.5f);
                break;

            case IconId.ChevronRight:
                Line(shapes, ref n, 9.5f, 6f, 15.5f, 12f);
                Line(shapes, ref n, 15.5f, 12f, 9.5f, 18f);
                break;

            case IconId.ChevronLeft:
                Line(shapes, ref n, 14.5f, 6f, 8.5f, 12f);
                Line(shapes, ref n, 8.5f, 12f, 14.5f, 18f);
                break;

            case IconId.ChevronUp:
                Line(shapes, ref n, 6f, 14.5f, 12f, 8.5f);
                Line(shapes, ref n, 12f, 8.5f, 18f, 14.5f);
                break;

            case IconId.PlayCircle:
                Ring(shapes, ref n, 12f, 12f, 9f);
                Tri(shapes, ref n, 9.8f, 7.2f, 9.8f, 16.8f, 16.6f, 12f, 0.8f);
                break;

            case IconId.Grid:
                for (int gx = 0; gx < 2; gx++)
                    for (int gy = 0; gy < 2; gy++)
                        Frame(shapes, ref n, 4f + gx * 8.5f, 4f + gy * 8.5f, 7f, 7f, 1.8f);
                break;

            case IconId.List:
                for (int i = 0; i < 3; i++)
                {
                    float ly = 7f + i * 5f;
                    Dot(shapes, ref n, 5f, ly, 1.5f);
                    Line(shapes, ref n, 9.5f, ly, 19f, ly);
                }
                break;

            case IconId.Star:
                shapes[n++] = new IconShape { Kind = IconShapeKind.Star, A = 12f, B = 12.8f, C = 9.8f, D = 0.42f };
                break;

            case IconId.Download:
                Line(shapes, ref n, 12f, 4f, 12f, 15f);
                Line(shapes, ref n, 7f, 10.5f, 12f, 15.5f);
                Line(shapes, ref n, 17f, 10.5f, 12f, 15.5f);
                Line(shapes, ref n, 5f, 19.5f, 19f, 19.5f);
                break;

            case IconId.Share:
                Dot(shapes, ref n, 18f, 6f, 2.6f);
                Dot(shapes, ref n, 6f, 12f, 2.6f);
                Dot(shapes, ref n, 18f, 18f, 2.6f);
                Line(shapes, ref n, 8.3f, 10.7f, 15.7f, 7.3f);
                Line(shapes, ref n, 8.3f, 13.3f, 15.7f, 16.7f);
                break;

            case IconId.Bell:
                Line(shapes, ref n, 6f, 17f, 6f, 11.5f);
                Line(shapes, ref n, 18f, 17f, 18f, 11.5f);
                Line(shapes, ref n, 6f, 17f, 18f, 17f);
                Arc(shapes, ref n, 12f, 11.5f, 6f, 180f, 180f);
                Line(shapes, ref n, 12f, 4f, 12f, 5.5f);
                Line(shapes, ref n, 9.5f, 19.5f, 14.5f, 19.5f);
                break;

            case IconId.Cast:
                Frame(shapes, ref n, 2.5f, 4f, 19f, 16f, 2.5f);
                Dot(shapes, ref n, 6f, 17f, 1.8f);
                Arc(shapes, ref n, 6f, 17f, 4.6f, 270f, 90f);
                Arc(shapes, ref n, 6f, 17f, 8.6f, 270f, 90f);
                break;

            case IconId.Device:
                Frame(shapes, ref n, 5f, 3f, 14f, 18f, 2.5f);
                Solid(shapes, ref n, 10f, 17.4f, 4f, 1.3f, 0.6f);
                break;

            case IconId.Disc:
                Ring(shapes, ref n, 12f, 12f, 9f);
                Ring(shapes, ref n, 12f, 12f, 3.2f);
                break;

            case IconId.Sparkle:
                Tri(shapes, ref n, 12f, 2.5f, 13.6f, 12f, 10.4f, 12f);
                Tri(shapes, ref n, 12f, 21.5f, 13.6f, 12f, 10.4f, 12f);
                Tri(shapes, ref n, 2.5f, 12f, 12f, 10.4f, 12f, 13.6f);
                Tri(shapes, ref n, 21.5f, 12f, 12f, 10.4f, 12f, 13.6f);
                break;

            case IconId.Waveform:
                Solid(shapes, ref n, 4f, 10f, 2f, 4f, 1f);
                Solid(shapes, ref n, 8f, 6f, 2f, 12f, 1f);
                Solid(shapes, ref n, 12f, 3f, 2f, 18f, 1f);
                Solid(shapes, ref n, 16f, 8f, 2f, 8f, 1f);
                Solid(shapes, ref n, 20f, 11f, 2f, 2f, 1f);
                break;

            case IconId.DockRight:
                Frame(shapes, ref n, 3f, 4.5f, 18f, 15f, 2.5f);
                Solid(shapes, ref n, 13.6f, 7.3f, 5.6f, 9.4f, 1f);
                break;

            case IconId.DockBottom:
                Frame(shapes, ref n, 3f, 4.5f, 18f, 15f, 2.5f);
                Solid(shapes, ref n, 6.6f, 12.6f, 10.8f, 4.1f, 1f);
                break;

            case IconId.User:
                Ring(shapes, ref n, 12f, 8.5f, 3.8f);
                Arc(shapes, ref n, 12f, 20.5f, 7.5f, 180f, 180f);
                break;

            case IconId.Check:
                Line(shapes, ref n, 5f, 12.5f, 10f, 17.5f);
                Line(shapes, ref n, 10f, 17.5f, 19f, 7f);
                break;

            case IconId.Trash:
                Line(shapes, ref n, 4f, 6.5f, 20f, 6.5f);
                Line(shapes, ref n, 9f, 6.5f, 9f, 4.2f);
                Line(shapes, ref n, 9f, 4.2f, 15f, 4.2f);
                Line(shapes, ref n, 15f, 4.2f, 15f, 6.5f);
                Line(shapes, ref n, 6f, 6.5f, 7f, 20f);
                Line(shapes, ref n, 18f, 6.5f, 17f, 20f);
                Line(shapes, ref n, 7f, 20f, 17f, 20f);
                Line(shapes, ref n, 10f, 10.5f, 10f, 16.5f);
                Line(shapes, ref n, 14f, 10.5f, 14f, 16.5f);
                break;

            // 输入框里的一根文字光标
            case IconId.Text:
                Frame(shapes, ref n, 3.5f, 4.5f, 17f, 15f, 3f);
                Line(shapes, ref n, 9.5f, 8.5f, 14.5f, 8.5f);
                Line(shapes, ref n, 12f, 8.5f, 12f, 15.5f);
                Line(shapes, ref n, 9.5f, 15.5f, 14.5f, 15.5f);
                break;

            case IconId.Layers:
                Line(shapes, ref n, 12f, 3.5f, 20.5f, 8f);
                Line(shapes, ref n, 20.5f, 8f, 12f, 12.5f);
                Line(shapes, ref n, 12f, 12.5f, 3.5f, 8f);
                Line(shapes, ref n, 3.5f, 8f, 12f, 3.5f);
                Line(shapes, ref n, 3.5f, 12f, 12f, 16.5f);
                Line(shapes, ref n, 12f, 16.5f, 20.5f, 12f);
                Line(shapes, ref n, 3.5f, 16f, 12f, 20.5f);
                Line(shapes, ref n, 12f, 20.5f, 20.5f, 16f);
                break;

            case IconId.Lock:
                Frame(shapes, ref n, 5.5f, 10.5f, 13f, 9.5f, 2.2f);
                Arc(shapes, ref n, 12f, 10.5f, 4f, 180f, 180f);
                break;

            case IconId.DesktopLyrics:
                // 桌面歌词：一块显示器里两行居中的歌词，和右侧歌词栏的窗口图标区分开
                Frame(shapes, ref n, 2.5f, 4f, 19f, 13f, 2.8f);
                Line(shapes, ref n, 12f, 17f, 12f, 20.5f);
                Line(shapes, ref n, 8f, 20.5f, 16f, 20.5f);
                Line(shapes, ref n, 7f, 8.8f, 17f, 8.8f);
                Line(shapes, ref n, 9f, 12.2f, 15f, 12.2f);
                break;

            default:
                Dot(shapes, ref n, 12f, 12f, 4f);
                break;
        }
        return n;
    }

    // 描边取中心线距离减半个线宽，圆头圆角自然成立
    public static float Distance(in IconShape s, float x, float y)
    {
        float d = s.Kind switch
        {
            IconShapeKind.Segment => SegmentDistance(x, y, s.A, s.B, s.C, s.D),
            IconShapeKind.Arc => ArcDistance(x, y, s.A, s.B, s.C, s.D, s.E),
            IconShapeKind.Circle => MathF.Sqrt(Sq(x - s.A) + Sq(y - s.B)) - s.C,
            IconShapeKind.Box => BoxDistance(x, y, s.A, s.B, s.C, s.D, s.E),
            IconShapeKind.Triangle => TriangleDistance(x, y, s.A, s.B, s.C, s.D, s.E, s.F) - s.G,
            IconShapeKind.Heart => HeartDistance(x, y, s.A, s.B, s.C),
            IconShapeKind.Star => StarDistance(x, y, s.A, s.B, s.C, s.D),
            _ => 1e9f,
        };
        return s.Stroke > 0f ? MathF.Abs(d) - s.Stroke * 0.5f : d;
    }

    // alpha 长度必须是 pixels*pixels
    public static void Rasterize(IconId id, int pixels, Span<byte> alpha)
    {
        Span<IconShape> shapes = stackalloc IconShape[MaxShapes];
        int count = Build(id, shapes);
        float unit = Grid / pixels;

        for (int y = 0; y < pixels; y++)
        {
            float gy = (y + 0.5f) * unit;
            for (int x = 0; x < pixels; x++)
            {
                float gx = (x + 0.5f) * unit;
                float d = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    float di = Distance(shapes[i], gx, gy);
                    if (di < d) d = di;
                }
                alpha[y * pixels + x] = (byte)(Math.Clamp(0.5f - d / unit, 0f, 1f) * 255f + 0.5f);
            }
        }
    }

    private static float Sq(float v) => v * v;

    private static void Line(Span<IconShape> s, ref int n, float x0, float y0, float x1, float y1)
        => s[n++] = new IconShape { Kind = IconShapeKind.Segment, Stroke = Stroke, A = x0, B = y0, C = x1, D = y1 };

    private static void Arc(Span<IconShape> s, ref int n, float cx, float cy, float r, float startDeg, float sweepDeg)
        => s[n++] = new IconShape
        {
            Kind = IconShapeKind.Arc, Stroke = Stroke, A = cx, B = cy, C = r,
            D = startDeg * (MathF.PI / 180f), E = sweepDeg * (MathF.PI / 180f),
        };

    private static void Dot(Span<IconShape> s, ref int n, float cx, float cy, float r)
        => s[n++] = new IconShape { Kind = IconShapeKind.Circle, A = cx, B = cy, C = r };

    private static void Ring(Span<IconShape> s, ref int n, float cx, float cy, float r)
        => s[n++] = new IconShape { Kind = IconShapeKind.Circle, Stroke = Stroke, A = cx, B = cy, C = r };

    private static void Solid(Span<IconShape> s, ref int n, float x, float y, float w, float h, float radius)
        => s[n++] = new IconShape { Kind = IconShapeKind.Box, A = x, B = y, C = w, D = h, E = radius };

    private static void Frame(Span<IconShape> s, ref int n, float x, float y, float w, float h, float radius)
        => s[n++] = new IconShape { Kind = IconShapeKind.Box, Stroke = Stroke, A = x, B = y, C = w, D = h, E = radius };

    private static void Heart(Span<IconShape> s, ref int n, float cx, float tipY, float scale, float stroke)
        => s[n++] = new IconShape { Kind = IconShapeKind.Heart, Stroke = stroke, A = cx, B = tipY, C = scale };

    private static void Tri(Span<IconShape> s, ref int n, float ax, float ay, float bx, float by, float cx, float cy, float round = 0f)
    {
        if (round > 0f)
        {
            // 顶点内收再整体外扩，外轮廓不变
            float a = MathF.Sqrt(Sq(bx - cx) + Sq(by - cy));
            float b = MathF.Sqrt(Sq(cx - ax) + Sq(cy - ay));
            float c = MathF.Sqrt(Sq(ax - bx) + Sq(ay - by));
            float per = a + b + c;
            float ix = (a * ax + b * bx + c * cx) / per, iy = (a * ay + b * by + c * cy) / per;
            float inradius = MathF.Abs((bx - ax) * (cy - ay) - (by - ay) * (cx - ax)) / per;
            float k = 1f - round / inradius;
            ax = ix + (ax - ix) * k; ay = iy + (ay - iy) * k;
            bx = ix + (bx - ix) * k; by = iy + (by - iy) * k;
            cx = ix + (cx - ix) * k; cy = iy + (cy - iy) * k;
        }
        s[n++] = new IconShape { Kind = IconShapeKind.Triangle, A = ax, B = ay, C = bx, D = by, E = cx, F = cy, G = round };
    }

    private static void Corners(Span<IconShape> s, ref int n, float x0, float y0, float x1, float y1, float len)
    {
        Line(s, ref n, x0, y0 + len, x0, y0);
        Line(s, ref n, x0, y0, x0 + len, y0);
        Line(s, ref n, x1, y0 + len, x1, y0);
        Line(s, ref n, x1, y0, x1 - len, y0);
        Line(s, ref n, x0, y1 - len, x0, y1);
        Line(s, ref n, x0, y1, x0 + len, y1);
        Line(s, ref n, x1, y1 - len, x1, y1);
        Line(s, ref n, x1, y1, x1 - len, y1);
    }

    private static void Speaker(Span<IconShape> s, ref int n)
    {
        Solid(s, ref n, 3f, 9.4f, 3.4f, 5.2f, 0.9f);
        Tri(s, ref n, 6f, 9.6f, 10.6f, 5.6f, 10.6f, 18.4f);
        Tri(s, ref n, 6f, 9.6f, 6f, 14.4f, 10.6f, 18.4f);
    }

    private static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float vx = px - ax, vy = py - ay;
        float t = Math.Clamp((vx * dx + vy * dy) / (dx * dx + dy * dy), 0f, 1f);
        return MathF.Sqrt(Sq(vx - dx * t) + Sq(vy - dy * t));
    }

    private static float ArcDistance(float px, float py, float cx, float cy, float r, float start, float sweep)
    {
        float x = px - cx, y = py - cy;
        float rel = MathF.Atan2(y, x) - start;
        bool inside;
        if (sweep >= 0f)
        {
            rel -= MathF.Floor(rel / MathF.Tau) * MathF.Tau;
            inside = rel <= sweep || sweep >= MathF.Tau;
        }
        else
        {
            rel -= MathF.Ceiling(rel / MathF.Tau) * MathF.Tau;
            inside = rel >= sweep || sweep <= -MathF.Tau;
        }
        if (inside) return MathF.Abs(MathF.Sqrt(x * x + y * y) - r);

        float a1 = start + sweep;
        float d0 = Sq(x - r * MathF.Cos(start)) + Sq(y - r * MathF.Sin(start));
        float d1 = Sq(x - r * MathF.Cos(a1)) + Sq(y - r * MathF.Sin(a1));
        return MathF.Sqrt(MathF.Min(d0, d1));
    }

    private static float BoxDistance(float px, float py, float x, float y, float w, float h, float radius)
    {
        float qx = MathF.Abs(px - (x + w * 0.5f)) - (w * 0.5f - radius);
        float qy = MathF.Abs(py - (y + h * 0.5f)) - (h * 0.5f - radius);
        float ox = MathF.Max(qx, 0f), oy = MathF.Max(qy, 0f);
        return MathF.Min(MathF.Max(qx, qy), 0f) + MathF.Sqrt(ox * ox + oy * oy) - radius;
    }

    private static float TriangleDistance(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float e0x = bx - ax, e0y = by - ay;
        float e1x = cx - bx, e1y = cy - by;
        float e2x = ax - cx, e2y = ay - cy;
        float v0x = px - ax, v0y = py - ay;
        float v1x = px - bx, v1y = py - by;
        float v2x = px - cx, v2y = py - cy;

        float t0 = Math.Clamp((v0x * e0x + v0y * e0y) / (e0x * e0x + e0y * e0y), 0f, 1f);
        float t1 = Math.Clamp((v1x * e1x + v1y * e1y) / (e1x * e1x + e1y * e1y), 0f, 1f);
        float t2 = Math.Clamp((v2x * e2x + v2y * e2y) / (e2x * e2x + e2y * e2y), 0f, 1f);
        float q0x = v0x - e0x * t0, q0y = v0y - e0y * t0;
        float q1x = v1x - e1x * t1, q1y = v1y - e1y * t1;
        float q2x = v2x - e2x * t2, q2y = v2y - e2y * t2;

        float s = MathF.Sign(e0x * e2y - e0y * e2x);
        float d = MathF.Min(q0x * q0x + q0y * q0y, MathF.Min(q1x * q1x + q1y * q1y, q2x * q2x + q2y * q2y));
        float w = MathF.Min(s * (v0x * e0y - v0y * e0x),
            MathF.Min(s * (v1x * e1y - v1y * e1x), s * (v2x * e2y - v2y * e2x)));
        return -MathF.Sqrt(d) * MathF.Sign(w);
    }

    // 心形精确距离场，尖端在原点，y 向上
    private static float HeartDistance(float px, float py, float cx, float tipY, float scale)
    {
        float x = MathF.Abs((px - cx) / scale);
        float y = (tipY - py) / scale;
        if (y + x > 1f)
        {
            float dx = x - 0.25f, dy = y - 0.75f;
            return (MathF.Sqrt(dx * dx + dy * dy) - 0.35355338f) * scale;
        }

        float m = MathF.Max(x + y, 0f) * 0.5f;
        float d1 = x * x + (y - 1f) * (y - 1f);
        float d2 = (x - m) * (x - m) + (y - m) * (y - m);
        return MathF.Sqrt(MathF.Min(d1, d2)) * (x > y ? scale : -scale);
    }

    // 五角星精确距离场，一个角朝上
    private static float StarDistance(float px, float py, float cx, float cy, float r, float rf)
    {
        const float k1x = 0.809016994375f, k1y = -0.587785252292f;
        float x = MathF.Abs(px - cx), y = -(py - cy);
        float a = MathF.Max(x * k1x + y * k1y, 0f);
        x -= 2f * a * k1x; y -= 2f * a * k1y;
        float b = MathF.Max(-x * k1x + y * k1y, 0f);
        x += 2f * b * k1x; y -= 2f * b * k1y;
        x = MathF.Abs(x);
        y -= r;

        float bax = rf * -k1y, bay = rf * k1x - 1f;
        float h = Math.Clamp((x * bax + y * bay) / (bax * bax + bay * bay), 0f, r);
        float ex = x - bax * h, ey = y - bay * h;
        return MathF.Sqrt(ex * ex + ey * ey) * MathF.Sign(y * bax - x * bay);
    }
}
