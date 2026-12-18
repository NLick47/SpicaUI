using System;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

public struct RichRun
{
    public readonly string Text;
    public readonly TextStyle Style;
    public readonly Action? Action;

    public RichRun(string text, TextStyle style, Action? action = null)
    {
        Text = text;
        Style = style;
        Action = action;
    }
}

public static class TextWidgets
{
    extension(ref Ui ui)
    {
        public float MeasureText(ReadOnlySpan<char> s, float scale = 1f, float letterSpacing = 0f, bool bold = false)
            => ui.Context.Shaper.Measure(s, new TextShapeRequest(scale <= 0f ? 1f : scale, letterSpacing, bold));

        public float MeasureText([InterpolatedStringHandlerArgument("ui")] TextHandler h, float scale = 1f,
            float letterSpacing = 0f, bool bold = false)
            => ui.Context.Shaper.Measure(h.Text, new TextShapeRequest(scale <= 0f ? 1f : scale, letterSpacing, bold));

        public int PrepareText(ReadOnlySpan<char> text, float scale = 1f, bool bold = false, int maxGlyphs = 64)
            => ui.Context.PrepareText(text, scale, bold, maxGlyphs);

        public int PrepareText([InterpolatedStringHandlerArgument("ui")] TextHandler h, float scale = 1f,
            bool bold = false, int maxGlyphs = 64)
            => ui.Context.PrepareText(h.Text, scale, bold, maxGlyphs);

        public void Text(ReadOnlySpan<char> s, in Rect r, TextStyle style = default)
            => ui.Text(s, r, style, -1f, default);

        public void Text([InterpolatedStringHandlerArgument("ui")] TextHandler h, in Rect r, TextStyle style,
            float highlight, Color highlightColor, float soft = 0f)
            => ui.Text(h.Text, r, style, highlight, highlightColor, soft);

