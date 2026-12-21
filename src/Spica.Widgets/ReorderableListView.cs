using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

public struct ReorderRowInfo
{
    public int Index;
    public int RowId;
    public Rect Rect;
    public bool Hovered;
    public bool Selected;
    public bool Focused;
    public bool Dragging;
    public float HoverT;
    public float PressT;
}

public delegate void ReorderRowRenderer(ref Ui ui, in ReorderRowInfo row);

public sealed class ReorderableListView
{
    public int Count { get; set; }
    public float RowHeight { get; set; } = 48f;
    public int Overscan { get; set; } = 4;
    public int SelectedIndex { get; set; } = -1;
    public ScrollState Scroll;
    public bool ShowScrollBar { get; set; } = true;
    public float ScrollBarOutset { get; set; }
    public bool KeyboardNavigation { get; set; } = true;
    public bool DrawFocusRing { get; set; } = true;
    public float DragThreshold { get; set; } = 4f;
    public bool AutoScroll { get; set; } = true;
    public float AutoScrollMargin { get; set; } = 28f;
    public float AutoScrollSpeed { get; set; } = 420f;
    public int InteractionId { get; set; } = unchecked((int)0x52454F52);
    public ReorderRowRenderer? RowRenderer { get; set; }
    public Action<int>? OnRowClicked { get; set; }
    public Action<int>? OnSelectionChanged { get; set; }
    public Action<int, int>? OnMove { get; set; }

    public int FirstVisible { get; internal set; }
    public int LastVisible { get; internal set; }
    public float ViewportHeight { get; internal set; }
    public int DragIndex { get; internal set; } = -1;
    public int DropIndex { get; internal set; } = -1;
    public int InsertIndex { get; internal set; } = -1;
    public bool IsDragging { get; internal set; }

    internal float DragStartY;
    internal float DragGrabOffset;

    public float ContentHeight => Count * EffectiveRowHeight;

    private float EffectiveRowHeight => RowHeight > 0f ? RowHeight : 48f;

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

    internal void ResetDrag()
    {
        DragIndex = -1;
        DropIndex = -1;
        InsertIndex = -1;
        IsDragging = false;
    }
}

public static class ReorderableListViewWidgets
{
    extension(ref Ui ui)
    {
        public void ReorderableList(ReorderableListView view, Rect area)
            => ui.ReorderableListCore(view, area, view.InteractionId);

        public void ReorderableList(string id, ReorderableListView view, Rect area)
            => ui.ReorderableListCore(view, area, ui.Context.ScopedHash(id));

        internal void ReorderableListCore(ReorderableListView view, Rect area, int baseId)
        {
            if (area.IsEmpty) return;

            var ctx = ui.Context;
            var t = ui.Theme;
            var input = ctx.Input;

            int count = Math.Max(0, view.Count);
            float rowH = view.RowHeight > 0f ? view.RowHeight : 48f;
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
            if (pointerOver && view.DragIndex < 0) ScrollWheel.Apply(ref view.Scroll, ctx, t);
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
            if (view.KeyboardNavigation && count > 0 && !scrolling && view.DragIndex < 0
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

            int tabRow = view.SelectedIndex >= 0 ? view.SelectedIndex : first;
            if (last > first)
            {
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
                        var info = new ReorderRowInfo
                        {
                            Index = i,
                            RowId = rowId,
                            Rect = row,
                            Hovered = st.Hovered,
                            Selected = selected,
                            Focused = st.Focused,
                            Dragging = view.DragIndex == i && view.IsDragging,
                            HoverT = st.HoverT,
                            PressT = st.PressT,
                        };
                        view.RowRenderer?.Invoke(ref ui, in info);

                        if (view.DrawFocusRing && st.Focused)
                            Interaction.DrawFocusRing(ctx, ref ui,
                                new Rect(row.X + 2f, row.Y + 2f, row.W - 4f, row.H - 4f), 6f);

                        if (st.Held && view.DragIndex < 0 && count > 0)
                        {
                            view.DragIndex = i;
                            view.DragStartY = input.MouseY;
                            view.DragGrabOffset = input.MouseY - row.Y;
                        }
                    }

                    if (view.DragIndex >= 0 && input.EscapePressed)
                    {
                        view.ResetDrag();
                        ctx.FocusedId = 0;
                    }

                    if (view.DragIndex >= 0 && input.LeftDown)
                    {
                        if (!view.IsDragging
                            && MathF.Abs(input.MouseY - view.DragStartY) >= view.DragThreshold)
                            view.IsDragging = true;

                        if (view.IsDragging && view.AutoScroll)
                        {
                            float dt = Math.Clamp((float)(ctx.Now - ctx.PrevNow), 0f, 0.05f);
                            float edgeTop = area.Y + view.AutoScrollMargin;
                            float edgeBottom = area.Bottom - view.AutoScrollMargin;
                            if (input.MouseY < edgeTop)
                            {
                                float delta = -view.AutoScrollSpeed * dt;
                                view.Scroll.JumpTo(view.Scroll.Y + delta, maxScroll);
                            }
                            else if (input.MouseY > edgeBottom)
                            {
                                float delta = view.AutoScrollSpeed * dt;
                                view.Scroll.JumpTo(view.Scroll.Y + delta, maxScroll);
                            }
                        }

                        if (view.DragIndex >= count)
                        {
                            view.ResetDrag();
                        }
                        else if (view.IsDragging)
                        {
                            float contentY = input.MouseY - area.Y + view.Scroll.Y;
                            int insert = Math.Clamp((int)MathF.Round(contentY / rowH), 0, count);
                            view.InsertIndex = insert;
                            int target = insert > view.DragIndex ? insert - 1 : insert;
                            view.DropIndex = Math.Clamp(target, 0, Math.Max(0, count - 1));

                            float markerY = area.Y + insert * rowH - view.Scroll.Y;
                            ui.Fill(new Rect(content.X + 4f, markerY - 1f, MathF.Max(0f, content.W - 8f), 2f),
                                t.Palette.Accent);
                        }
                    }
                    else if (view.DragIndex >= 0)
                    {
                        int from = view.DragIndex;
                        bool moved = view.IsDragging && view.DropIndex >= 0 && view.DropIndex != from
                                     && from < count && view.DropIndex < count;
                        int to = moved ? view.DropIndex : from;
                        bool wasDragging = view.IsDragging;
                        view.ResetDrag();
                        if (moved) view.OnMove?.Invoke(from, to);
                        else if (!wasDragging && from < count)
                        {
                            view.SelectedIndex = from;
                            view.OnRowClicked?.Invoke(from);
                        }
                    }
                }
            }
            else if (view.DragIndex >= 0 && !input.LeftDown)
            {
                view.ResetDrag();
            }
        }
    }
}
