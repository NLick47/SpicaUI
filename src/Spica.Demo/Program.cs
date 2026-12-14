using Spica.Hosting;

namespace Spica.Demo;

internal static class Program
{
    // 最小尺寸是演示应用的决定，框架不设默认值
    private static readonly HostOptions Options = new()
    {
        OverlayChrome = false,   // 用系统标题栏：这次演示的是控件
        MinWindowWidth = 720,
        MinWindowHeight = 560,
    };

    private static void Main() => AppHost.Run(new GalleryApp(), Options);
}
