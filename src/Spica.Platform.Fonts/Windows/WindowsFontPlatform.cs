using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Spica.Platform.Fonts;

internal sealed class WindowsFontPlatform : FontPlatform
{
    private readonly string _fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

    private string Font(string name)
        => string.IsNullOrEmpty(_fonts) ? "" : Path.Combine(_fonts, name);

    public override string[] PrimaryCandidates()
    {
        if (string.IsNullOrEmpty(_fonts)) return [];
        return
        [
            Font("msyh.ttc"),
            Font("msyhbd.ttc"),
            Font("simhei.ttf"),
            Font("simsun.ttc"),
            Font("segoeui.ttf"),
            Font("arial.ttf"),
        ];
    }

    public override string[] BoldCandidates()
    {
        if (string.IsNullOrEmpty(_fonts)) return [];
        return [Font("msyhbd.ttc"), Font("arialbd.ttf")];
    }

    public override string[] FallbackCandidates()
    {
        if (string.IsNullOrEmpty(_fonts)) return [];
        return
        [
            Font("msyh.ttc"),
            Font("simhei.ttf"),
            Font("segoeui.ttf"),
            Font("arial.ttf"),
            Font("simsun.ttc"),
            Font("simsunb.ttf"),
            Font("SimsunExtG.ttf"),
            Font("seguisym.ttf"),
            Font("seguiemj.ttf"),
            // 主字体和中文回退都不含韩文（Hangul），缺了会在歌词里画成空心方框
            Font("malgun.ttf"),
            Font("malgunbd.ttf"),
            Font("gulim.ttc"),
            Font("batang.ttc"),
            // 日文假名与日文字形
            Font("YuGothR.ttc"),
            Font("YuGothM.ttc"),
            Font("meiryo.ttc"),
            Font("msgothic.ttc"),
            // 其他常见文字：天城文等印度文字、泰文、阿拉伯/希伯来文
            Font("Nirmala.ttc"),
            Font("LeelawUI.ttf"),
            Font("tahoma.ttf"),
        ];
    }

    public override string[] SearchRoots()
    {
        if (string.IsNullOrEmpty(_fonts)) return [];
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) return [_fonts];
        return [_fonts, Path.Combine(local, "Microsoft", "Windows", "Fonts")];
    }

    public override string[] MonospaceCandidates()
        => string.IsNullOrEmpty(_fonts) ? [] : [Font("consola.ttf")];

    public override string[] LanguageCandidates(string languageTag)
    {
        if (string.IsNullOrEmpty(_fonts)) return [];
        if (languageTag.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return [Font("YuGothR.ttc"), Font("YuGothM.ttc"), Font("meiryo.ttc")];
        if (languageTag.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
            return [Font("malgun.ttf")];
        if (languageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return [Font("msyh.ttc")];
        return [];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern unsafe int GetUserDefaultLocaleName(char* localeName, int cchLocaleName);

    protected override unsafe string? GetUserLanguageTag()
    {
        const int LocaleNameMaxLength = 85;
        char* buffer = stackalloc char[LocaleNameMaxLength];
        int length = GetUserDefaultLocaleName(buffer, LocaleNameMaxLength);
        if (length > 1) return new string(buffer, 0, length - 1);
        return base.GetUserLanguageTag();
    }
}
