using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public readonly record struct PopupMenuOptions
{
    public float Width { get; init; }
    public float RowHeight { get; init; }
    public float PaddingY { get; init; }
    public float SidePadding { get; init; }
    public float SeparatorHeight { get; init; }
    public float IconSize { get; init; }
    public float IconInset { get; init; }
    public float TextInset { get; init; }
    public float TextRightPad { get; init; }
    public float Radius { get; init; }
    public float HoverRadius { get; init; }
    public PopoverSide Side { get; init; }
    public PopoverAlign Align { get; init; }
    public float Offset { get; init; }
    public float Margin { get; init; }
    public float Slide { get; init; }
    public float EnterSeconds { get; init; }
    public float ExitSeconds { get; init; }

    public static PopupMenuOptions Default => new()
    {
        Side = PopoverSide.Auto,
        Align = PopoverAlign.Center,
        Offset = 4f,
        Margin = 8f,
        Slide = 6f,
        EnterSeconds = 0.14f,
        ExitSeconds = 0.10f,
    };
}

public static class PopupMenuWidgets
{
    private sealed class Slot
    {
        public readonly int Id;
        public readonly PopoverContent Content;
        public ReadOnlyMemory<MenuEntry> Entries;
        public MenuStyle Skin;
        public int Selected = -1;
        public bool CloseRequested;
        public bool WasOpen;
        public float RowH;
        public float PadY;
        public float SepH;
        public float SidePad;
        public float IconSize;
        public float IconInset;
        public float TextInset;
        public float TextRightPad;
        public float HoverRadius;

        public Slot(int id)
        {
            Id = id;
            Content = Draw;
        }

        public void Move(int delta)
        {
            var span = Entries.Span;
            if (span.IsEmpty) return;
            int index = Selected;
            for (int n = 0; n <= span.Length; n++)
            {
                index += delta;
                if (index < 0) index = span.Length - 1;
                if (index >= span.Length) index = 0;
                if (!span[index].Separator && span[index].Enabled)
                {
                    Selected = index;
                    return;
                }
            }
            Selected = -1;
        }

