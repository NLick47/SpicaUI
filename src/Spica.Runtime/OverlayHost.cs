using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Spica.Runtime;

public enum OverlaySlotKind
{
    Dialog = 1,
    Popover = 2,
    PopupMenu = 3,
}

public struct OverlaySlotState
{
    public TransitionState Transition;
    public bool LastOpen;
    public int SavedFocus;
    public long LastFrame;
    public object? Payload;
}

public sealed class OverlayHost
{
    private readonly Dictionary<long, OverlaySlotState> _slots = new();
    private readonly List<long> _stale = new(16);
    private long _frameIndex;

    public OverlayQueue Queue { get; } = new();

    public ToastQueue Toasts { get; } = new();

    public MenuState Menu { get; } = new();

    public int SlotCount => _slots.Count;

    public long FrameIndex => _frameIndex;

    public ref OverlaySlotState Slot(OverlaySlotKind kind, int id)
    {
        long key = ((long)(int)kind << 32) | (uint)id;
        ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(_slots, key, out _);
        state.LastFrame = _frameIndex;
        return ref state;
    }

    public bool IsMenuOpen(int key) => Menu.OpenKey == key;

    public void OpenMenu(UiContext ctx, int key, float x, float y)
    {
        int savedFocus = Menu.OpenKey != 0 ? Menu.SavedFocus : ctx.FocusedId;
        Menu.Close();
        Menu.OpenKey = key;
        Menu.OpenX = x;
        Menu.OpenY = y;
        Menu.OpenedFrame = ctx.FrameIndex;
        Menu.SavedFocus = savedFocus;
        ctx.FocusedId = 0;
    }

    public void CloseMenu(UiContext ctx)
    {
        Menu.Close();
        if (Menu.SavedFocus != 0)
        {
            ctx.FocusedId = Menu.SavedFocus;
            Menu.SavedFocus = 0;
        }
    }

    public int MenuInputLevel()
    {
        int level = 0;
        while (level < MenuState.MaxDepth - 1 && Menu.Open[level] >= 0) level++;
        return level;
    }

    public void BeginFrame(UiContext ctx)
    {
        _frameIndex = ctx.FrameIndex;
        if (Menu.OpenKey != 0 && (Menu.SeenFrame < _frameIndex - 1 || ctx.Input.FocusLost))
            CloseMenu(ctx);

        if (_slots.Count >= 64 && _frameIndex % 300 == 0)
            Sweep(_frameIndex);

        Queue.Clear();
    }

    public void ResetFrameContent() => Queue.Clear();

    private void Sweep(long frameIndex)
    {
        _stale.Clear();
        foreach (var pair in _slots)
        {
            if (frameIndex - pair.Value.LastFrame > 600) _stale.Add(pair.Key);
        }
        for (int i = 0; i < _stale.Count; i++) _slots.Remove(_stale[i]);
        _stale.Clear();
    }
}
