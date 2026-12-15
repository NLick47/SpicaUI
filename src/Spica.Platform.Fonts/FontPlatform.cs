using System;

namespace Spica.Platform.Fonts;

// 各操作系统的字体目录、候选字体和界面语言集中在这里，Spica.Text 不再自己判断操作系统
internal abstract class FontPlatform
{
    public abstract string[] PrimaryCandidates();

    public abstract string[] BoldCandidates();

    public abstract string[] FallbackCandidates();

    public abstract string[] SearchRoots();

    public abstract string[] MonospaceCandidates();

    public virtual string[] LanguageCandidates(string languageTag) => [];

    public string? UserLanguageTag()
    {
        string? overrideTag = Environment.GetEnvironmentVariable("SPICA_FONT_LANG");
        if (!string.IsNullOrWhiteSpace(overrideTag)) return overrideTag;
        return GetUserLanguageTag();
    }

    protected virtual string? GetUserLanguageTag()
        => Environment.GetEnvironmentVariable("LC_ALL")
            ?? Environment.GetEnvironmentVariable("LC_MESSAGES")
            ?? Environment.GetEnvironmentVariable("LANG");
}

internal static class PlatformFonts
{
    private static readonly FontPlatform Current =
        OperatingSystem.IsWindows() ? new WindowsFontPlatform()
        : OperatingSystem.IsMacOS() ? new MacFontPlatform()
        : new LinuxFontPlatform();

    public static string[] PrimaryCandidates() => Current.PrimaryCandidates();

    public static string[] BoldCandidates() => Current.BoldCandidates();

    public static string[] FallbackCandidates() => Current.FallbackCandidates();

    public static string[] SearchRoots() => Current.SearchRoots();

    public static string[] MonospaceCandidates() => Current.MonospaceCandidates();

    public static string[] LanguageCandidates(string? languageTag)
        => string.IsNullOrEmpty(languageTag) ? [] : Current.LanguageCandidates(languageTag);

    public static string? UserLanguageTag() => Current.UserLanguageTag();
}