        public void Draw(ref Ui ui, in Rect panel)
        {
            var ctx = ui.Context;
            var span = Entries.Span;
            float y = panel.Y + PadY;
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly var entry = ref span[i];
                if (entry.Separator)
                {
                    ui.Hairline(panel.X, y + SepH * 0.5f, panel.W, false, Skin.Divider.Normal);
                    y += SepH;
                    continue;
                }

                var row = new Rect(panel.X + SidePad, y, MathF.Max(0f, panel.W - SidePad * 2f), RowH);
                bool disabled = !entry.Enabled;
                bool selected = Selected == i;
                var st = Interaction.Update(ctx, Interaction.Mix(Id, i), row, focusable: false);
                var state = new VisualState
                {
                    Hovered = st.Hovered,
                    Pressed = st.Held,
                    Disabled = disabled,
                    Selected = selected && !st.Hovered,
                };
                var box = Interaction.ResolveAnimated(Skin.Item, state, st.HoverT, st.PressT);
                if (box.Fill.A > 0f || box.Gradient is not null || box.BorderWidth > 0f)
                {
                    float radius = HoverRadius > 0f ? HoverRadius : box.Radius;
                    if (radius > 0f && MathF.Abs(radius - box.Radius) > 0.001f)
                        box = box with { Radius = radius };
                    ui.Box(row, box);
                }

                var labelStyle = Interaction.ResolveAnimated(Skin.Label, state, st.HoverT, st.PressT);
                if (entry.TextColor.A > 0) labelStyle = labelStyle with { Color = entry.TextColor };

                if (entry.Icon != IconId.None)
                {
                    var iconColor = Interaction.ResolveAnimated(Skin.Icon, state, st.HoverT, st.PressT);
                    if (entry.IconColor.A > 0) iconColor = entry.IconColor;
                    var iconRect = new Rect(row.X + IconInset, row.CenterY - IconSize * 0.5f, IconSize, IconSize);
                    if (entry.FramedIcon)
                    {
                        ui.Box(iconRect, new BoxStyle
                        {
                            Fill = Color.Transparent,
                            Border = iconColor,
                            BorderWidth = 1f,
                            Radius = 4f,
                            Padding = 0f,
                        });
                        float inner = MathF.Max(6f, IconSize - 6f);
                        ui.Icon(entry.Icon, iconRect.Center(inner, inner), iconColor);
                    }
                    else ui.Icon(entry.Icon, iconRect.Center(IconSize, IconSize), iconColor);
                }

                float textX = row.X + TextInset;
                var textRect = new Rect(textX, row.Y, MathF.Max(0f, row.Right - TextRightPad - textX), row.H);
                ui.TextFit(entry.Label, textRect, labelStyle);

                if (!disabled && st.Clicked)
                {
                    entry.Action?.Invoke();
                    CloseRequested = true;
                }
                y += RowH;
            }
        }
    }

    private static readonly ConditionalWeakTable<UiContext, Dictionary<int, Slot>> States = new();

    private static Slot GetSlot(UiContext ctx, int id)
    {
        var table = States.GetValue(ctx, static _ => new Dictionary<int, Slot>());
        if (!table.TryGetValue(id, out var slot))
        {
            slot = new Slot(id);
            table[id] = slot;
        }
        return slot;
    }

    extension(ref Ui ui)
    {
        public PopoverResult PopupMenu(int id, ref bool open, in Rect anchor,
            ReadOnlyMemory<MenuEntry> entries, PopupMenuOptions options = default)
        {
            var ctx = ui.Context;
            if (options == default) options = PopupMenuOptions.Default;
            var slot = GetSlot(ctx, id);
            slot.Entries = entries;
            slot.Skin = ctx.Styles.Menu();

            var m = ui.Theme.Metrics;
            ref readonly var skin = ref slot.Skin;
            slot.RowH = options.RowHeight > 0f ? options.RowHeight : m.ControlHeight * 0.85f;
            slot.PadY = options.PaddingY > 0f ? options.PaddingY : 0f;
            slot.SepH = options.SeparatorHeight > 0f ? options.SeparatorHeight : slot.RowH * 0.25f;
            slot.SidePad = options.SidePadding > 0f ? options.SidePadding : 0f;
            slot.IconSize = options.IconSize > 0f ? options.IconSize : 16f;
            slot.IconInset = options.IconInset > 0f ? options.IconInset : slot.SidePad + 8f;
            slot.TextInset = options.TextInset > 0f ? options.TextInset : slot.SidePad + 12f;
            slot.TextRightPad = options.TextRightPad > 0f ? options.TextRightPad : 12f;
            slot.HoverRadius = options.HoverRadius > 0f ? options.HoverRadius : skin.Item.Normal.Radius;

            var span = entries.Span;
            float totalH = slot.PadY * 2f;
            float autoW = 0f;
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly var entry = ref span[i];
                if (entry.Separator)
                {
                    totalH += slot.SepH;
                    continue;
                }
                totalH += slot.RowH;
                if (options.Width <= 0f)
                {
                    var labelStyle = skin.Label.Normal;
                    float scale = labelStyle.Scale <= 0f ? 1f : labelStyle.Scale;
                    float textW = ui.MeasureText(entry.Label, scale, labelStyle.LetterSpacing, labelStyle.Bold);
                    float rowW = slot.TextInset + textW + slot.TextRightPad;
                    if (rowW > autoW) autoW = rowW;
                }
            }
            float width = options.Width > 0f ? options.Width : autoW + slot.SidePad * 2f;
            float radius = options.Radius > 0f ? options.Radius
                : skin.Body.Normal.Radius > 0f ? skin.Body.Normal.Radius : m.RadiusSmall;

            if (open)
            {
                var input = ctx.Input;
                if (input.DownPressedKey || input.UpPressedKey)
                {
                    slot.Move(input.DownPressedKey ? 1 : -1);
                    ctx.RequestWakeAt(ctx.Now + 1.0 / 60.0);
                }
                if (input.EnterPressed && slot.Selected >= 0 && slot.Selected < span.Length)
                {
                    ref readonly var selected = ref span[slot.Selected];
                    if (selected.Enabled && !selected.Separator)
                    {
                        selected.Action?.Invoke();
                        slot.CloseRequested = true;
                    }
                }
            }
            else if (slot.WasOpen)
            {
                slot.Selected = -1;
            }
            slot.WasOpen = open;

            var popover = PopoverOptions.Default with
            {
                Width = width,
                Height = totalH,
                Side = options.Side,
                Align = options.Align,
                Offset = options.Offset,
                Margin = options.Margin,
                Slide = options.Slide,
                Radius = radius,
                Panel = skin.Body.Normal,
                EnterSeconds = options.EnterSeconds,
                ExitSeconds = options.ExitSeconds,
            };
            var result = ui.Popover(id, ref open, anchor, popover, slot.Content);
            if (slot.CloseRequested)
            {
                slot.CloseRequested = false;
                open = false;
            }
            return result;
        }
    }
}
