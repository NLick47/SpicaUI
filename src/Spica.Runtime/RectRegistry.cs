using System;
using System.Collections.Generic;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class RectRegistry
{
    private readonly Dictionary<int, Rect> _rects = new(32);

    public void Clear() => _rects.Clear();

    public void Set(string name, in Rect r) => _rects[WidgetId.Hash(name)] = r;

    public bool TryGet(string name, out Rect r) => _rects.TryGetValue(WidgetId.Hash(name), out r);
}

public static class RectQueries
{
    extension(ref Ui ui)
    {
        public void Anchor(string name, in Rect r) => ui.Context.Rects.Set(name, r);

        public Rect RectOf(string name) => ui.Context.Rects.TryGet(name, out var r) ? r : default;

        public bool TryRectOf(string name, out Rect r) => ui.Context.Rects.TryGet(name, out r);
    }
}
