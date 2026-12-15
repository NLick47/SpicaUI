using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public readonly struct MenuEntry
{
    public readonly string Label;
    public readonly bool Enabled;
    public readonly bool Checked;
    public readonly Action? Action;
    public readonly ReadOnlyMemory<MenuEntry> Submenu;
    public readonly IconId Icon;
    public readonly bool FramedIcon;
    public readonly Color TextColor;
    public readonly Color IconColor;
    public readonly bool Separator;

    public MenuEntry(string label, Action? action = null, bool enabled = true,
        bool checkable = false, bool isChecked = false, ReadOnlyMemory<MenuEntry> submenu = default,
        IconId icon = IconId.None, bool framedIcon = false, Color textColor = default,
        Color iconColor = default, bool separator = false)
    {
        Label = label;
        Action = action;
        Enabled = enabled;
        Checked = checkable && isChecked;
        Submenu = submenu;
        Icon = icon;
        FramedIcon = framedIcon;
        TextColor = textColor;
        IconColor = iconColor;
        Separator = separator;
    }
}

public readonly struct MenuBarItem
{
    public readonly string Label;
    public readonly ReadOnlyMemory<MenuEntry> Entries;

    public MenuBarItem(string label, ReadOnlyMemory<MenuEntry> entries)
    {
        Label = label;
        Entries = entries;
    }
}

public sealed class MenuState
{
    // 父菜单加三层子菜单，再深就不展开了
    public const int MaxDepth = 4;

    public int OpenKey;
    public int SelectedIndex = -1;
    public float OpenX, OpenY;

    // 子菜单逐层状态，下标 0 是第一层子菜单
    public readonly int[] Selected = new int[MaxDepth];
    public readonly int[] Open = new int[MaxDepth];
    public readonly int[] Pending = new int[MaxDepth];
    public readonly double[] PendingAt = new double[MaxDepth];
    public readonly Rect[] Bounds = new Rect[MaxDepth];

    // 菜单开着时收走的焦点，关的时候还回去
    public int SavedFocus;
    public long SeenFrame;
    public long OpenedFrame;

    public MenuState() => Close();

    public void Close()
    {
        OpenKey = 0;
        SelectedIndex = -1;
        Array.Fill(Selected, -1);
        Array.Fill(Open, -1);
        Array.Fill(Pending, -1);
    }
}
