namespace Spica.Runtime;

public sealed class FrameDiagnostics
{
    public int Vertices;
    public int DrawCalls;
    public int ClipSpans;
    public int GlyphsDrawn;
    public int AtlasAllocations;
    public int TextRuns;
    public int Frame;

    public int LayoutHits;
    public int LayoutMisses;
    public int MeasureNodes;
    public double LayoutTicks;

    public int FontTablesCreated;
    public int GlyphsBaked;
    public int GlyphsPrewarmed;
    public int OffGridFontRequests;
    public int FontSizesSnapped;
    public int FontSizesGuarded;
    public int TextMeasureMisses;
    public int TextWrapMisses;
    public int ImageDecodes;
    public int ImageUploads;
    public int ImageUploadBytes;
    public int ImageEvictions;
    public int DuplicateIds;

    public int PeakVertices;
    public int PeakTextRuns;
    public int PeakClipSpans;
    public int PeakFocusOrder;

    public int VertexCapacity;
    public int TextArenaCapacity;
    public int LayoutCapacity;
    public int FocusCapacity;
    public int ClipCapacity;
    public int ClipSpanCapacity;
    public int TextRunCapacity;
    public int AnimatorEntries;
    public int AnimatorCapacity;

    public int VertexBufferGrowths;
    public int TextArenaGrowths;
    public int LayoutStackGrowths;
    public int FocusOrderGrowths;
    public int ClipStackGrowths;
    public int ClipSpanGrowths;
    public int TextRunGrowths;

    public string GrowCounters
        => $"v={VertexBufferGrowths},text={TextArenaGrowths},layout={LayoutStackGrowths},focus={FocusOrderGrowths},clip={ClipStackGrowths},spans={ClipSpanGrowths},runs={TextRunGrowths}";

    public string Attribution
        => $"font=+{FontTablesCreated} glyph=+{GlyphsBaked} prewarm=+{GlyphsPrewarmed} " +
           $"textMiss=+{TextMeasureMisses} wrapMiss=+{TextWrapMisses} " +
           $"snap={FontSizesSnapped} guard={FontSizesGuarded} offgrid={OffGridFontRequests} " +
           $"img={ImageDecodes}/{ImageUploads}/{ImageUploadBytes}B evict=+{ImageEvictions} dupId=+{DuplicateIds}";

    public void BeginFrame()
    {
        Frame++;
        Vertices = 0;
        DrawCalls = 0;
        ClipSpans = 0;
        GlyphsDrawn = 0;
        AtlasAllocations = 0;
        TextRuns = 0;
        FontTablesCreated = 0;
        GlyphsBaked = 0;
        GlyphsPrewarmed = 0;
        OffGridFontRequests = 0;
        FontSizesSnapped = 0;
        FontSizesGuarded = 0;
        TextMeasureMisses = 0;
        TextWrapMisses = 0;
        ImageDecodes = 0;
        ImageUploads = 0;
        ImageUploadBytes = 0;
        ImageEvictions = 0;
        DuplicateIds = 0;
    }

    public void ObservePeak(int vertices, int textRuns, int clipSpans, int focusOrder)
    {
        if (vertices > PeakVertices) PeakVertices = vertices;
        if (textRuns > PeakTextRuns) PeakTextRuns = textRuns;
        if (clipSpans > PeakClipSpans) PeakClipSpans = clipSpans;
        if (focusOrder > PeakFocusOrder) PeakFocusOrder = focusOrder;
    }

    public override string ToString()
        => $"frame={Frame} verts={Vertices}/{PeakVertices} draws={DrawCalls} clips={ClipSpans}/{PeakClipSpans} glyphs={GlyphsDrawn} atlas={AtlasAllocations} textRuns={TextRuns}/{PeakTextRuns} animator={AnimatorEntries}/{AnimatorCapacity} layout={LayoutHits}/{LayoutMisses}/{MeasureNodes} layoutTicks={LayoutTicks:F3} {Attribution}";
}