        // 卡拉 OK 逐字点亮边界字按比例过渡，不用拆几段叠画
        public void Text(ReadOnlySpan<char> s, in Rect r, TextStyle style, float highlight, Color highlightColor, float soft = 0f)
        {
            if (s.IsEmpty) return;
            if (style.Color == default(Color)) style = style with { Color = ui.Theme.Text };

            float requested = ui.Theme.Metrics.FontSize * (style.Scale <= 0f ? 1f : style.Scale);
            var glyphs = ui.Context.ResolveFont(requested, style.Bold, out float residual);
            if (glyphs is null) return;

            float scale = residual;
            float zoom = style.Zoom <= 0f ? 1f : style.Zoom;
            float gs = scale * zoom;
            float dpi = ui.Context.DpiScale <= 0f ? 1f : ui.Context.DpiScale;
            float lineStep = glyphs.LineHeight * gs * (style.LineSpacing <= 0f ? 1f : style.LineSpacing);

            // 留一行余量，垂直居中的文字会高出框
            var clip = ui.Context.VisibleRect;
            if (r.Bottom + lineStep < clip.Y || r.Y - lineStep > clip.Bottom || r.Right + lineStep < clip.X || r.X - lineStep > clip.Right)
                return;

            var lines = ui.Context.LineBuffer;
            float wrapW = style.NoWrap ? float.PositiveInfinity : r.W;
            int wrapMisses = ui.Context.TextCache.Misses;
            // 连续缩放宽度进缓存会挤爆字符池，直接排版
            int lineCount = zoom == 1f
                ? ui.Context.TextCache.Wrap(glyphs, s, wrapW, scale, style.LetterSpacing, lines)
                : TextLayout.Wrap(glyphs, s, wrapW / zoom, scale, style.LetterSpacing, lines);
            if (zoom == 1f && ui.Context.TextCache.Misses != wrapMisses)
                ui.Context.Diagnostics.TextWrapMisses += ui.Context.TextCache.Misses - wrapMisses;
            if (lineCount <= 0) return;
            if (UiProbe.Enabled && !ui.Context.MeasureOnly)
                ui.Context.Probe.Text(s, in r, style.Scale, style.Bold, lines, lineCount);

            float ascent = (glyphs?.Ascent ?? 16) * gs;
            float textY = r.Y;
            if (style.AlignY > 0f)
                textY = r.Y + (r.H - lineCount * lineStep) * style.AlignY;

            // 居中按字面中心：汉字和拉丁大写的中心都在基线上方约 0.35em，按行框居中会把字压低
            float centered = MathF.Max(0f, 1f - MathF.Abs(style.AlignY - 0.5f) * 2f);
            float blockH = (lineCount - 1) * lineStep + requested;
            float inkBaseline = r.Y + (r.H - blockH) * style.AlignY + requested * 0.85f;
            float firstBaseline = textY + ascent + centered * (inkBaseline - (textY + ascent));

            int runIndex = ui.Context.TextRuns.Count;

            bool outline = style.OutlineWidth > 0f && style.OutlineColor.A > 0;
            int passes = outline ? 9 : 1;
            float outlineScale = style.OutlineWidth * zoom;

            for (int pass = 0; pass < passes; pass++)
            {
                bool outlinePass = outline && pass < 8;
                float ox = outlinePass ? OutlineDirX[pass] * outlineScale : 0f;
                float oy = outlinePass ? OutlineDirY[pass] * outlineScale : 0f;
                Color drawColor = outlinePass ? style.OutlineColor : style.Color;

                for (int li = 0; li < lineCount; li++)
                {
                    float lineTop = textY + li * lineStep;
                    if (lineTop + lineStep < clip.Y || lineTop > clip.Bottom) continue;

                    ref readonly var line = ref lines[li];
                    var span = s.Slice(line.Start, line.Length);
                    if (span.IsEmpty) continue;

                    float lineX = r.X;
                    if (style.AlignX > 0f)
                        lineX = r.X + (r.W - line.Width * zoom) * style.AlignX;

                    float baseline = firstBaseline + li * lineStep;
                    float penX = lineX;

                    int k = 0;
                    while (k < span.Length)
                    {
                        int cpStart = k;
                        int ch = TextLayout.NextCodepoint(span, k, out int step);
                        k += step;
                        if (ch == '\r') continue;

                        int index = line.Start + cpStart;
                        bool hasNext = k < span.Length;
                        int nextCh = hasNext ? TextLayout.PeekCodepoint(span, k) : 0;

                        // 先解析度量归属，再按需烘焙位图：测量与图集驻留相互独立
                        var font = glyphs!.ResolveFor(ch);
                        var glyph = font.Get(ch);
                        if (!glyph.IsBaked && !glyph.Missing && !glyph.IsPending && !glyph.IsBlank)
                        {
                            font.TryGetBaked(ch);
                            glyph = font.Get(ch);
                        }
                        if (!glyph.IsBaked)
                        {
                            // 缺字画占位框；Pending/Blank 只按字体度量推进，布局不随图集状态变化
                            if (glyph.Missing && glyph.Advance > 0f)
                                DrawMissingBox(ref ui, penX + ox, baseline + oy, glyph.Advance * gs, glyphs.Ascent * gs * 0.72f, dpi, drawColor);
                            penX += (glyph.HasMetric ? glyph.Advance : glyphs.ResolveAdvance(ch)) * gs;
                            if (hasNext) penX += style.LetterSpacing;
                            if (hasNext) penX += font.GetKern(ch, nextCh) * gs;
                            continue;
                        }

                        int phase = GlyphTable.PhaseOf(penX * dpi);
                        bool hasPhase = font.IsPhaseBaked(ch, phase);
                        ref readonly var gl = ref hasPhase ? ref font.GetPhase(ch, phase) : ref font.Get(ch);
                        if (!gl.IsBaked)
                        {
                            // 所有回退字体都没有这个字，画个空心方框当占位
                            if (gl.Missing && gl.Advance > 0f)
                                DrawMissingBox(ref ui, penX + ox, baseline + oy, gl.Advance * gs, glyphs.Ascent * gs * 0.72f, dpi, drawColor);
                            penX += gl.Advance * gs;
                            if (hasNext) penX += style.LetterSpacing;
                            if (hasNext) penX += font.GetKern(ch, nextCh) * gs;
                            continue;
                        }

                        float gx = RoundToPixel(penX + ox + gl.BearingX * gs, dpi);
                        float gy = RoundToPixel(baseline + oy - gl.BearingY * gs, dpi);

                        if (outlinePass)
                        {
                            DrawGlyphQuad(ref ui, gl, gx, gy, gs, drawColor);
                        }
                        else
                        {
                            Color color = style.Color;
                            if (highlight >= 0f)
                            {
                                float k2 = soft > 0f
                                    ? Math.Clamp((highlight - index) / soft, 0f, 1f)
                                    : (index < highlight ? 1f : 0f);
                                if (k2 > 0f) color = Color.Lerp(style.Color, highlightColor, k2);
                            }

                            if (ui.Context.TextSel.IsSelected(runIndex, index))
                            {
                                ui.Fill(new Rect(gx, RoundToPixel(baseline - glyphs.Ascent * gs, dpi),
                                        gl.Advance * gs, glyphs.LineHeight * gs),
                                    ui.Theme.Palette.Accent.WithAlpha(0.30f));
                            }

                            if (style.ShadowColor.A > 0f)
                            {
                                float sx = gx + style.ShadowOffsetX;
                                float sy = gy + style.ShadowOffsetY;
                                DrawGlyphQuad(ref ui, gl, sx, sy, gs, style.ShadowColor);
                            }
                            bool syntheticBold = style.Bold && !font.IsBold;
                            if (syntheticBold)
                            {
                                float boldX = 0.5f / dpi;
                                if (boldX < 0.5f) boldX = 0.5f;
                                DrawGlyphQuad(ref ui, gl, gx + boldX, gy, gs, color);
                            }
                            DrawGlyphQuad(ref ui, gl, gx, gy, gs, color);
                        }

                        penX += gl.Advance * gs;
                        if (hasNext) penX += style.LetterSpacing;
                        if (hasNext) penX += font.GetKern(ch, nextCh) * gs;
                    }
                    if (!outlinePass && (style.Underline || style.Strike))
                    {
                        float lineEnd = penX;
                        float y = style.Underline
                            ? baseline + 2f
                            : baseline - (glyphs?.Ascent ?? 16) * gs * 0.32f;
                        ui.Fill(new Rect(lineX, RoundToPixel(y, dpi), MathF.Max(0f, lineEnd - lineX), 1f), style.Color);
                    }
                }
            }
        }

