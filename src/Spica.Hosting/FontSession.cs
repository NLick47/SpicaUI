using System;
using Spica.Abstractions;
using Spica.Render;
using Spica.Text;

namespace Spica.Hosting;

// 字体配方拿到的只读输入：DPI、相位表、字体路径、启动文案、图集。
// 配方只决定「烘哪些字、哪些字号」，Dispose/回收/接到 UiContext 都由主机做。
public readonly struct FontRecipeContext
{
    public FontRecipeContext(float dpi, int phaseCount, string fontPath, string? boldFontPath,
        string text, string coreText, Atlas atlas)
    {
        Dpi = dpi;
        PhaseCount = phaseCount;
        FontPath = fontPath;
        BoldFontPath = boldFontPath;
        Text = text;
        CoreText = coreText;
        Atlas = atlas;
    }

    public float Dpi { get; }

    public int PhaseCount { get; }

    public string FontPath { get; }

    public string? BoldFontPath { get; }

    /// <summary>All non-ASCII characters baked at startup for body sizes.</summary>
    public string Text { get; }

    /// <summary>Subset of <see cref="Text"/> baked at every size; equal to <see cref="Text"/> when no tiering is used.</summary>
    public string CoreText { get; }

    public Atlas Atlas { get; }

    public bool Retina => Dpi > 1.01f;
}

// 一次字体重建的产物。主机负责整套生命周期：
// 重建前 Rewind 图集、重建后 MarkStartup 并接到 UiContext，按需字形满了整体回滚。
public sealed class FontSession : IDisposable
{
    public FontSession(FontBaker primary, FontBakery? bakery, FontBakery? bold, FontSet fonts)
    {
        Primary = primary;
        Bakery = bakery;
        Bold = bold;
        Fonts = fonts;
    }

    public FontBaker Primary { get; }

    // 多字号烘焙表；只用单字号的应用可以不给。
    public FontBakery? Bakery { get; }

    public FontBakery? Bold { get; }

    public FontSet Fonts { get; }

    public int CreatedTables => Fonts.CreatedTables;

    public long GlyphsBaked
        => Primary.GlyphsBaked + (Bakery?.GlyphsBaked ?? 0) + (Bold?.GlyphsBaked ?? 0);

    public void Dispose()
    {
        Primary.Dispose();
        Bakery?.Dispose();
        Bold?.Dispose();
    }

    // 启动烘的字形到此为止：之后按需烘的都能整体回收。
    internal void MarkStartup()
    {
        Primary.MarkStartup();
        Bakery?.MarkStartup();
        Bold?.MarkStartup();
    }

    internal void RewindOnDemand()
    {
        Primary.RewindOnDemand();
        Bakery?.RewindOnDemand();
        Bold?.RewindOnDemand();
    }

    internal int EvictOnDemand(int max)
    {
        int total = Primary.EvictDemand(max);
        if (Bakery is not null) total += Bakery.EvictDemand(Math.Max(0, max - total));
        if (Bold is not null) total += Bold.EvictDemand(Math.Max(0, max - total));
        return total;
    }
}
