using System;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

internal static partial class Program
{
    private static void MenuChecks()
    {
        Console.WriteLine("[Menu]");

        int copied = 0, subOpened = 0;
        var entries = new MenuEntry[]
        {
            new("复制", () => copied++),
            new("禁用", null, enabled: false),
            new("更多", null, submenu: new MenuEntry[] { new("子项", () => subOpened++) }),
        };
        int menuId = WidgetId.Hash("m");

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        const float W = 800f, H = 300f;
        const float MenuX = 100f, MenuY = 60f;
        float rowH = ctx.Theme.Metrics.ControlHeight * 0.85f;
        float pad = ctx.Theme.Metrics.Padding * 0.5f;
        float RowY(int i) => MenuY + pad + rowH * (i + 0.5f);

        // 测量遍和绘制遍看到的是同一帧输入：菜单开关只能算一次
        ctx.BeginFrame(0, W, H);
        ctx.Input.MouseX = MenuX; ctx.Input.MouseY = MenuY;
        ctx.Input.RightPressed = true;
        var ui = new Ui(ctx);
        ctx.MeasureOnly = true;
        ui.ContextMenu("m", entries);
        ctx.MeasureOnly = false;
        ui.ContextMenu("m", entries);
        Check("right click opens the menu once across measure and draw passes",
            ctx.Menu.OpenKey == menuId, ctx.Menu.OpenKey.ToString());

        // 菜单开着时它是模态的：底下的按钮不悬停、不点击
        ctx.BeginFrame(0.1, W, H);
        ctx.Input.MouseX = 20f; ctx.Input.MouseY = 20f;
        ui = new Ui(ctx);
        bool hovered = false, clicked = false;
        using (ui.Column(8f))
        {
            var st = ui.Button("b", "OK");
            hovered = st.Hovered;
            clicked = st.Clicked;
        }
        Check("open menu blocks hover and clicks on the control beneath", !hovered && !clicked);

        // 点在菜单外：菜单收起，这一下也不穿透到底下的按钮
        ctx.BeginFrame(0.2, W, H);
        ctx.Input.MouseX = 20f; ctx.Input.MouseY = 20f;
        ctx.Input.LeftPressed = true;
        ctx.Input.LeftDown = true;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);
        Check("click outside closes the menu without reaching the control beneath",
            ctx.Menu.OpenKey == 0 && ctx.ActiveId == 0, $"open={ctx.Menu.OpenKey} active={ctx.ActiveId}");

        ctx.BeginFrame(0.3, W, H);
        ctx.Input.MouseX = 20f; ctx.Input.MouseY = 20f;
        ui = new Ui(ctx);
        using (ui.Column(8f)) hovered = ui.Button("b", "OK").Hovered;
        Check("controls respond again after the menu closes", hovered);

        // 键盘归菜单：打开时收走焦点，关掉时还回去
        var ctx2 = new UiContext();
        ctx2.Glyphs = FakeGlyphs.Create();
        int buttonId = WidgetId.Hash("kb");
        ctx2.BeginFrame(0, W, H);
        ctx2.FocusedId = buttonId;
        ctx2.Input.MouseX = MenuX; ctx2.Input.MouseY = MenuY;
        ctx2.Input.RightPressed = true;
        var ui2 = new Ui(ctx2);
        ui2.ContextMenu("m", entries);
        Check("opening the menu takes focus away",
            ctx2.FocusedId == 0 && ctx2.Menu.SavedFocus == buttonId, ctx2.FocusedId.ToString());

        ctx2.BeginFrame(0.1, W, H);
        ctx2.Input.EnterPressed = true;
        ui2 = new Ui(ctx2);
        ui2.ContextMenu("m", entries);
        bool activated = false;
        using (ui2.Column(8f)) activated = ui2.Button("kb", "OK").Activated;
        Check("enter goes to the menu, not the focused control", !activated);

        ctx2.BeginFrame(0.2, W, H);
        ctx2.Input.EscapePressed = true;
        ui2 = new Ui(ctx2);
        ui2.ContextMenu("m", entries);
        Check("escape closes the menu and gives focus back",
            ctx2.Menu.OpenKey == 0 && ctx2.FocusedId == buttonId, $"open={ctx2.Menu.OpenKey} focus={ctx2.FocusedId}");

