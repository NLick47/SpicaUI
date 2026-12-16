using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Widgets;

// 内容过渡：换 key 时记下切换时间，供淡入 / 交叉淡出使用；状态按 UiContext + id 隔离
public static class TransitionWidgets
{
    private struct FadeEntry
    {
        public int Key;
        public AtlasRect Prev;
        public bool HasPrev;
        public AtlasRect Last;
        public bool HasLast;
        public double StartAt;
        public double LastUsed;
    }

    private static readonly ConditionalWeakTable<UiContext, Dictionary<int, FadeEntry>> Stores = new();

    private static void Sweep(UiContext ctx, Dictionary<int, FadeEntry> store)
    {
        List<int>? stale = null;
        foreach (var pair in store)
        {
            if (ctx.Now - pair.Value.LastUsed > 30.0) (stale ??= new List<int>()).Add(pair.Key);
        }
        if (stale is null) return;
        for (int i = 0; i < stale.Count; i++) store.Remove(stale[i]);
    }

    private static ref FadeEntry Entry(UiContext ctx, int id)
    {
        var store = Stores.GetValue(ctx, static _ => new Dictionary<int, FadeEntry>());
        if (store.Count > 64) Sweep(ctx, store);
        ref var e = ref CollectionsMarshal.GetValueRefOrAddDefault(store, id, out bool exists);
        if (!exists)
        {
            e.Key = int.MinValue;
            e.StartAt = -1;
        }
        e.LastUsed = ctx.Now;
        return ref e;
    }

    extension(ref Ui ui)
    {
        /// <summary>换 key 时从 0 淡入到 1；首次出现或未换 key 时返回 1</summary>
        public float KeyFade(int id, int key, float seconds = 0.3f, EaseKind ease = EaseKind.OutCubic)
        {
            var ctx = ui.Context;
            if (ctx.MeasureOnly) return 1f;
            ref var e = ref Entry(ctx, id);
            if (e.Key != key)
            {
                bool first = e.Key == int.MinValue;
                e.Key = key;
                e.StartAt = first ? -1 : ctx.Now;
                if (first) return 1f;
            }
            if (e.StartAt < 0) return 1f;
            float t = ui.Anim(e.StartAt, seconds, ease);
            if (t >= 1f) e.StartAt = -1;
            return t;
        }

        /// <summary>图片交叉淡入：旧图垫底，新图按进度淡入；返回是否正在过渡</summary>
        public bool CrossFadeImage(int id, in Rect dst, AtlasRect? current, int key, float seconds = 0.32f,
            in Color? tint = null, EaseKind ease = EaseKind.OutCubic)
        {
            var ctx = ui.Context;
            if (ctx.MeasureOnly || dst.IsEmpty) return false;
            ref var e = ref Entry(ctx, id);
            if (e.Key == int.MinValue)
            {
                e.Key = key;
                e.StartAt = -1;
                e.HasPrev = false;
            }
            else if (e.Key != key)
            {
                e.HasPrev = e.HasLast;
                e.Prev = e.Last;
                e.Key = key;
                e.StartAt = ctx.Now;
            }

            Color baseTint = tint ?? Color.White;
            float alpha = 1f;
            bool fading = false;
            if (e.StartAt >= 0 && e.HasPrev)
            {
                alpha = ui.Anim(e.StartAt, seconds, ease);
                if (alpha >= 1f)
                {
                    e.StartAt = -1;
                    e.HasPrev = false;
                }
                else fading = true;
            }

            if (e.HasPrev && e.Prev.IsValid) ui.PushTexture(e.Prev, dst, baseTint);
            if (current is { IsValid: true } img)
                ui.PushTexture(img, dst, fading ? baseTint.MultiplyAlpha(alpha) : baseTint);
            e.Last = current ?? default;
            e.HasLast = current is { IsValid: true };
            return fading;
        }
    }
}
