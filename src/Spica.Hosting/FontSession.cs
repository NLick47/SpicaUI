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

    // 配方里只用逻辑字号；Dpi 换算由框架在这里做，应用不再手写 * uiScale
    public FontBaker CreateBaker(float logicalSize, int codepointCapacity = GlyphTable.UnicodeCapacity,
        bool isBold = false)
        => new(Atlas, FontPath, logicalSize, codepointCapacity, PhaseCount, isBold, Dpi);

    // 默认自动挂当前平台的系统回退链，自定义配方不需要自己拼字体
    public FontBakery CreateBakery(string fontPath, ReadOnlySpan<char> charset,
        int codepointCapacity = GlyphTable.UnicodeCapacity, bool isBold = false)
        => CreateBakeryCore(fontPath, charset, codepointCapacity, isBold,
            systemFallbacks: true, maxFallbacks: int.MaxValue);

    private readonly FontBakery CreateBakeryCore(string fontPath, ReadOnlySpan<char> charset,
        int codepointCapacity, bool isBold, bool systemFallbacks, int maxFallbacks)
    {
        var bakery = new FontBakery(Atlas, fontPath, charset, codepointCapacity, PhaseCount, isBold, Dpi);
        if (systemFallbacks) bakery.AttachSystemFallbacks(maxFallbacks);
        return bakery;
    }

    public readonly FontSession BuildDefault() => BuildDefault(TypeScale.Default);

    // 轻量配方：只烘一行底表，其余字形按需烘焙；用于提示条、歌词、菜单等小窗口
    public readonly FontSession BuildOnDemand(float baseSize = 14f, int codepointCapacity = 65536)
    {
        var baker = CreateBaker(baseSize, codepointCapacity);
        baker.EnableOnDemand();

        var bakery = CreateBakery(FontPath, Text, codepointCapacity);
        var body = bakery.Bake(baseSize, bakeCharset: false);
        var fonts = new FontSet(body ?? baker.Table);
        fonts.SetFactory(size => bakery.BakePhysical(size, bakeCharset: false));

        FontBakery? boldBakery = null;
        if (BoldFontPath is not null)
        {
            boldBakery = CreateBakery(BoldFontPath, Text, codepointCapacity, isBold: true);
            if (boldBakery.Bake(baseSize, bakeCharset: false) is not null)
            {
                fonts.SetBoldFactory(size =>
                {
                    var boldTable = boldBakery.BakePhysical(size, bakeCharset: false);
                    if (boldTable is null) return null;
                    var normal = bakery.BakePhysical(size, bakeCharset: false);
                    if (normal is not null) boldTable.AddFallback(normal);
                    return boldTable;
                });
            }
        }
        return new FontSession(baker, bakery, boldBakery, fonts);
    }


    // 标准字体配方：正文底表 + 各档预烘表 + 系统回退链 + 粗体回退。
    // 字号全部传逻辑字号；fullCharsetBelow 以下的字号烘完整 Text，其余只烘 CoreText。
    public readonly FontSession BuildDefault(TypeScale typeScale, float fullCharsetBelow = 18f, int maxFallbacks = int.MaxValue)
    {
        float baseSize = typeScale.BaseSize > 0f ? typeScale.BaseSize : 14f;

        var baker = CreateBaker(baseSize);
        baker.BakeRange(32, 126);
        baker.BakeText(Text);
        baker.EnableOnDemand();

        var bakery = CreateBakeryCore(FontPath, Text, GlyphTable.UnicodeCapacity, isBold: false,
            systemFallbacks: true, maxFallbacks: maxFallbacks);
        foreach (float size in typeScale.Sizes)
            bakery.Bake(size, size < fullCharsetBelow ? Text : CoreText);

        // 正文交给带回退链的正文表，单字号 baker 只当兜底底表
        var body = bakery.Bake(baseSize, Text) ?? baker.Table;
        var fonts = new FontSet(body);
        fonts.SetFactory(size => bakery.BakePhysical(size));

        FontBakery? boldBakery = null;
        if (BoldFontPath is not null)
        {
            // 标准配方里粗体表通过常规表回退，不再重复挂一份系统回退字体
            boldBakery = CreateBakeryCore(BoldFontPath, Text, GlyphTable.UnicodeCapacity, isBold: true,
                systemFallbacks: false, maxFallbacks: 0);
            if (boldBakery.Bake(baseSize, bakeCharset: false) is not null)
            {
                float fullCharsetBelowPhysical = bakery.PhysicalSize(fullCharsetBelow);
                fonts.SetBoldFactory(size =>
                {
                    var boldTable = boldBakery.BakePhysical(size, bakeCharset: false);
                    if (boldTable is null) return null;
                    var normal = bakery.BakePhysical(size, bakeCharset: size < fullCharsetBelowPhysical);
                    if (normal is not null) boldTable.AddFallback(normal);
                    return boldTable;
                });
            }
        }

        return new FontSession(baker, bakery, boldBakery, fonts);
    }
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

    internal bool EvictRequested
        => Primary.EvictPending || (Bakery?.EvictRequested ?? false) || (Bold?.EvictRequested ?? false);

    internal void RewindOnDemand()
    {
        Primary.RewindOnDemand();
        Bakery?.RewindOnDemand();
        Bold?.RewindOnDemand();
    }

    internal int PendingCount
        => Primary.PendingCount + (Bakery?.PendingCount ?? 0) + (Bold?.PendingCount ?? 0);

    // 各字体表共享同一块图集：平均分配回收名额，避免粗体表长期分不到回收而把新字形全卡在 Pending
    internal int EvictOnDemand(int max)
    {
        if (max <= 0) max = int.MaxValue;
        int total = 0;
        while (total < max)
        {
            int active = 0;
            if (Primary.DemandBitmapCount > 0) active++;
            if (Bakery is { DemandBitmapCount: > 0 }) active++;
            if (Bold is { DemandBitmapCount: > 0 }) active++;
            if (active == 0) break;

            int remaining = max == int.MaxValue ? int.MaxValue : max - total;
            int quota = remaining == int.MaxValue ? int.MaxValue : Math.Max(1, remaining / active);
            bool progress = false;

            if (Primary.DemandBitmapCount > 0 && total < max)
            {
                int allow = max == int.MaxValue ? int.MaxValue : Math.Min(quota, max - total);
                int n = Primary.EvictDemandSlice(allow);
                if (n > 0) { total += n; progress = true; }
            }
            if (Bakery is not null && Bakery.DemandBitmapCount > 0 && total < max)
            {
                int allow = max == int.MaxValue ? int.MaxValue : Math.Min(quota, max - total);
                int n = Bakery.EvictDemandSlice(allow);
                if (n > 0) { total += n; progress = true; }
            }
            if (Bold is not null && Bold.DemandBitmapCount > 0 && total < max)
            {
                int allow = max == int.MaxValue ? int.MaxValue : Math.Min(quota, max - total);
                int n = Bold.EvictDemandSlice(allow);
                if (n > 0) { total += n; progress = true; }
            }
            if (!progress) break;
        }
        Primary.ReleasePending();
        Primary.ClearEvictRequest();
        Bakery?.ReleasePending();
        Bakery?.ClearEvictRequest();
        Bold?.ReleasePending();
        Bold?.ClearEvictRequest();
        return total;
    }
}
