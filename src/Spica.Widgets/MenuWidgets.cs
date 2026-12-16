using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class MenuWidgets
{
    extension(ref Ui ui)
    {
        public bool ContextMenu(string id, ReadOnlyMemory<MenuEntry> entries)
        {
            var ctx = ui.Context;
            // 测量遍不碰输入：否则一次右键在测量和绘制里各算一次，菜单刚开就关
            if (ctx.MeasureOnly) return false;

            int wid = WidgetId.Hash(id);
            var ms = ctx.Menu;

            if (ctx.Input.RightPressed && ms.OpenedFrame != ctx.FrameIndex
                && (ctx.HitClip is not { } clip || clip.Contains(ctx.Input.MouseX, ctx.Input.MouseY)))
            {
                if (ms.OpenKey == wid) MenuCore.Close(ctx);
                else MenuCore.Open(ctx, wid, ctx.Input.MouseX, ctx.Input.MouseY);
            }
            if (ms.OpenKey != wid)
            {
                ctx.Values.Set(wid, 0f);
                return false;
            }

            ms.SeenFrame = ctx.FrameIndex;
            return MenuCore.Draw(ref ui, wid, entries, ms.OpenX, ms.OpenY, 0, MenuCore.InputLevel(ms));
        }

        public void MenuBar(string id, ReadOnlySpan<MenuBarItem> items)
        {
            var ctx = ui.Context;
            int barKey = WidgetId.Hash(id);
            var ms = ctx.Menu;
            var m = ui.Theme.Metrics;
            ref readonly var bar = ref ctx.Styles.Menu();
            float x = 0f;
            int openIndex = -1;
            float openX = 0f;

            for (int i = 0; i < items.Length; i++)
            {
                float w = ui.MeasureText(items[i].Label) + m.PaddingX * 2f;
                var r = new Rect(x, 0f, w, m.ControlHeight);
                int itemKey = barKey ^ (i * 6151);
                // 菜单开着时菜单栏仍然可点，才能切换和收起
                var st = Interaction.Update(ctx, itemKey, r, focusable: false, menuExempt: true);
                bool open = ms.OpenKey == itemKey;

                // 按下即响应：展开、收起、切换都在按下这一帧完成
                if (st.Held && ctx.Input.LeftPressed)
                {
                    if (open) { MenuCore.Close(ctx); open = false; }
                    else { MenuCore.Open(ctx, itemKey, r.X, r.Bottom); open = true; }
                }

                if (st.Hovered || open)
                    ui.Fill(r, open ? bar.Item.Selected.Fill : bar.Item.Hover.Fill);
                ui.Text(items[i].Label, r, (open ? bar.Label.Selected : bar.Label.Normal)
                    with { AlignX = 0.5f, AlignY = 0.5f });

                if (open) { openIndex = i; openX = r.X; }
                else ctx.Values.Set(itemKey, 0f);

                x += w;
            }

            // 展开的那一项最后画：排在前面的标题可能刚把菜单切走
            if (openIndex >= 0)
            {
                ms.SeenFrame = ctx.FrameIndex;
                MenuCore.Draw(ref ui, barKey ^ (openIndex * 6151), items[openIndex].Entries,
                    openX, m.ControlHeight, 0, MenuCore.InputLevel(ms));
            }
        }
    }
}

// 静态 helper 避免扩展块里 ui 参数名冲突 CS9290
internal static class MenuCore
{
    // 悬停多久展开子菜单，免得鼠标扫过就闪一下
    private const double SubmenuDelay = 0.15;

    internal static void Open(UiContext ctx, int key, float x, float y)
    {
        var ms = ctx.Menu;
        int savedFocus = ms.OpenKey != 0 ? ms.SavedFocus : ctx.FocusedId;
        ms.Close();
        ms.OpenKey = key;
        ms.OpenX = x;
        ms.OpenY = y;
        ms.OpenedFrame = ctx.FrameIndex;
        // 菜单开着时键盘归菜单：先收走焦点，关的时候还回去
        ms.SavedFocus = savedFocus;
        ctx.FocusedId = 0;
    }

    internal static int InputLevel(MenuState ms)
    {
        int level = 0;
        while (level < MenuState.MaxDepth - 1 && ms.Open[level] >= 0) level++;
        return level;
    }

    internal static void Close(UiContext ctx)
    {
        var ms = ctx.Menu;
        ms.Close();
        if (ms.SavedFocus != 0)
        {
            ctx.FocusedId = ms.SavedFocus;
            ms.SavedFocus = 0;
        }
    }

