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
            int wid = WidgetId.Hash(id);
            var ms = ctx.Menu;

            if (ctx.Input.RightPressed)
            {
                if (ms.OpenKey == wid) { ms.Close(); return false; }
                ms.OpenKey = wid;
                ms.SelectedIndex = -1;
                ms.OpenX = Math.Clamp(ctx.Input.MouseX, 0f, ctx.ViewportW - 180f);
                ms.OpenY = Math.Clamp(ctx.Input.MouseY, 0f, ctx.ViewportH - 120f);
            }
            if (ms.OpenKey != wid)
            {
                ctx.Values.Set(wid, 0f);
                return false;
            }

            return MenuCore.Draw(ref ui, wid, entries, ms.OpenX, ms.OpenY, ref ms.SelectedIndex);
        }

        public void MenuBar(string id, ReadOnlySpan<MenuBarItem> items)
        {
            var ctx = ui.Context;
            int barKey = WidgetId.Hash(id);
            var ms = ctx.Menu;
            var m = ui.Theme.Metrics;
            float x = 0f;

            for (int i = 0; i < items.Length; i++)
            {
                float w = ui.MeasureText(items[i].Label) + m.PaddingX * 2f;
                var r = new Rect(x, 0f, w, m.ControlHeight);
                int itemKey = barKey ^ (i * 6151);
                var st = Interaction.Update(ctx, itemKey, r, focusable: false);
                bool open = ms.OpenKey == itemKey;

                if (st.Clicked)
                {
                    if (open) ms.Close();
                    else
                    {
                        ms.OpenKey = itemKey;
                        ms.SelectedIndex = -1;
                        ms.OpenX = r.X;
                        ms.OpenY = r.Bottom;
                    }
                }

                var bar = ctx.Styles.Menu();
                if (st.Hovered || open)
                    ui.Fill(r, open ? bar.Item.Selected.Fill : bar.Item.Hover.Fill);
                ui.Text(items[i].Label, r, (open ? bar.Label.Selected : bar.Label.Normal)
                    with { AlignX = 0.5f, AlignY = 0.5f });

                if (open)
                    MenuCore.Draw(ref ui, itemKey, items[i].Entries, r.X, r.Bottom, ref ms.SelectedIndex);
                else
                    ctx.Values.Set(itemKey, 0f);

                x += w;
            }
        }
    }
}

// 静态 helper 避免扩展块里 ui 参数名冲突 CS9290
internal static class MenuCore
{
    internal static bool Draw(ref Ui view, int key, ReadOnlyMemory<MenuEntry> entries,
        float x, float y, ref int selectedIndex)
    {
        var ctx = view.Context;
        var ms = ctx.Menu;
        var t = view.Theme;
        var m = t.Metrics;
        var span = entries.Span;

        float rowH = m.ControlHeight * 0.85f;
        float w = 160f, h = rowH * span.Length + m.Padding;
        x = Math.Clamp(x, 0f, Math.Max(0f, ctx.ViewportW - w - 2f));
        y = Math.Clamp(y, 0f, Math.Max(0f, ctx.ViewportH - h - 2f));

        var bounds = new Rect(x, y, w, h);
        ref var item = ref ctx.Overlays.Push();
        item.Kind = OverlayKind.Menu;
        item.Variant = ctx.CurrentVariant;
        item.Bounds = bounds;
        item.Key = key;
        item.Entries = entries;
        item.Selected = selectedIndex;

        if (ctx.Input.UpPressedKey || ctx.Input.DownPressedKey)
        {
            int delta = ctx.Input.DownPressedKey ? 1 : -1;
            for (int n = 0; n <= span.Length; n++)
            {
                selectedIndex += delta;
                if (selectedIndex < 0) selectedIndex = span.Length - 1;
                if (selectedIndex >= span.Length) selectedIndex = 0;
                if (selectedIndex >= 0 && selectedIndex < span.Length && span[selectedIndex].Enabled) break;
            }
            item.Selected = selectedIndex;
            ctx.RequestWake(ctx.Now + 1.0 / 60.0);
        }

        if (ctx.Input.EscapePressed) { ms.Close(); return false; }

        bool consumed = false;
        if (ctx.Input.EnterPressed && selectedIndex >= 0 && selectedIndex < span.Length)
        {
            var e = span[selectedIndex];
            if (e.Enabled && e.Action is not null) { e.Action(); ms.Close(); return true; }
        }

        for (int i = 0; i < span.Length; i++)
        {
            var er = new Rect(x + m.Padding * 0.5f, y + m.Padding * 0.5f + rowH * i,
                w - m.Padding, rowH);
            if (!er.Contains(ctx.Input.MouseX, ctx.Input.MouseY)) continue;
            selectedIndex = i;
            item.Selected = i;

            var e = span[i];
            if (e.Enabled && ctx.Input.LeftPressed)
            {
                if (!e.Submenu.IsEmpty)
                {
                    consumed |= Draw(ref view, key, e.Submenu, er.Right - 4f, er.Y, ref selectedIndex);
                }
                else
                {
                    e.Action?.Invoke();
                    ms.Close();
                    consumed = true;
                }
            }
            break;
        }

        if (ctx.Input.LeftPressed && !bounds.Contains(ctx.Input.MouseX, ctx.Input.MouseY))
            ms.Close();

        return consumed;
    }
}
