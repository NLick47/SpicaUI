using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public readonly struct MediaTileStyle
{
    public float Padding { get; init; }
    public float Gap { get; init; }
    public float CoverRadius { get; init; }
    public float TitleHeight { get; init; }
    public float SubtitleHeight { get; init; }
    public BoxStyle Box { get; init; }
    public TextStyle Title { get; init; }
    public TextStyle Subtitle { get; init; }
    public bool Shadow { get; init; }
}

public static class AdaptiveWidgets
{
    extension(ref Ui ui)
    {
        public LayoutScope Card(Rect rect, BoxStyle style = default, bool shadow = false, float gap = -1f)
        {
            var ctx = ui.Context;
            if (style.Fill.A == 0 && style.BorderWidth == 0f) style = ui.Theme.BoxStyle;
            if (!rect.IsEmpty)
            {
                if (shadow) ui.Shadow(rect, style.Radius, ui.Theme.Palette.Shadow);
                ui.Box(rect, style);
            }
            var content = rect.Deflate(style.Padding, style.Padding);
            if (gap < 0f) gap = ui.Theme.Spacing;
            int idx = ctx.PushLayout(content, gap, isRow: false, 0f, MathF.Max(0f, content.W), 0f, MathF.Max(0f, content.H));
            return new LayoutScope(ctx, idx, advanceParent: false);
        }

        public WidgetState MediaTile(string id, Rect rect, in AtlasRect? cover,
            ReadOnlySpan<char> title, ReadOnlySpan<char> subtitle = default,
            in MediaTileStyle style = default)
            => ui.MediaTile(ui.Context.ScopedHash(id), rect, cover, title, subtitle, style);

        public WidgetState MediaTile(int id, Rect rect, in AtlasRect? cover,
            ReadOnlySpan<char> title, ReadOnlySpan<char> subtitle = default,
            in MediaTileStyle style = default)
        {
            var ctx = ui.Context;
            if (rect.IsEmpty) return default;

            var st = ui.Action(id, rect);
            float pad = style.Padding > 0f ? style.Padding : ui.Theme.Metrics.PaddingX * 0.75f;
            float gap = style.Gap > 0f ? style.Gap : ui.Theme.Metrics.Spacing;
            var inner = rect.Deflate(pad, pad);
            if (inner.W <= 0f || inner.H <= 0f) return st;

            var box = style.Box;
            if (box.Fill.A == 0 && box.BorderWidth == 0f)
                box = ui.Theme.BoxStyle with { Padding = 0f };
            if (style.Shadow) ui.Shadow(rect, box.Radius, ui.Theme.Palette.Shadow);
            ui.Box(rect, box);

            var titleStyle = style.Title;
            if (titleStyle.Color == default(Color)) titleStyle = titleStyle with { Color = ui.Theme.Text };
            titleStyle = titleStyle with { AlignY = titleStyle.AlignY > 0f ? titleStyle.AlignY : 0.5f };

            var subtitleStyle = style.Subtitle;
            if (subtitleStyle.Color == default(Color)) subtitleStyle = subtitleStyle with { Color = ui.Theme.TextDim };
            subtitleStyle = subtitleStyle with { AlignY = subtitleStyle.AlignY > 0f ? subtitleStyle.AlignY : 0.5f };

            float baseLine = ui.Glyphs?.LineHeight ?? 16f;
            float titleScale = titleStyle.Scale <= 0f ? 1f : titleStyle.Scale;
            float subScale = subtitleStyle.Scale <= 0f ? 1f : subtitleStyle.Scale;
            float titleH = style.TitleHeight > 0f ? style.TitleHeight : baseLine * titleScale;
            bool hasSubtitle = !subtitle.IsEmpty;
            float subH = hasSubtitle
                ? (style.SubtitleHeight > 0f ? style.SubtitleHeight : baseLine * subScale)
                : 0f;
            float textH = titleH + (hasSubtitle ? subH + 2f : 0f);
            float coverH = MathF.Min(inner.W, MathF.Max(0f, inner.H - textH - gap));

            Rect coverRect = new(inner.X, inner.Y, inner.W, coverH);
            float coverRadius = style.CoverRadius > 0f ? style.CoverRadius : MathF.Min(8f, ui.Theme.Metrics.Radius);
            if (cover is { } src && src.IsValid && !coverRect.IsEmpty)
                ui.ImageCoverRounded(src, coverRect, coverRadius);
            else if (!coverRect.IsEmpty)
            {
                ui.Box(coverRect, new BoxStyle
                {
                    Fill = ui.Theme.Palette.SurfaceHover,
                    Border = Color.Transparent,
                    BorderWidth = 0f,
                    Radius = coverRadius,
                    Padding = 0f,
                });
            }

            if (!title.IsEmpty)
            {
                var titleRect = new Rect(inner.X, inner.Bottom - textH, inner.W, titleH);
                ui.TextFit(title, titleRect, titleStyle);
            }
            if (hasSubtitle)
            {
                var subRect = new Rect(inner.X, inner.Bottom - subH, inner.W, subH);
                ui.TextFit(subtitle, subRect, subtitleStyle);
            }
            return st;
        }

        public WidgetState MediaTile(string id, Rect rect, in AtlasRect? cover,
            [System.Runtime.CompilerServices.InterpolatedStringHandlerArgument("ui")]
            TextHandler title, string? subtitle = null, in MediaTileStyle style = default)
            => ui.MediaTile(ui.Context.ScopedHash(id), rect, cover, title.Text, subtitle.AsSpan(), style);

        public WidgetState MediaTile(int id, Rect rect, in AtlasRect? cover,
            [System.Runtime.CompilerServices.InterpolatedStringHandlerArgument("ui")]
            TextHandler title, string? subtitle = null, in MediaTileStyle style = default)
            => ui.MediaTile(id, rect, cover, title.Text, subtitle.AsSpan(), style);
    }
}
