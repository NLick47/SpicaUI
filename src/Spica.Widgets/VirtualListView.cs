using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public struct VirtualRowInfo
{
    public int Index;
    public int RowId;
    public Rect Rect;
    public bool Hovered;
    public bool Selected;
    public bool Focused;
    public bool DoubleClicked;
    public float HoverT;
    public float PressT;
}

public delegate void VirtualRowRenderer(ref Ui ui, in VirtualRowInfo row);

public sealed class VirtualListView
{
    public int Count { get; set; }
    public float RowHeight { get; set; } = 44f;
    public int Overscan { get; set; } = 4;
    public int SelectedIndex { get; set; } = -1;
    public ScrollState Scroll;
    public bool ShowScrollBar { get; set; } = true;
    public float ScrollBarOutset { get; set; }
    public bool KeyboardNavigation { get; set; } = true;
    public bool DrawFocusRing { get; set; } = true;
    public int InteractionId { get; set; } = unchecked((int)0x564C4953);
    public VirtualRowRenderer? RowRenderer { get; set; }
    public Action<int>? OnRowClicked { get; set; }
    public Action<int>? OnRowActivated { get; set; }
    public Action<int>? OnSelectionChanged { get; set; }

    public int FirstVisible { get; internal set; }
    public int LastVisible { get; internal set; }
    public float ViewportHeight { get; internal set; }

    public float ContentHeight => Count * EffectiveRowHeight;

    private float EffectiveRowHeight => RowHeight > 0f ? RowHeight : 44f;

    public void EnsureVisible(int index, float viewportHeight)
    {
        if (Count <= 0 || index < 0) return;
        if (index >= Count) index = Count - 1;
        float rowH = EffectiveRowHeight;
        float max = MathF.Max(0f, Count * rowH - viewportHeight);
        Scroll.EnsureVisible(index * rowH, rowH, viewportHeight, max);
    }

    public void EnsureVisible(int index) => EnsureVisible(index, ViewportHeight);

    public void ScrollTo(int index, float viewportHeight)
    {
        if (Count <= 0) return;
        index = Math.Clamp(index, 0, Count - 1);
        float rowH = EffectiveRowHeight;
        float max = MathF.Max(0f, Count * rowH - viewportHeight);
        Scroll.JumpTo(MathF.Min(index * rowH, max), max);
    }

    public void ScrollTo(int index) => ScrollTo(index, ViewportHeight);
}

public static class VirtualListViewWidgets
{
    extension(ref Ui ui)
    {
        public void VirtualList(VirtualListView view, Rect area) => ui.VirtualListCore(view, area, view.InteractionId);

        public void VirtualList(string id, VirtualListView view, Rect area)
            => ui.VirtualListCore(view, area, ui.Context.ScopedHash(id));

