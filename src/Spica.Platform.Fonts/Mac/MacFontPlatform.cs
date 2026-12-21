using System;
using System.IO;

namespace Spica.Platform.Fonts;

internal sealed class MacFontPlatform : FontPlatform
{
    public override string[] PrimaryCandidates() =>
    [
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/System/Library/Fonts/Hiragino Sans GB.ttc",
        "/System/Library/Fonts/STHeiti Light.ttc",
        "/System/Library/Fonts/Supplemental/Songti.ttc",
        "/System/Library/Fonts/Helvetica.ttc",
        "/System/Library/Fonts/Supplemental/Arial.ttf",
    ];

    public override string[] BoldCandidates() =>
    [
        "/System/Library/Fonts/STHeiti Medium.ttc",
        "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/System/Library/Fonts/HelveticaBold.ttc",
    ];

    public override string[] FallbackCandidates() =>
    [
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/System/Library/Fonts/Hiragino Sans GB.ttc",
        // 扩展 A/B 只在黑体里全，别的系统字体连 𠮷 都没有
        "/System/Library/Fonts/STHeiti Light.ttc",
        "/System/Library/Fonts/Supplemental/Songti.ttc",
        "/System/Library/Fonts/Supplemental/Arial.ttf",
        "/System/Library/Fonts/AppleSDGothicNeo.ttc",
        "/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc",
    ];

    public override string[] SearchRoots()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return
        [
            "/System/Library/Fonts",
            "/Library/Fonts",
            Path.Combine(home, "Library", "Fonts"),
        ];
    }

    public override string[] MonospaceCandidates() => ["/System/Library/Fonts/Menlo.ttc"];

    public override string[] LanguageCandidates(string languageTag)
    {
        if (languageTag.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return ["/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc"];
        if (languageTag.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
            return ["/System/Library/Fonts/AppleSDGothicNeo.ttc"];
        if (languageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return
            [
                "/System/Library/Fonts/Hiragino Sans GB.ttc",
                "/System/Library/Fonts/STHeiti Light.ttc",
                "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
            ];
        return [];
    }
}