        public bool RichText(ReadOnlySpan<RichRun> runs, TextStyle baseStyle = default)
        {
            if (runs.IsEmpty) return false;

            float width = 0f;
            float maxScale = 1f;
            for (int i = 0; i < runs.Length; i++)
            {
                var run = runs[i];
                if (string.IsNullOrEmpty(run.Text)) continue;
                float scale = run.Style.Scale <= 0f ? 1f : run.Style.Scale;
                width += ui.MeasureText(run.Text.AsSpan(), scale, run.Style.LetterSpacing);
                if (scale > maxScale) maxScale = scale;
            }

            float lineH = ui.Context.LineHeight() * maxScale;
            bool stretch = ui.Context.LayoutDepth == 0 || !ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].IsRow;
            var slot = ui.Context.Allocate(width, lineH, stretchWidth: stretch);
            return ui.RichText(runs, slot, baseStyle);
        }

        public bool RichText(ReadOnlySpan<RichRun> runs, in Rect r, TextStyle baseStyle = default)
        {
            if (runs.IsEmpty) return false;
            if (baseStyle.Color == default(Color)) baseStyle = baseStyle with { Color = ui.Theme.Text };

            float penX = r.X;
            float maxH = r.H;
            bool clicked = false;

            for (int i = 0; i < runs.Length; i++)
            {
                var run = runs[i];
                if (string.IsNullOrEmpty(run.Text)) continue;
                var style = run.Style.Color == default(Color) ? baseStyle with { Scale = run.Style.Scale <= 0f ? baseStyle.Scale : run.Style.Scale } : run.Style;
                float scale = style.Scale <= 0f ? 1f : style.Scale;
                float w = ui.MeasureText(run.Text.AsSpan(), scale, style.LetterSpacing);

                var slot = new Rect(penX, r.Y, w, maxH);
                bool hovered = run.Action is not null && slot.Contains(ui.Context.Input.MouseX, ui.Context.Input.MouseY);
                if (hovered)
                    style = style with { Underline = true, Color = ui.Theme.Palette.Accent };

                ui.Text(run.Text, slot, style);
                if (hovered && ui.Context.Input.LeftPressed)
                {
                    run.Action?.Invoke();
                    clicked = true;
                }
                penX += w;
                if (penX >= r.Right) break;
            }
            return clicked;
        }