        // 子菜单：点一下展开，鼠标进去后保持，点子项只执行一次
        ctx.BeginFrame(0.4, W, H);
        ctx.Input.MouseX = MenuX; ctx.Input.MouseY = MenuY;
        ctx.Input.RightPressed = true;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);

        ctx.BeginFrame(0.5, W, H);
        ctx.Input.MouseX = MenuX + 80f; ctx.Input.MouseY = RowY(2);
        ctx.Input.LeftPressed = true;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);
        Check("clicking a submenu row opens the submenu", ctx.Menu.Open[0] == 2, ctx.Menu.Open[0].ToString());

        float subX = MenuX + 160f - pad - 4f + 40f;
        float subRowY = MenuY + pad + rowH * 2f + pad + rowH * 0.5f;
        ctx.BeginFrame(0.6, W, H);
        ctx.Input.MouseX = subX; ctx.Input.MouseY = subRowY;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);
        Check("submenu stays open while the pointer is inside it",
            ctx.Menu.Open[0] == 2 && ctx.Overlays.Count == 2, $"open={ctx.Menu.Open[0]} overlays={ctx.Overlays.Count}");

        ctx.BeginFrame(0.7, W, H);
        ctx.Input.MouseX = subX; ctx.Input.MouseY = subRowY;
        ctx.Input.LeftPressed = true;
        ui = new Ui(ctx);
        bool consumed = ui.ContextMenu("m", entries);
        Check("submenu item runs once and closes the menu",
            consumed && subOpened == 1 && ctx.Menu.OpenKey == 0, $"consumed={consumed} ran={subOpened}");

        // 拥有者不画了（换了页面之类），菜单不能留着
        ctx.BeginFrame(0.8, W, H);
        ctx.Input.MouseX = MenuX; ctx.Input.MouseY = MenuY;
        ctx.Input.RightPressed = true;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);
        ctx.BeginFrame(0.9, W, H);
        ctx.BeginFrame(1.0, W, H);
        Check("menu closes when its owner stops being drawn", ctx.Menu.OpenKey == 0, ctx.Menu.OpenKey.ToString());

        // 窗口失焦：平台层在事件泵里置位，下一帧开头被读到
        ctx.BeginFrame(1.1, W, H);
        ctx.Input.MouseX = MenuX; ctx.Input.MouseY = MenuY;
        ctx.Input.RightPressed = true;
        ui = new Ui(ctx);
        ui.ContextMenu("m", entries);
        ctx.Input.FocusLost = true;
        ctx.BeginFrame(1.2, W, H);
        Check("menu closes when the window loses focus", ctx.Menu.OpenKey == 0, ctx.Menu.OpenKey.ToString());

        // 菜单栏：按下即展开，菜单开着时按另一个标题直接切换
        var bar = new MenuBarItem[] { new("文件", entries), new("编辑", entries) };
        var ctx3 = new UiContext();
        ctx3.Glyphs = FakeGlyphs.Create();
        ctx3.BeginFrame(0, W, H);
        var ui3 = new Ui(ctx3);
        float w0 = ui3.MeasureText("文件") + ctx3.Theme.Metrics.PaddingX * 2f;

        ctx3.BeginFrame(0.1, W, H);
        ctx3.Input.MouseX = w0 + 5f; ctx3.Input.MouseY = 10f;
        ctx3.Input.LeftPressed = true;
        ctx3.Input.LeftDown = true;
        ui3 = new Ui(ctx3);
        ui3.MenuBar("bar", bar);
        Check("menu bar opens its menu on press",
            ctx3.Menu.OpenKey == (WidgetId.Hash("bar") ^ 6151), ctx3.Menu.OpenKey.ToString());

        ctx3.BeginFrame(0.2, W, H);
        ctx3.Input.LeftDown = false;
        ctx3.Input.LeftReleased = true;
        ui3 = new Ui(ctx3);
        ui3.MenuBar("bar", bar);

        ctx3.BeginFrame(0.3, W, H);
        ctx3.Input.MouseX = 5f; ctx3.Input.MouseY = 10f;
        ctx3.Input.LeftPressed = true;
        ui3 = new Ui(ctx3);
        ui3.MenuBar("bar", bar);
        Check("menu bar switches menus while one is open",
            ctx3.Menu.OpenKey == WidgetId.Hash("bar") && ctx3.Overlays.Count == 1,
            $"open={ctx3.Menu.OpenKey} overlays={ctx3.Overlays.Count}");

        // 切换菜单不能丢掉第一次收走的焦点
        var ctx4 = new UiContext();
        ctx4.Glyphs = FakeGlyphs.Create();
        int focusId = WidgetId.Hash("focus");
        ctx4.BeginFrame(0, W, H);
        ctx4.FocusedId = focusId;
        ctx4.Input.MouseX = MenuX; ctx4.Input.MouseY = MenuY;
        ctx4.Input.RightPressed = true;
        var ui4 = new Ui(ctx4);
        ui4.ContextMenu("m1", entries);
        Check("first menu saves focus", ctx4.Menu.SavedFocus == focusId && ctx4.FocusedId == 0);

        ctx4.BeginFrame(0.1, W, H);
        ctx4.Input.MouseX = MenuX; ctx4.Input.MouseY = MenuY;
        ctx4.Input.RightPressed = true;
        ui4 = new Ui(ctx4);
        ui4.ContextMenu("m2", entries);
        Check("switching menus keeps the original saved focus",
            ctx4.Menu.OpenKey == WidgetId.Hash("m2") && ctx4.Menu.SavedFocus == focusId && ctx4.FocusedId == 0,
            $"open={ctx4.Menu.OpenKey} saved={ctx4.Menu.SavedFocus} focus={ctx4.FocusedId}");

        ctx4.BeginFrame(0.2, W, H);
        ctx4.Input.EscapePressed = true;
        ui4 = new Ui(ctx4);
        ui4.ContextMenu("m2", entries);
        Check("closing after a menu switch restores focus", ctx4.FocusedId == focusId,
            ctx4.FocusedId.ToString());

        // 子菜单打开时方向键只作用于最深层菜单
        var menuEntries = new MenuEntry[]
        {
            new("更多", null, submenu: new MenuEntry[] { new("一", null), new("二", null) }),
            new("其它", null),
        };
        var ctx5 = new UiContext();
        ctx5.Glyphs = FakeGlyphs.Create();
        ctx5.BeginFrame(0, W, H);
        ctx5.Input.MouseX = MenuX; ctx5.Input.MouseY = MenuY;
        ctx5.Input.RightPressed = true;
        var ui5 = new Ui(ctx5);
        ui5.ContextMenu("deep", menuEntries);

        ctx5.BeginFrame(0.1, W, H);
        ctx5.Input.MouseX = MenuX + 80f; ctx5.Input.MouseY = RowY(0);
        ctx5.Input.LeftPressed = true;
        ui5 = new Ui(ctx5);
        ui5.ContextMenu("deep", menuEntries);
        Check("submenu opens from its row", ctx5.Menu.Open[0] == 0 && ctx5.Menu.SelectedIndex == 0,
            $"open={ctx5.Menu.Open[0]} selected={ctx5.Menu.SelectedIndex}");

        ctx5.BeginFrame(0.2, W, H);
        ctx5.Input.MouseX = MenuX + 160f - pad - 4f + 40f;
        ctx5.Input.MouseY = MenuY + pad + rowH * 0.5f;
        ctx5.Input.DownPressedKey = true;
        ctx5.Input.AnyKeyPressed = true;
        ui5 = new Ui(ctx5);
        ui5.ContextMenu("deep", menuEntries);
        Check("nested submenu keeps arrow keys on the deepest level",
            ctx5.Menu.SelectedIndex == 0 && ctx5.Menu.Selected[0] >= 0,
            $"root={ctx5.Menu.SelectedIndex} child={ctx5.Menu.Selected[0]}");
    }
}
