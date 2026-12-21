using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class ValueWidgets
{
    extension(ref Ui ui)
    {
        public float AnimValue(string id, float target, float halfLife = 0.08f)
            => ui.Context.Values.Advance(ui.Context, ui.Context.ScopedHash(id), target, halfLife);

        public float AnimValue(int id, float target, float halfLife = 0.08f)
            => ui.Context.Values.Advance(ui.Context, id, target, halfLife);

        public float AnimValueNow(string id, float defaultValue = 0f)
            => ui.Context.Values.Get(ui.Context.ScopedHash(id), defaultValue);

        public void SetAnimValue(string id, float value)
            => ui.Context.Values.Set(ui.Context.ScopedHash(id), value);

        public void SetAnimValue(int id, float value)
            => ui.Context.Values.Set(id, value);

        public float SpringValue(int id, float target, float stiffness = 170f, float damping = 16f)
            => ui.Context.Values.AdvanceSpring(ui.Context, id, target, stiffness, damping);

        public void SetSpringValue(int id, float value)
            => ui.Context.Values.Set(id, value);

        public Color AnimColor(int id, Color target, float halfLife = 0.08f)
            => ui.Context.Colors.Advance(ui.Context, id, target, halfLife);

        public Color AnimColor(string id, Color target, float halfLife = 0.08f)
            => ui.Context.Colors.Advance(ui.Context, ui.Context.ScopedHash(id), target, halfLife);

        public Color AnimColorNow(int id, Color fallback = default)
            => ui.Context.Colors.Get(id, fallback);

        public void SetAnimColor(int id, Color value) => ui.Context.Colors.Set(id, value);

        public void SetAnimColor(string id, Color value) => ui.Context.Colors.Set(ui.Context.ScopedHash(id), value);

        public OverlayScope Overlay(Rect bounds, float radius = 0f, OverlayStyle? style = null)
        {
            var t = ui.Theme;
            var s = style ?? OverlayStyle.Dark;

            if (s.Shadow)
                ui.Shadow(bounds, radius, t.Palette.Shadow);

            // 面板本体自带圆角，再裁剪会退化成慢路径
            ui.Box(bounds, new BoxStyle
            {
                Fill = s.Background,
                Border = s.Border,
                BorderWidth = t.Metrics.BorderWidth,
                Radius = radius,
                Padding = 0f,
            });

            if (s.TopHighlight)
                ui.Fill(new Rect(bounds.X + 1f, bounds.Y + 1f, bounds.W - 2f, 1f), s.Highlight);

            var clip = ui.ClipRounded(bounds, radius);
            return new OverlayScope(clip, bounds);
        }
    }
}

public readonly record struct OverlayStyle
{
    public Color Background { get; init; }
    public Color Border { get; init; }
    public Color Highlight { get; init; }
    public bool Shadow { get; init; }
    public bool TopHighlight { get; init; }

    public static readonly OverlayStyle Dark = new()
    {
        Background = new Color(30, 34, 44, 248),
        Border = new Color(58, 65, 82, 255),
        Highlight = new Color(255, 255, 255, 26),
        Shadow = true,
        TopHighlight = true,
    };

    public static readonly OverlayStyle Glass = new()
    {
        Background = new Color(26, 30, 39, 232),
        Border = new Color(72, 80, 100, 220),
        Highlight = new Color(255, 255, 255, 34),
        Shadow = true,
        TopHighlight = true,
    };
}

public ref struct OverlayScope
{
    private readonly ClipScope _clip;
    private readonly Rect _bounds;

    internal OverlayScope(ClipScope clip, Rect bounds)
    {
        _clip = clip;
        _bounds = bounds;
    }

    public readonly Rect Bounds => _bounds;

    public void Dispose() => _clip.Dispose();
}
