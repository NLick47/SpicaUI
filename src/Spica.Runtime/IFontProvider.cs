using System;

namespace Spica.Runtime;

public enum FontRole
{
    Body = 0,
    Bold = 1,
    Monospace = 2,
}

public readonly record struct FontRequest(FontRole Role, string? LanguageTag = null);

public interface IFontProvider
{
    string? Resolve(in FontRequest request);

    int ResolveFallbacks(in FontRequest request, Span<string> output);
}
