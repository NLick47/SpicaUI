using System;

namespace Spica.Abstractions;

public readonly record struct VisualState
{
    public bool Hovered { get; init; }
    public bool Pressed { get; init; }
    public bool Focused { get; init; }
    public bool Selected { get; init; }
    public bool Disabled { get; init; }

    public static VisualState Normal => default;

    public VisualState WithHover(bool value = true) => this with { Hovered = value };
    public VisualState WithPressed(bool value = true) => this with { Pressed = value };
    public VisualState WithFocus(bool value = true) => this with { Focused = value };
    public VisualState WithSelected(bool value = true) => this with { Selected = value };
    public VisualState WithDisabled(bool value = true) => this with { Disabled = value };

}

public readonly record struct Look<T>
{
    public T Normal { get; init; }
    public T Hover { get; init; }
    public T Pressed { get; init; }
    public T Focused { get; init; }
    public T Selected { get; init; }
    public T Disabled { get; init; }

    public T Resolve(VisualState state)
    {
        if (state.Disabled) return Disabled;
        if (state.Selected) return Selected;
        if (state.Pressed) return Pressed;
        if (state.Focused) return Focused;
        if (state.Hovered) return Hover;
        return Normal;
    }

    public Look<T> WithNormal(T value) => this with { Normal = value };
    public Look<T> WithHover(T value) => this with { Hover = value };
    public Look<T> WithPressed(T value) => this with { Pressed = value };
    public Look<T> WithFocused(T value) => this with { Focused = value };
    public Look<T> WithSelected(T value) => this with { Selected = value };
    public Look<T> WithDisabled(T value) => this with { Disabled = value };
}

public static class Look
{
    public static Look<T> Of<T>(T normal, T? hover = null, T? pressed = null, T? focused = null,
        T? selected = null, T? disabled = null) where T : struct => new()
        {
            Normal = normal,
            Hover = hover ?? normal,
            Pressed = pressed ?? hover ?? normal,
            Focused = focused ?? normal,
            Selected = selected ?? normal,
            Disabled = disabled ?? normal,
        };
}
