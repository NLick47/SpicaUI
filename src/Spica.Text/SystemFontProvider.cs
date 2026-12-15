using System;
using System.IO;
using Spica.Platform.Fonts;
using Spica.Runtime;

namespace Spica.Text;

public sealed class SystemFontProvider : IFontProvider
{
    public static SystemFontProvider Default { get; } = new();

    public string? Resolve(in FontRequest request)
    {
        switch (request.Role)
        {
            case FontRole.Bold:
                return FontLocator.ResolveBold();

            case FontRole.Monospace:
                return FirstExisting(PlatformFonts.MonospaceCandidates()) ?? FontLocator.Resolve();

            default:
                return ResolveLanguagePreferred(request.LanguageTag) ?? FontLocator.Resolve();
        }
    }

    public int ResolveFallbacks(in FontRequest request, Span<string> output)
    {
        _ = request;
        var all = FontLocator.ResolveAll();
        int count = 0;
        for (int i = 1; i < all.Length && count < output.Length; i++)
            output[count++] = all[i];
        return count;
    }

    private static string? ResolveLanguagePreferred(string? languageTag)
    {
        if (string.IsNullOrEmpty(languageTag)) return null;
        return FirstExisting(PlatformFonts.LanguageCandidates(languageTag));
    }

    private static string? FirstExisting(string[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
            if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i])) return candidates[i];
        return null;
    }
}
