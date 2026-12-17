using System;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;

namespace Spica.Demo;

internal sealed class GalleryApp : IHostedApp
{
    private const int WindowWidth = 1120;
    private const int WindowHeight = 720;

    private readonly bool _headless = Environment.GetEnvironmentVariable("SPICA_HEADLESS") is not null;
    private readonly ColorScheme? _schemeOverride;
    private readonly GalleryView _view;

    public GalleryApp()
    {
        _schemeOverride = ParseEnum<ColorScheme>("SPICA_DEMO_SCHEME");
        _view = new GalleryView(_schemeOverride);
    }

    public string Title => "控件演示";

    public int Width => WindowWidth;

    public int Height => WindowHeight;

    public string GlyphText => SpicaGlyphs.All;

    public string GlyphCore => SpicaGlyphs.Core;

    public Theme DarkTheme => _view.DarkTheme;

    public Theme LightTheme => _view.LightTheme;

    // 界面里可以切外观
    public ColorScheme? ForcedScheme => _view.SchemeOverride;

    // 离屏关动画，截图才可复现
    public bool AnimationsEnabled =>
        !_headless || Environment.GetEnvironmentVariable("SPICA_DEMO_ANIM") is not null;

    public bool ContentReady => true;

    public void Setup(HostServices services) => _ = services;

    // 字体配方：按像素密度重建时烘哪些字号、哪些字符集；Dispose 与图集回收由主机负责
    public FontSession BuildFonts(in FontRecipeContext recipe)
        => recipe.BuildDefault(GalleryTheme.Type);

    public void Update(in HostFrame frame)
    {
    }

    public void Draw(ref Ui ui) => _view.Draw(ref ui);

    private static T? ParseEnum<T>(string variable) where T : struct, Enum
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return value is not null && Enum.TryParse(value, ignoreCase: true, out T parsed) ? parsed : null;
    }
}
