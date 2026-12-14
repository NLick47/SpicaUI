using System;
using System.IO;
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
                return FirstExisting(MonospaceCandidates()) ?? FontLocator.Resolve();

            default:
                return ResolveLanguagePreferred(request.LanguageTag) ?? FontLocator.Resolve();
        }
    }

    public int ResolveFallbacks(in FontRequest request, Span<string> output)
    {
        var all = FontLocator.ResolveAll();
        int count = 0;
        for (int i = 1; i < all.Length && count < output.Length; i++)
            output[count++] = all[i];
        return count;
    }

    private static string[] MonospaceCandidates()
    {
        if (OperatingSystem.IsMacOS())
            return ["/System/Library/Fonts/Menlo.ttc"];
        if (OperatingSystem.IsWindows())
            return [@"C:\Windows\Fonts\consola.ttf"];
        return ["/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf"];
    }

    private static string? ResolveLanguagePreferred(string? languageTag)
    {
        if (string.IsNullOrEmpty(languageTag) || !OperatingSystem.IsMacOS()) return null;

        if (languageTag.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return FirstExisting(["/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc"]);
        if (languageTag.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
            return FirstExisting(["/System/Library/Fonts/AppleSDGothicNeo.ttc"]);
        if (languageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return FirstExisting(["/System/Library/Fonts/PingFang.ttc"]);
        return null;
    }

    private static string? FirstExisting(string[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
            if (File.Exists(candidates[i])) return candidates[i];
        return null;
    }
}