    internal static bool Draw(ref Ui view, int key, ReadOnlyMemory<MenuEntry> entries,
        float x, float y, int level, int inputLevel)
    {
        var ctx = view.Context;
        if (ctx.MeasureOnly) return false;

        var ms = ctx.Menu;
        var m = view.Theme.Metrics;
        var span = entries.Span;

        float rowH = m.ControlHeight * 0.85f;
        float pad = m.Padding * 0.5f;
        float w = 160f, h = rowH * span.Length + m.Padding;
        x = Math.Clamp(x, 0f, Math.Max(0f, ctx.ViewportW - w - 2f));
        y = Math.Clamp(y, 0f, Math.Max(0f, ctx.ViewportH - h - 2f));
        var bounds = new Rect(x, y, w, h);

        ref int selected = ref level == 0 ? ref ms.SelectedIndex : ref ms.Selected[level - 1];

        if (ctx.Input.EscapePressed) { Close(ctx); return false; }

        ref var item = ref ctx.Overlays.Push();
        item.Kind = OverlayKind.Menu;
        item.Variant = ctx.CurrentVariant;
        item.Bounds = bounds;
        // 每一层子菜单用独立的动画键，否则子项的悬停动画会串到父菜单同下标的行上
        item.Key = level == 0 ? key : Interaction.Mix(key, 4096 + level);
        item.Depth = level;
        item.Entries = entries;
        item.Selected = selected;

        float mx = ctx.Input.MouseX, my = ctx.Input.MouseY;
        int hovered = -1;
        if (bounds.Contains(mx, my))
        {
            for (int i = 0; i < span.Length; i++)
                if (RowRect(bounds, pad, rowH, i).Contains(mx, my)) { hovered = i; break; }
        }

        // 上下键跳过禁用项；回车执行，或展开子菜单
        if (level == inputLevel && (ctx.Input.UpPressedKey || ctx.Input.DownPressedKey))
        {
            int delta = ctx.Input.DownPressedKey ? 1 : -1;
            for (int n = 0; n <= span.Length; n++)
            {
                selected += delta;
                if (selected < 0) selected = span.Length - 1;
                if (selected >= span.Length) selected = 0;
                if (selected >= 0 && selected < span.Length && span[selected].Enabled) break;
            }
            ctx.RequestWake(ctx.Now + 1.0 / 60.0);
        }
        if (level == inputLevel && ctx.Input.EnterPressed && selected >= 0 && selected < span.Length)
        {
            var e = span[selected];
            if (e.Enabled && !e.Submenu.IsEmpty && level < MenuState.MaxDepth - 1)
                SetOpen(ms, level, selected);
            else if (e.Enabled && e.Action is not null)
            {
                e.Action();
                Close(ctx);
                return true;
            }
        }
        if (hovered >= 0) selected = hovered;
        item.Selected = selected;

        bool consumed = false;

        // 子菜单：点击立即展开，悬停一小会儿展开，鼠标在子菜单里时保持
        if (level < MenuState.MaxDepth - 1)
        {
            int current = ms.Open[level];
            int want = hovered >= 0 && span[hovered].Enabled && !span[hovered].Submenu.IsEmpty
                ? hovered : -1;
            bool inSub = current >= 0 && ms.Bounds[level].Contains(mx, my);

            if (want >= 0 && (want == current || ctx.Input.LeftPressed))
                SetOpen(ms, level, want);
            else if (want >= 0)
            {
                if (ms.Pending[level] != want)
                {
                    ms.Pending[level] = want;
                    ms.PendingAt[level] = ctx.Now;
                }
                if (ctx.Now - ms.PendingAt[level] >= SubmenuDelay) SetOpen(ms, level, want);
                else ctx.RequestWake(ms.PendingAt[level] + SubmenuDelay);
            }
            else if (!inSub)
                SetOpen(ms, level, -1);

            int open = ms.Open[level];
            if (open >= 0 && open < span.Length)
            {
                var er = RowRect(bounds, pad, rowH, open);
                var sub = span[open].Submenu;
                float subH = rowH * sub.Length + m.Padding;
                float sx = Math.Clamp(er.Right - 4f, 0f, Math.Max(0f, ctx.ViewportW - w - 2f));
                float sy = Math.Clamp(er.Y, 0f, Math.Max(0f, ctx.ViewportH - subH - 2f));
                ms.Bounds[level] = new Rect(sx, sy, w, subH);
                consumed |= Draw(ref view, key, sub, sx, sy, level + 1, inputLevel);
            }
        }

        // 点在菜单里：可用的普通项执行后收起，子菜单项保持展开，禁用项什么都不做
        if (hovered >= 0 && ctx.Input.LeftPressed)
        {
            var e = span[hovered];
            if (e.Enabled && e.Submenu.IsEmpty)
            {
                e.Action?.Invoke();
                Close(ctx);
                return true;
            }
        }

        // 点在所有菜单之外才收起；打开菜单的那一下不算，子菜单已经处理掉的点击也不算
        if (level == 0 && !consumed && ctx.Input.LeftPressed && ms.OpenedFrame != ctx.FrameIndex
            && !bounds.Contains(mx, my) && !InSubmenus(ms, mx, my))
        {
            Close(ctx);
            return false;
        }

        return consumed;
    }

    // 换了一行展开，更深层的状态全部作废
    private static void SetOpen(MenuState ms, int level, int row)
    {
        if (ms.Open[level] == row) return;
        ms.Open[level] = row;
        ms.Pending[level] = -1;
        for (int d = level + 1; d < MenuState.MaxDepth; d++)
        {
            ms.Open[d] = -1;
            ms.Pending[d] = -1;
            ms.Selected[d - 1] = -1;
        }
    }

    private static bool InSubmenus(MenuState ms, float mx, float my)
    {
        for (int d = 0; d < MenuState.MaxDepth; d++)
            if (ms.Open[d] >= 0 && ms.Bounds[d].Contains(mx, my)) return true;
        return false;
    }

    private static Rect RowRect(in Rect bounds, float pad, float rowH, int i)
        => new(bounds.X + pad, bounds.Y + pad + rowH * i, bounds.W - pad * 2f, rowH);
}
