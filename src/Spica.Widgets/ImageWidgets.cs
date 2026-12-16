using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class ImageWidgets
{
    extension(ref Ui ui)
    {
        public void Image(in AtlasRect src, in Rect dst, in Color? tint = null)
            => ui.PushTexture(src, dst, tint ?? Color.White);

        public void ImageCover(in AtlasRect src, in Rect dst, in Color? tint = null)
        {
            if (!src.IsValid || dst.IsEmpty) return;
            float sourceAspect = (float)src.W / src.H;
            float destAspect = dst.W / dst.H;
            Rect draw = dst;
            if (sourceAspect > destAspect)
            {
                float w = dst.H * sourceAspect;
                draw = new Rect(dst.X + (dst.W - w) * 0.5f, dst.Y, w, dst.H);
            }
            else
            {
                float h = dst.W / sourceAspect;
                draw = new Rect(dst.X, dst.Y + (dst.H - h) * 0.5f, dst.W, h);
            }
            ui.PushTexture(src, draw, tint ?? Color.White);
        }

        public void ImageContain(in AtlasRect src, in Rect dst, in Color? tint = null)
        {
            if (!src.IsValid || dst.IsEmpty) return;
            float sourceAspect = (float)src.W / src.H;
            float destAspect = dst.W / dst.H;
            Rect draw = dst;
            if (sourceAspect > destAspect)
            {
                float h = dst.W / sourceAspect;
                draw = new Rect(dst.X, dst.Y + (dst.H - h) * 0.5f, dst.W, h);
            }
            else
            {
                float w = dst.H * sourceAspect;
                draw = new Rect(dst.X + (dst.W - w) * 0.5f, dst.Y, w, dst.H);
            }
            ui.PushTexture(src, draw, tint ?? Color.White);
        }

        public void ImageRounded(in AtlasRect src, in Rect dst, float radius, in Color? tint = null)
        {
            if (!src.IsValid || dst.IsEmpty) return;
            if (radius <= 0.5f)
            {
                ui.PushTexture(src, dst, tint ?? Color.White);
                return;
            }
            using (ui.ClipRounded(dst, radius)) ui.PushTexture(src, dst, tint ?? Color.White);
        }

        public void ImageCoverRounded(in AtlasRect src, in Rect dst, float radius, in Color? tint = null)
        {
            if (!src.IsValid || dst.IsEmpty) return;
            if (radius <= 0.5f)
            {
                ui.ImageCover(src, dst, tint);
                return;
            }
            using (ui.ClipRounded(dst, radius)) ui.ImageCover(src, dst, tint);
        }

        public bool BackdropBlur(Rect rect, float cornerRadius = 0f, in Color? tint = null)
        {
            if (rect.IsEmpty) return false;
            var ctx = ui.Context;
            bool blurred = false;
            if (ctx.Backdrop is { } backdrop)
            {
                backdrop.Request(rect);
                if (backdrop.TryGet(rect, out var src, out var area))
                {
                    if (cornerRadius > 0.5f)
                    {
                        using (ui.ClipRounded(rect, cornerRadius)) ui.PushTexture(src, area, Color.White);
                    }
                    else ui.PushTexture(src, area, Color.White);
                    blurred = true;
                }
            }
            if (tint is { } overlay && overlay.A > 0)
            {
                ui.Box(rect, new BoxStyle
                {
                    Fill = overlay,
                    Border = Color.Transparent,
                    BorderWidth = 0f,
                    Radius = cornerRadius,
                    Padding = 0f,
                });
            }
            return blurred;
        }

        public void CardImage(in AtlasRect src, Rect card, BoxStyle cardStyle,
            float inset = 1f, bool cover = true)
        {
            ui.Shadow(card, cardStyle.Radius, ui.Theme.Palette.Shadow);
            ui.Box(card, cardStyle);
            var inner = card.Deflate(inset, inset);
            if (cover) ui.ImageCover(src, inner);
            else ui.ImageContain(src, inner);
        }

        public ClipScope GlassPanel(Rect rect, GlassStyle style)
        {
            ui.Shadow(rect, style.Radius, style.Shadow);
            var scope = ui.ClipRounded(rect, style.Radius);
            ui.GradientRect(rect, Gradient.Vertical(style.TintTop, style.Tint));
            ui.Box(rect, new BoxStyle
            {
                Fill = Color.Transparent,
                Border = style.Border,
                BorderWidth = style.BorderWidth,
                Radius = style.Radius,
                Padding = 0,
            });
            return scope;
        }

        // 底图来自上一帧；没跟上时退回近乎不透明的底色
        public void Glass(Rect rect, GlassStyle style)
        {
            if (rect.IsEmpty) return;
            var ctx = ui.Context;
            if (style.Radius > 0f && style.Shadow.A > 0) ui.Shadow(rect, style.Radius, style.Shadow);

            bool blurred = false;
            if (ctx.Backdrop is { } backdrop)
            {
                backdrop.Request(rect);
                if (backdrop.TryGet(rect, out var src, out var area))
                {
                    using (ui.ClipRounded(rect, style.Radius)) ui.PushTexture(src, area, Color.White);
                    blurred = true;
                }
            }

            var tint = style.Tint;
            if (!blurred) tint = new Color(tint.R, tint.G, tint.B, Math.Max(tint.A, (byte)232));
            ui.Box(rect, new BoxStyle
            {
                Fill = tint,
                Border = style.Border,
                BorderWidth = style.BorderWidth,
                Radius = style.Radius,
                Padding = 0f,
            });
        }
    }
}
