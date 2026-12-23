using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public delegate void ChoiceStripPainter(ref Ui ui, in ChoiceSlot slot);

public struct ChoiceStripOptions
{
    public float MaxWidth;
    public float ItemWidth;
    public int MaxVisible;
    public int IdBase;
    public float FocusRadius;
    public float SidePadding;
    public float WheelThreshold;
    public bool NoWheel;
    public bool NoArrows;
}

public struct ChoiceSlot
{
    public int Index;
    public int Slot;
    public Rect Rect;
    public bool Active;
    public float SelectT;
    public WidgetState State;
}

public struct ChoiceStripResult
{
    public bool Changed;
    public bool Activated;
    public int ActivatedIndex;
    public int Selected;
}

// 横向选择条：槽位等距排布并居中，项数超过 MaxVisible 时绕选中项循环开窗；
// 负责命中、点击选中、焦点内左右键、选中项横向滚轮与 roving tab，画面交给 ChoiceStripPainter
public static class ChoiceStripWidgets
{
    private struct WheelEntry
    {
        public float Accum;
        public double At;
        public double LastUsed;
    }

    private static readonly ConditionalWeakTable<UiContext, Dictionary<int, WheelEntry>> Wheels = new();
    private static readonly int DefaultIdBase = WidgetId.Hash("spica.choice-strip");

    private static int Wrap(int value, int count)
    {
        int m = value % count;
        return m < 0 ? m + count : m;
    }

    private static int WheelStep(UiContext ctx, int id, float dx, float threshold)
    {
        var table = Wheels.GetValue(ctx, static _ => new Dictionary<int, WheelEntry>());
        if (table.Count > 64)
        {
            List<int>? stale = null;
            foreach (var pair in table)
                if (ctx.Now - pair.Value.LastUsed > 30.0) (stale ??= new List<int>()).Add(pair.Key);
            if (stale is not null)
                for (int i = 0; i < stale.Count; i++) table.Remove(stale[i]);
        }
        ref var e = ref CollectionsMarshal.GetValueRefOrAddDefault(table, id, out _);
        e.LastUsed = ctx.Now;
        if (ctx.Now - e.At > 0.25) e.Accum = 0f;
        e.At = ctx.Now;
        e.Accum += dx;
        if (MathF.Abs(e.Accum) < threshold) return 0;
        int step = e.Accum > 0f ? 1 : -1;
        e.Accum = 0f;
        return step;
    }

    extension(ref Ui ui)
    {
        public ChoiceStripResult ChoiceStrip(in Rect area, int count, ref int selected,
            in ChoiceStripOptions options, ChoiceStripPainter painter)
        {
            var ctx = ui.Context;
            var result = new ChoiceStripResult { Selected = selected };
            if (count <= 0 || area.IsEmpty) return result;

            int active = Math.Clamp(selected, 0, count - 1);
            float itemW = options.ItemWidth > 0f ? options.ItemWidth : 64f;
            int maxVisible = options.MaxVisible > 0 ? options.MaxVisible : 9;
            float sidePad = options.SidePadding > 0f ? options.SidePadding : 4f;
            int slots = Math.Min(count, maxVisible);
            float rw = options.MaxWidth > 0f ? MathF.Min(area.W, options.MaxWidth) : area.W;
            float x0 = area.X + (area.W - rw) * 0.5f + sidePad;
            float usable = MathF.Max(0f, rw - sidePad * 2f);
            float gap = slots > 1 ? MathF.Max(0f, (usable - slots * itemW) / (slots - 1)) : 0f;
            int center = slots / 2;

            int baseId = options.IdBase != 0 ? options.IdBase : DefaultIdBase;
            int request = -1;
            bool activated = false;
            int activatedIndex = -1;
            int focused = -1;

            for (int slot = 0; slot < slots; slot++)
            {
                int index = count <= slots ? slot : Wrap(active + slot - center, count);
                var rect = new Rect(x0 + slot * (itemW + gap), area.Y, itemW, area.H);
                var st = Interaction.Update(ctx, baseId + index, rect, focusable: true,
                    tabStop: index == active);
                if (st.Hovered || st.Held) Interaction.SetCursor(ctx, CursorShape.Hand);
                bool isActive = index == active;
                float selectT = ui.AnimValue(WidgetId.Mix(baseId, 0x5354 + slot), isActive ? 1f : 0f, 0.09f);
                var info = new ChoiceSlot
                {
                    Index = index,
                    Slot = slot,
                    Rect = rect,
                    Active = isActive,
                    SelectT = selectT,
                    State = st,
                };
                painter(ref ui, in info);
                if (st.Focused)
                {
                    focused = index;
                    ctx.CaptureKey(KeyCode.Left);
                    ctx.CaptureKey(KeyCode.Right);
                    float radius = options.FocusRadius > 0f ? options.FocusRadius : itemW * 0.22f;
                    Interaction.DrawFocusRing(ctx, ref ui, rect, radius);
                }
                if (st.Clicked || st.Activated)
                {
                    if (isActive)
                    {
                        activated = true;
                        activatedIndex = index;
                    }
                    else request = index;
                }
            }

            var input = ctx.Input;
            if (!options.NoArrows && focused >= 0 && count > 1 && request < 0
                && (input.LeftPressedKey || input.RightPressedKey))
            {
                request = Wrap(active + (input.RightPressedKey ? 1 : -1), count);
                ctx.KeyboardNavActive = true;
            }

            if (!options.NoWheel && request < 0 && count > 1 && Interaction.HitTest(ctx, area)
                && input.WheelPixelsX != 0f)
            {
                float threshold = options.WheelThreshold > 0f ? options.WheelThreshold : 80f;
                int step = WheelStep(ctx, baseId, input.WheelPixelsX, threshold);
                if (step != 0) request = Wrap(active + step, count);
            }

            if (request >= 0 && request != active)
            {
                selected = request;
                result.Selected = request;
                result.Changed = true;
                if (focused >= 0) ctx.FocusedId = baseId + request;
            }
            result.Activated = activated;
            result.ActivatedIndex = activatedIndex;
            return result;
        }
    }
}
