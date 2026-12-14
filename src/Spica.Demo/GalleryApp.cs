using System;
using System.IO;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;
using Spica.Text;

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

    public void Setup(HostServices services)
    {
        // Arial Bold 没有中文字形，中文标题会退回常规体
        if (OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable("SPICA_BOLD_FONT_PATH") is null)
        {
            string[] candidates =
            [
                "/System/Library/Fonts/PingFang Semibold.ttc",
                "/System/Library/Fonts/STHeiti Medium.ttc",
            ];
            foreach (string path in candidates)
            {
                if (!File.Exists(path)) continue;
                Environment.SetEnvironmentVariable("SPICA_BOLD_FONT_PATH", path);
                break;
            }
        }
    }

    // 字体配方：按像素密度重建时烘哪些字号、哪些字符集；Dispose 与图集回收由主机负责
    public FontSession BuildFonts(in FontRecipeContext recipe)
    {
        float scale = recipe.Dpi <= 0f ? 1f : recipe.Dpi;

        var baker = new FontBaker(recipe.Atlas, recipe.FontPath, 14f, 65536, recipe.PhaseCount);
        baker.BakeRange(32, 126);
        baker.BakeText(recipe.Text);
        baker.EnableOnDemand();

        var bakery = new FontBakery(recipe.Atlas, recipe.FontPath, recipe.Text, 65536, recipe.PhaseCount);
        // 小字号承担列表和正文，整套烘；22/28 只画标题，只烘高频字，别把字形区挤满
        foreach (float size in GalleryTheme.Type.Sizes)
            bakery.Bake(size * scale, size < 18f ? recipe.Text : recipe.CoreText);

        string[] chain = FontLocator.ResolveAll();
        for (int i = 1; i < chain.Length && i < 4; i++)
            bakery.BakeFallback(chain[i], 14f * scale, bakeCharset: false);

        var fonts = new FontSet(baker.Table);
        fonts.SetFactory(size => bakery.Bake(size));

        FontBakery? bold = null;
        if (recipe.BoldFontPath is { } boldPath)
        {
            bold = new FontBakery(recipe.Atlas, boldPath, recipe.Text, 65536, recipe.PhaseCount, isBold: true);
            if (bold.Bake(14f * scale, bakeCharset: false) is not null)
            {
                fonts.SetBoldFactory(size =>
                {
                    var table = bold.Bake(size, bakeCharset: false);
                    if (table is null) return null;
                    // 粗体字库常缺中日韩字形，缺字退回常规链
                    var normal = bakery.Bake(size);
                    if (normal is not null) table.AddFallback(normal);
                    return table;
                });
            }
        }

        return new FontSession(baker, bakery, bold, fonts);
    }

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
