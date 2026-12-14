using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public readonly record struct TextShapeRequest(float Scale, float LetterSpacing, bool Bold);

public readonly struct ShapedGlyph
{
    public readonly int SourceIndex;
    public readonly int Codepoint;
    public readonly float Advance;
    public readonly float OffsetX;
    public readonly float OffsetY;

    public ShapedGlyph(int sourceIndex, int codepoint, float advance, float offsetX = 0f, float offsetY = 0f)
    {
        SourceIndex = sourceIndex;
        Codepoint = codepoint;
        Advance = advance;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }
}

public interface ITextShaper
{
    float Measure(ReadOnlySpan<char> text, in TextShapeRequest request);

    int Shape(ReadOnlySpan<char> text, in TextShapeRequest request, Span<ShapedGlyph> output);
}

public sealed class CodePointShaper : ITextShaper
{
    private readonly UiContext _ctx;

    public CodePointShaper(UiContext ctx) => _ctx = ctx;

    public float Measure(ReadOnlySpan<char> text, in TextShapeRequest request)
    {
        var glyphs = Resolve(in request, out float residual);
        if (glyphs is null) return 0f;
        float spacing = residual > 0f ? request.LetterSpacing / residual : request.LetterSpacing;
        return glyphs.Measure(text, spacing) * residual;
    }

    public int Shape(ReadOnlySpan<char> text, in TextShapeRequest request, Span<ShapedGlyph> output)
    {
        var glyphs = Resolve(in request, out float residual);
        if (glyphs is null) return 0;

        int count = 0;
        for (int i = 0; i < text.Length && count < output.Length; i++)
        {
            int cp = text[i];
            float advance = glyphs.ResolveAdvance(cp) * residual;
            if (i + 1 < text.Length)
                advance += request.LetterSpacing + glyphs.GetKern(cp, text[i + 1]) * residual;
            output[count++] = new ShapedGlyph(i, cp, advance);
        }
        return count;
    }

    private GlyphTable? Resolve(in TextShapeRequest request, out float residual)
    {
        float scale = request.Scale <= 0f ? 1f : request.Scale;
        float requested = _ctx.Theme.Metrics.FontSize * scale;
        return _ctx.ResolveFont(requested, request.Bold, out residual);
    }
}