        public void Text([InterpolatedStringHandlerArgument("ui")] TextHandler h, in Rect r, TextStyle style = default)
            => ui.Text(h.Text, r, style);

        public void Text(ReadOnlySpan<char> s, TextStyle style = default)
        {
            float scale = style.Scale <= 0f ? 1f : style.Scale;
            float lineH = ui.Context.LineHeight() * scale;

            // Row 里按内容宽度，否则 Text 吃掉整行挤掉后续控件
            bool stretch = ui.Context.LayoutDepth == 0 || !ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].IsRow;
            var slot = ui.Context.Allocate(ui.MeasureText(s, scale), lineH, stretchWidth: stretch);
            ui.Text(s, slot, style);
        }

        public void Text([InterpolatedStringHandlerArgument("ui")] TextHandler h, TextStyle style = default)
            => ui.Text(h.Text, style);



        public void Text(string s, TextStyle style = default)
        {
            if (string.IsNullOrEmpty(s)) return;

            float scale = style.Scale <= 0f ? 1f : style.Scale;
            float lineH = ui.Context.LineHeight() * scale;

            bool stretch = ui.Context.LayoutDepth == 0 || !ui.Context.LayoutStack[ui.Context.LayoutDepth - 1].IsRow;
            var slot = ui.Context.Allocate(ui.MeasureText(s.AsSpan(), scale), lineH, stretchWidth: stretch);

            // 否则同一段文字会被登记两次，拖选范围错乱
            if (!ui.Context.MeasureOnly)
            {
                ui.Context.TextRuns.Add(s, slot, 0, s.Length, lineH);
                ui.Context.Diagnostics.TextRuns++;
            }
            ui.Text(s.AsSpan(), slot, style);
        }

        public void Text(string s, in Rect r, TextStyle style = default)
        {
            if (string.IsNullOrEmpty(s)) return;
            float scale = style.Scale <= 0f ? 1f : style.Scale;
            float lineH = ui.Context.LineHeight() * scale;
            if (!ui.Context.MeasureOnly)
            {
                ui.Context.TextRuns.Add(s, r, 0, s.Length, lineH);
                ui.Context.Diagnostics.TextRuns++;
            }
            ui.Text(s.AsSpan(), r, style);
        }
    }

    private static readonly float[] OutlineDirX = [1f, 0.7071f, 0f, -0.7071f, -1f, -0.7071f, 0f, 0.7071f];
    private static readonly float[] OutlineDirY = [0f, 0.7071f, 1f, 0.7071f, 0f, -0.7071f, -1f, -0.7071f];

    private static float RoundToPixel(float value, float dpi)
        => dpi > 0f ? MathF.Round(value * dpi) / dpi : MathF.Round(value);

    private static void DrawGlyphQuad(ref Ui ui, in Glyph gl, float gx, float gy, float scale, in Color color)
    {
        bool flipU = ui.Context.Caps.FlipU;
        bool flipV = ui.Context.Caps.FlipV;
        ui.PushQuad(
            new Rect(gx, gy, gl.Width * scale, gl.Height * scale),
            flipU ? gl.Atlas.U1 : gl.Atlas.U0, flipV ? gl.Atlas.V1 : gl.Atlas.V0,
            flipU ? gl.Atlas.U0 : gl.Atlas.U1, flipV ? gl.Atlas.V0 : gl.Atlas.V1,
            color);
        ui.Context.Diagnostics.GlyphsDrawn++;
    }

    // 缺字占位：只画四条边，别让整行字看起来被吞了
    private static void DrawMissingBox(ref Ui ui, float x, float baseline, float w, float h, float dpi, in Color color)
    {
        if (w <= 0f || h <= 0f) return;
        float left = RoundToPixel(x, dpi);
        float top = RoundToPixel(baseline - h, dpi);
        float right = RoundToPixel(x + w, dpi);
        float bottom = RoundToPixel(baseline, dpi);
        var edge = color.WithAlpha(color.A * 0.6f);
        ui.Fill(new Rect(left, top, right - left, 1f), edge);
        ui.Fill(new Rect(left, bottom - 1f, right - left, 1f), edge);
        ui.Fill(new Rect(left, top, 1f, bottom - top), edge);
        ui.Fill(new Rect(right - 1f, top, 1f, bottom - top), edge);
    }
}
