using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class TableWidgets
{
    extension(ref Ui ui)
    {
        public void Table(TableView view, Rect area)
        {
            if (area.IsEmpty) return;

            var ctx = ui.Context;
            var t = ui.Theme;
            ref readonly var skin = ref ctx.Styles.Table();

            int rowCount = view.RowCount;
            float rowH = view.RowHeight > 0f ? view.RowHeight : 44f;
            float headerH = view.HeaderHeight > 0f ? view.HeaderHeight : 0f;

            bool hasHeader = headerH > 0f && view.Columns.Length > 0;
            bool sticky = hasHeader && view.StickyHeader;
            float headerOffset = hasHeader ? headerH : 0f;

            float viewportTop = sticky ? area.Y + headerOffset : area.Y;
            // 底下一截照画但不算可视高度，否则最后一行滚不上来
            float viewportH = area.Bottom - viewportTop - view.BottomInset;
            if (viewportH <= 0f) return;

            float contentH = view.ContentHeight + (!sticky ? headerOffset : 0f);
            float maxScroll = MathF.Max(0f, contentH - viewportH);
            float rowTop = area.Y + headerOffset;
            var input = ctx.Input;

            // 滚动条占右边缘一条，列和行都收进来，最右列不会压在滚动条下面；
            // 滚动条探到页面留白里时（ScrollBarOutset），表格里就不用再让了
            bool hasBar = view.ShowScrollBar && maxScroll > 0.5f;
            float gutter = hasBar && view.ScrollBarOutset <= 0f
                ? t.Metrics.ScrollBarWidth + ScrollBar.Inset * 2f
                : 0f;
            var content = new Rect(area.X, area.Y, MathF.Max(0f, area.W - gutter), area.H);

            bool pointerOver = !ctx.InputOccluded && area.Contains(input.MouseX, input.MouseY);
            float scrollAtFrameStart = view.Scroll.Y;
            if (pointerOver) ScrollWheel.Apply(ref view.Scroll, ctx, t);
            if (view.Scroll.Step(t.Motion, ScrollWheel.FrameDelta(ctx), maxScroll, ctx.Now))
                ctx.RequestWakeAt(ctx.Now + 1.0 / 120.0);
            if (UiProbe.Enabled)
                ctx.Probe.Scroll(view.InteractionId, view.Scroll.Y, maxScroll, viewportH, contentH);

            view.LayoutColumns(content, rowTop - view.Scroll.Y);

            // 滚动条先处理输入，否则 thumb 会被整行捕获
            var scrollbar = view.ShowScrollBar
                ? ScrollBar.Update(ref ui, view.InteractionId,
                    new Rect(area.X, viewportTop, area.W + view.ScrollBarOutset, viewportH),
                    ref view.Scroll, maxScroll, viewportH, contentH, pointerOver, ctx.Now)
                : default;

            // 滚动中的行不认悬停：否则滑到指针底下的那一行会亮出爱心/下一首。
            // 慢速滚动的事件有空档帧，冷却期内仍算滚动中，避免悬停逐帧闪。
            bool scrolling = MathF.Abs(view.Scroll.Y - scrollAtFrameStart) > 0.01f
                || ScrollWheel.RecentlyScrolled(view.Scroll, ctx.Now);
            if (scrolling) ctx.ScrollActive = true;

            // 只认帧首焦点行，否则一次按键会跳好几行
            int focusedBefore = ctx.FocusedId;

            if (hasHeader && sticky)
            {
                DrawTableHeader(ref ui, view, new Rect(content.X, area.Y, content.W, headerH));
                ui.Hairline(content.X, area.Y + headerH, content.W, false,
                    view.DividerColor ?? skin.Divider.Normal);
            }

            int first = Math.Max(0, (int)(view.Scroll.Y / rowH));
            int last = Math.Min(rowCount, first + (int)MathF.Ceiling(viewportH / rowH) + 1);

            using (ui.Clip(new Rect(content.X, viewportTop, content.W, viewportH)))
            {
                for (int i = first; i < last; i++)
                {
                    float ry = rowTop + i * rowH - view.Scroll.Y;
                    var row = new Rect(content.X, ry, content.W, rowH);
                    int rowId = Interaction.Mix(view.InteractionId, i);

                    int tabRow = view.SelectedRow >= 0 ? view.SelectedRow : first;
                    var rowState = Interaction.Update(ctx, rowId, row, focusable: true,
                        tabStop: i == tabRow, hoverSuppressed: scrolling);
                    bool selected = i == view.SelectedRow;
                    bool active = i == view.ActiveRow;

                    var selectedColor = view.SelectedBackground ?? skin.Row.Selected.Fill;
                    var hoverColor = view.HoverBackground ?? skin.Row.Hover.Fill;
                    var rowFill = selected
                        ? Color.Lerp(selectedColor, hoverColor, rowState.HoverT * 0.55f)
                        : Color.Lerp(Color.Transparent, hoverColor, rowState.HoverT);
                    if (rowState.PressT > 0f)
                        rowFill = Color.Lerp(rowFill, selectedColor, rowState.PressT * 0.65f);

                    if (rowFill.A > 0)
                    {
                        ui.Box(row, new BoxStyle
                        {
                            Fill = rowFill,
                            Border = Color.Transparent,
                            BorderWidth = 0f,
                            Radius = 0f,
                            Padding = 0f,
                        });
                    }

                    if (view.RowSeparators && i > 0)
                    {
                        ui.Hairline(content.X, row.Y, content.W, false,
                            view.DividerColor ?? skin.Divider.Normal);
                    }

                    if (view.RowRenderer is { } render)
                    {
                        var info = new TableRowInfo
                        {
                            Index = i,
                            Row = row,
                            Hovered = rowState.Hovered,
                            Selected = selected,
                            Active = active,
                            DoubleClicked = rowState.DoubleClicked,
                            HoverT = rowState.HoverT,
                            PressT = rowState.PressT,
                            VisibleIndex = i - first,
                        };
                        render(ref ui, view, in info);
                    }

                    if (rowState.Focused)
                        Interaction.DrawFocusRing(ctx, ref ui,
                            new Rect(row.X + 2f, row.Y + 2f, row.W - 4f, row.H - 4f), 6f);

                    if (rowState.Clicked || rowState.Activated)
                    {
                        view.SelectedRow = i;
                        view.OnRowClicked?.Invoke(i);
                    }

                    if (focusedBefore == rowId && (input.UpPressedKey || input.DownPressedKey))
                    {
                        int next = Math.Clamp(i + (input.DownPressedKey ? 1 : -1), 0, rowCount - 1);
                        if (next != i)
                        {
                            view.SelectedRow = next;
                            view.EnsureVisible(next, viewportH);
                            ctx.FocusedId = Interaction.Mix(view.InteractionId, next);
                        }
                    }
                }
            }

            if (hasHeader && !sticky)
            {
                float headerY = area.Y - view.Scroll.Y;
                if (headerY + headerH > area.Y && headerY < area.Bottom)
                {
                    DrawTableHeader(ref ui, view, new Rect(content.X, headerY, content.W, headerH));
                }
            }

            ScrollBar.Draw(ref ui, in scrollbar);
        }

        private static void DrawTableHeader(ref Ui view, TableView table, Rect header)
        {
            var scale = view.Theme.TypeScale;
            var style = table.HeaderTextStyle ?? view.Context.Styles.Table().Header.Normal;

            var cols = table.Columns;
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                var cr = table.ColumnRect(i);
                if (cr.W <= 0f) continue;

                var pad = c.Padding * 0.5f;
                var cell = new Rect(cr.X + pad, header.Y, cr.W - pad * 2f, header.H);

                float align = c.Align switch
                {
                    TableAlign.Center => 0.5f,
                    TableAlign.Right => 1f,
                    _ => 0f,
                };

                view.Text(c.Header ?? "", cell, style with { AlignX = align });
            }
        }
    }
}