        internal void VirtualListCore(VirtualListView view, Rect area, int baseId)
        {
            if (area.IsEmpty) return;

            var ctx = ui.Context;
            var t = ui.Theme;
            var input = ctx.Input;

            int count = Math.Max(0, view.Count);
            float rowH = view.RowHeight > 0f ? view.RowHeight : 44f;
            float viewportH = area.H;
            view.ViewportHeight = viewportH;
            float contentH = count * rowH;
            float maxScroll = MathF.Max(0f, contentH - viewportH);

            bool hasBar = view.ShowScrollBar && maxScroll > 0.5f;
            float gutter = hasBar && view.ScrollBarOutset <= 0f
                ? t.Metrics.ScrollBarWidth + ScrollBar.Inset * 2f
                : 0f;
            var content = new Rect(area.X, area.Y, MathF.Max(0f, area.W - gutter), area.H);

            bool pointerOver = !ctx.InputOccluded && area.Contains(input.MouseX, input.MouseY);
            float scrollBefore = view.Scroll.Y;
            if (pointerOver) ScrollWheel.Apply(ref view.Scroll, ctx, t);
            if (view.Scroll.Step(t.Motion, ScrollWheel.FrameDelta(ctx), maxScroll, ctx.Now))
                ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
            if (view.Scroll.Y > maxScroll && (view.Scroll.Goal is null || view.Scroll.Goal > maxScroll))
                view.Scroll.JumpTo(maxScroll, maxScroll);

            bool scrolling = MathF.Abs(view.Scroll.Y - scrollBefore) > 0.01f
                || ScrollWheel.RecentlyScrolled(view.Scroll, ctx.Now);
            if (scrolling) ctx.ScrollActive = true;

            if (UiProbe.Enabled)
                ctx.Probe.Scroll(baseId, view.Scroll.Y, maxScroll, viewportH, contentH);

            if (view.ShowScrollBar)
            {
                var bar = ScrollBar.Update(ref ui, baseId,
                    new Rect(area.X, area.Y, area.W + view.ScrollBarOutset, viewportH),
                    ref view.Scroll, maxScroll, viewportH, contentH, pointerOver, ctx.Now);
                ScrollBar.Draw(ref ui, in bar);
            }

            int selectedBefore = view.SelectedIndex;
            if (view.KeyboardNavigation && count > 0 && !scrolling
                && selectedBefore >= 0 && ctx.FocusedId == Interaction.Mix(baseId, selectedBefore))
            {
                int next = selectedBefore;
                if (input.UpPressedKey) next = Math.Clamp(selectedBefore - 1, 0, count - 1);
                else if (input.DownPressedKey) next = Math.Clamp(selectedBefore + 1, 0, count - 1);
                else if (input.HomePressed) next = 0;
                else if (input.EndPressed) next = count - 1;
                if (next != selectedBefore)
                {
                    view.SelectedIndex = next;
                    view.EnsureVisible(next, viewportH);
                    ctx.FocusedId = Interaction.Mix(baseId, next);
                    view.OnSelectionChanged?.Invoke(next);
                }
            }

            int first = 0;
            int last = 0;
            if (count > 0 && viewportH > 0f)
            {
                first = Math.Clamp((int)MathF.Floor(view.Scroll.Y / rowH) - view.Overscan, 0, count);
                last = Math.Clamp((int)MathF.Ceiling((view.Scroll.Y + viewportH) / rowH) + view.Overscan, first, count);
            }
            view.FirstVisible = first;
            view.LastVisible = last;

            if (last <= first) return;

            int tabRow = view.SelectedIndex >= 0 ? view.SelectedIndex : first;
            using (ui.Clip(new Rect(content.X, area.Y, content.W, viewportH)))
            {
                for (int i = first; i < last; i++)
                {
                    float ry = area.Y + i * rowH - view.Scroll.Y;
                    var row = new Rect(content.X, ry, content.W, rowH);
                    int rowId = Interaction.Mix(baseId, i);
                    var st = Interaction.Update(ctx, rowId, row, focusable: true,
                        tabStop: i == tabRow, hoverSuppressed: scrolling);
                    bool selected = i == view.SelectedIndex;
                    var info = new VirtualRowInfo
                    {
                        Index = i,
                        RowId = rowId,
                        Rect = row,
                        Hovered = st.Hovered,
                        Selected = selected,
                        Focused = st.Focused,
                        DoubleClicked = st.DoubleClicked,
                        HoverT = st.HoverT,
                        PressT = st.PressT,
                    };
                    view.RowRenderer?.Invoke(ref ui, in info);

                    if (view.DrawFocusRing && st.Focused)
                        Interaction.DrawFocusRing(ctx, ref ui,
                            new Rect(row.X + 2f, row.Y + 2f, row.W - 4f, row.H - 4f), 6f);

                    if (st.DoubleClicked || st.Activated)
                    {
                        view.SelectedIndex = i;
                        view.OnRowActivated?.Invoke(i);
                        if (!selected) view.OnSelectionChanged?.Invoke(i);
                    }
                    else if (st.Clicked)
                    {
                        view.SelectedIndex = i;
                        view.OnRowClicked?.Invoke(i);
                        if (!selected) view.OnSelectionChanged?.Invoke(i);
                    }
                }
            }
        }
    }
}
