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

    public MenuEntry(string label, Action? action = null, bool enabled = true,
        bool checkable = false, bool isChecked = false, ReadOnlyMemory<MenuEntry> submenu = default)
    {
        Label = label;
        Action = action;
        Enabled = enabled;
        Checked = checkable && isChecked;
        Submenu = submenu;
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
    public int OpenKey;
    public int SelectedIndex = -1;
    public float OpenX, OpenY;

    public void Close()
    {
        OpenKey = 0;
        SelectedIndex = -1;
    }
}
