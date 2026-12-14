using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

// 测试按主题拆文件：Program.cs 只留入口与断言，具体用例在 Cases/ 下。
internal static partial class Program
{
    private static void LayoutFlow()
    {
        Console.WriteLine("[Layout]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);

        var ui = new Ui(ctx);
        int before, after;
        using (ui.Column(10f))
        {
            before = ui.VertexCount;
            ui.Text("first");
            after = ui.VertexCount;
        }

        Check("text emits vertices", after > before, $"{before} -> {after}");
        Check("layout depth balanced", ui.Context.CurrentClip.W == 0f);
    }

    private static void MeasureScopeChecks()
    {
        Console.WriteLine("[Layout/measure scope]");

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        bool threw = false;
        bool inside = false;
        try
        {
            using (ui.Measure())
            {
                inside = ctx.MeasureOnly;
                throw new InvalidOperationException("测量中抛异常");
            }
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Check("measure scope turns measure mode on", inside);
        Check("measure scope restores state when the body throws", threw && !ctx.MeasureOnly);

        // 异常逃出帧外、宿主没接住作用域：下一帧帧首必须复位，绘制照常。
        ctx.MeasureOnly = true;
        ctx.BeginFrame(0.016, 400f, 300f);
        Check("frame start clears a stale measure pass", !ctx.MeasureOnly);

        ui = new Ui(ctx);
        ui.Fill(new Rect(0f, 0f, 10f, 10f), Color.White);
        Check("vertices still emit after a stale measure pass", ui.VertexCount == 4, ui.VertexCount.ToString());
    }

    private static void TextLayoutCacheChecks()
    {
        Console.WriteLine("[Layout/text cache]");

        var glyphs = FakeGlyphs.Create();
        var cache = new TextLayoutCache();
        var lines = new TextLayout.Line[16];
        const string text = "hello wrap cache, this line should break";

        int a = cache.Wrap(glyphs, text, 80f, 1f, 0f, lines);
        var first = new TextLayout.Line[a];
        Array.Copy(lines, first, a);
        int b = cache.Wrap(glyphs, text, 80f, 1f, 0f, lines);
        bool same = a == b;
        for (int i = 0; same && i < a; i++)
            same = lines[i].Start == first[i].Start && lines[i].Length == first[i].Length && lines[i].Width == first[i].Width;
        Check("cache hit returns the same lines", same && cache.Hits == 1 && cache.Misses == 1,
            $"hits={cache.Hits} misses={cache.Misses}");

        cache.Wrap(glyphs, text, 60f, 1f, 0f, lines);
        Check("width change is a miss", cache.Misses == 2, cache.Misses.ToString());

        cache.Wrap(glyphs, "hello wrap cache, this line should breeak", 80f, 1f, 0f, lines);
        Check("text change is a miss", cache.Misses == 3, cache.Misses.ToString());

        cache.Wrap(glyphs, text, 80f, 1f, 0f, lines);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) cache.Wrap(glyphs, text, 80f, 1f, 0f, lines);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check("cached wrap allocates nothing", allocated == 0, $"{allocated} bytes");

        // 带整体缩放（歌词每帧变化的 Zoom）的文字绕开缓存：宽度是连续值，进缓存只会把字符池挤爆。
        var ctx = new UiContext();
        ctx.Glyphs = glyphs;
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var rect = new Rect(10f, 10f, 200f, 40f);

        int misses = ctx.TextCache.Misses;
        ui.Text(text, rect, new TextStyle { Color = Color.White });
        Check("plain text goes through the layout cache", ctx.TextCache.Misses == misses + 1,
            ctx.TextCache.Misses.ToString());

        misses = ctx.TextCache.Misses;
        ui.Text(text, rect, new TextStyle { Color = Color.White, Zoom = 1.25f });
        ui.Text(text, rect, new TextStyle { Color = Color.White, Zoom = 1.4f });
        Check("zoomed text bypasses the layout cache", ctx.TextCache.Misses == misses,
            ctx.TextCache.Misses.ToString());
    }

    private static void ScrollViewKeyChecks()
    {
        Console.WriteLine("[Layout/scroll keys]");

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var ui = new Ui(ctx);

        static void Item(ref Ui u, string id, float h)
        {
            using (u.Box(id, 1, SizeSpec.Fixed(300f), SizeSpec.Fit(),
                       (ref Ui inner) => inner.Slot(SizeSpec.FillRemaining(), SizeSpec.Fixed(h)))) { }
        }

        // 两个兄弟滚动容器：第一个的内容增减不该动到第二个的缓存键。
        static void Frame(ref Ui ui, UiContext ctx, double t, bool firstHasTwo)
        {
            ctx.BeginFrame(t, 400f, 300f);
            using (ui.Column(new Rect(0f, 0f, 400f, 300f), gap: 0f))
            {
                using (ui.ScrollView("s1", 120f, (ref Ui u) =>
                {
                    Item(ref u, "p", 20f);
                    if (firstHasTwo) Item(ref u, "q", 20f);
                })) { }
                using (ui.ScrollView("s2", 120f, (ref Ui u) => Item(ref u, "r", 30f))) { }
            }
        }

        Frame(ref ui, ctx, 0, false);
        Frame(ref ui, ctx, 0.016, false);
        Check("stable scroll content hits", ctx.Layout.MeasureNodes == 0, ctx.Layout.MeasureNodes.ToString());

        // 第一个容器多了一个节点：它自己重测，第二个容器仍然命中。
        Frame(ref ui, ctx, 0.032, true);
        Check("sibling scroll content does not invalidate other containers", ctx.Layout.MeasureNodes == 1,
            ctx.Layout.MeasureNodes.ToString());
    }

    private static void RectQueryChecks()
    {
        Console.WriteLine("[Layout/rect queries]");

        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        ui.Anchor("volume", new Rect(10f, 20f, 30f, 34f));
        var got = ui.RectOf("volume");
        Check("named rect round-trips", got.X == 10f && got.Y == 20f && got.W == 30f && got.H == 34f, got.ToString());
        Check("missing rect is empty", ui.RectOf("nothing").IsEmpty);

        // 表按帧清空：上一帧的锚点不能留到下一帧。
        ctx.BeginFrame(0.016, 400f, 300f);
        Check("rects cleared at frame start", ui.RectOf("volume").IsEmpty);
        Check("try-rect reports missing", !ui.TryRectOf("volume", out _));
    }

    // 直接构造 L0 几何，不需要 UiContext / 主题 / 字形。

    private static void LayoutMathChecks()
    {
        Console.WriteLine("[Layout/math]");

        var area = new Rect(10f, 20f, 400f, 0f);
        ReadOnlySpan<ColumnSpec> columns = [ColumnSpec.Fixed(50f), ColumnSpec.Fill(), ColumnSpec.Fixed(90f), ColumnSpec.Fill(2f)];
        var table = new TableLayout(area, columns, 40f);

        var c0 = table.ColumnRect(0);
        var c1 = table.ColumnRect(1);
        var c3 = table.ColumnRect(3);
        Check("table fixed column keeps its width", c0.W == 50f && c0.X == 10f, c0.ToString());
        float remaining = 400f - 50f - 90f;
        Check("table flex splits the remaining width by weight",
            MathF.Abs(c1.W - remaining / 3f) < 0.01f && MathF.Abs(c3.W - remaining * 2f / 3f) < 0.01f,
            $"{c1.W} {c3.W}");
        Check("table columns are contiguous",
            MathF.Abs(table.ColumnRect(2).X - (c1.X + c1.W)) < 0.01f
            && MathF.Abs(c3.X - (table.ColumnRect(2).X + table.ColumnRect(2).W)) < 0.01f,
            $"{c1.Right} {c3.X}");

        var cell = table.CellRect(3, 1);
        Check("table cell follows row and column",
            MathF.Abs(cell.X - c1.X) < 0.01f && MathF.Abs(cell.Y - (20f + 3f * 40f)) < 0.01f
            && cell.H == 40f && MathF.Abs(cell.W - c1.W) < 0.01f, cell.ToString());
        Check("table content height = rows * row height", table.ContentHeight(5) == 200f);
        Check("table out-of-range column is empty", table.ColumnRect(99).IsEmpty);

        // 没有弹性列时，固定列之外留白。
        ReadOnlySpan<ColumnSpec> fixedOnly = [ColumnSpec.Fixed(100f), ColumnSpec.Fixed(80f)];
        var fixedTable = new TableLayout(area, fixedOnly, 30f);
        Check("table without flex leaves trailing space",
            fixedTable.ColumnRect(1).X == 110f && fixedTable.ColumnRect(1).W == 80f,
            fixedTable.ColumnRect(1).ToString());

        var grid = new GridLayout(new Rect(0f, 0f, 320f, 0f), 3, 10f, 150f);
        Check("grid cell width splits evenly", MathF.Abs(grid.CellWidth - 100f) < 0.01f, grid.CellWidth.ToString());
        var g4 = grid.Cell(4);
        Check("grid cell wraps by column count",
            MathF.Abs(g4.X - (1 * 110f)) < 0.01f && MathF.Abs(g4.Y - (1 * 160f)) < 0.01f, g4.ToString());
        Check("grid rows round up", grid.Rows(7) == 3);
        Check("grid content height includes gaps",
            MathF.Abs(grid.ContentHeight(7) - (3 * 150f + 2 * 10f)) < 0.01f, grid.ContentHeight(7).ToString());
        Check("grid fit columns respects minimum and cap",
            GridLayout.FitColumns(360f, 160f, 14f, 5) == 2 && GridLayout.FitColumns(1600f, 160f, 14f, 5) == 5,
            GridLayout.FitColumns(360f, 160f, 14f, 5).ToString());
    }

    private static void LayoutBoxChecks()
    {
        Console.WriteLine("[Layout/box cache]");

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var ui = new Ui(ctx);

        static void Content(ref Ui u, float h) => u.Slot(SizeSpec.FillRemaining(), SizeSpec.Fixed(h));

        // 一帧 = 一个 Column 里的两个盒子；withX 时在 a 前面插一个兄弟。
        static (Rect A, Rect B) Frame(ref Ui ui, UiContext ctx, double t, float width, int versionA, bool withX,
            float heightA = 30f)
        {
            ctx.BeginFrame(t, width, 300f);
            Rect ra = default, rb = default;
            using (ui.Column(new Rect(0f, 0f, width, 300f), gap: ctx.Theme.Spacing))
            {
                if (withX)
                    using (ui.Box("x", 1, SizeSpec.Fixed(10f), SizeSpec.Fit(), (ref Ui u) => Content(ref u, 10f))) { }
                using (var a = ui.Box("a", versionA, SizeSpec.Fill(), SizeSpec.Fit(), (ref Ui u) => Content(ref u, heightA)))
                    ra = a.Rect;
                using (var b = ui.Box("b", 1, SizeSpec.Fixed(80f), SizeSpec.Fit(), (ref Ui u) => Content(ref u, 20f)))
                    rb = b.Rect;
            }
            return (ra, rb);
        }

        var first = Frame(ref ui, ctx, 0, 400f, 1, false);
        Check("new boxes measure on their first frame", ctx.Layout.MeasureNodes == 2,
            ctx.Layout.MeasureNodes.ToString());
        Check("fit height comes from content", first.A.H == 30f && first.B.H == 20f, $"{first.A} {first.B}");
        Check("boxes take a slot in the parent column",
            MathF.Abs(first.B.Y - (first.A.Y + first.A.H + ctx.Theme.Spacing)) < 0.01f, first.B.ToString());
        Check("box rect is queryable by id", ui.RectOf("a").H == 30f, ui.RectOf("a").ToString());

        // 结构、版本、约束都没变 -> 全命中。
        var second = Frame(ref ui, ctx, 0.016, 400f, 1, false);
        Check("unchanged tree hits the cache", ctx.Layout.MeasureNodes == 0 && ctx.Layout.Hits == 2,
            $"measure={ctx.Layout.MeasureNodes} hit={ctx.Layout.Hits}");
        Check("hit returns the same rect", second.B.Y == first.B.Y && second.B.H == 20f, second.B.ToString());

        // 只有 a 的版本变了。
        Frame(ref ui, ctx, 0.032, 400f, 2, false);
        Check("version bump remeasures only that node", ctx.Layout.MeasureNodes == 1,
            ctx.Layout.MeasureNodes.ToString());

        // 可用宽度变了：撑满宽度的 a 重测；b 宽度固定，结果和父容器无关，仍然命中。
        Frame(ref ui, ctx, 0.048, 360f, 2, false);
        Check("constraint change remeasures fit nodes only", ctx.Layout.MeasureNodes == 1,
            ctx.Layout.MeasureNodes.ToString());

        // 在 a 前面插入一个兄弟 -> 后面的 key 全部变化。
        Frame(ref ui, ctx, 0.064, 400f, 2, true);
        Check("inserting a sibling shifts later keys and remeasures", ctx.Layout.MeasureNodes == 3,
            ctx.Layout.MeasureNodes.ToString());

        // 抽样校验：内容高了但版本号没变，校验器必须报不一致。
        static void VFrame(ref Ui ui, UiContext ctx, double t, float content)
        {
            ctx.BeginFrame(t, 400f, 300f);
            using (ui.Column(new Rect(0f, 0f, 400f, 300f), gap: ctx.Theme.Spacing))
            using (ui.Box("v", 1, SizeSpec.Fill(), SizeSpec.Fit(), (ref Ui u) => Content(ref u, content))) { }
        }

        ctx.Layout.VerifyAll = true;
        VFrame(ref ui, ctx, 0.080, 24f);
        VFrame(ref ui, ctx, 0.096, 40f);
        Check("verifier catches a missing version bump", ctx.Layout.VerifyMismatches == 1,
            $"mismatch={ctx.Layout.VerifyMismatches} hit={ctx.Layout.Hits} measure={ctx.Layout.MeasureNodes}");
        ctx.Layout.VerifyAll = false;

        // version 0 且宽高都由约束决定：不测量。
        ctx.BeginFrame(0.112, 400f, 300f);
        using (ui.Column(new Rect(0f, 0f, 400f, 300f), gap: ctx.Theme.Spacing))
        using (ui.Box("fixed", 0, SizeSpec.Fixed(100f), SizeSpec.Fixed(40f), (ref Ui u) => Content(ref u, 999f))) { }
        Check("version 0 with fixed sizes never measures", ctx.Layout.MeasureNodes == 0,
            ctx.Layout.MeasureNodes.ToString());

        // 固定宽高的盒子：尺寸和父容器无关，父容器变大变小都不该重测。
        static void FixedFrame(ref Ui ui, UiContext ctx, double t, float w, float h)
        {
            ctx.BeginFrame(t, w, h);
            using (ui.Column(new Rect(0f, 0f, w, h), gap: ctx.Theme.Spacing))
            using (ui.Box("f", 1, SizeSpec.Fixed(100f), SizeSpec.Fixed(40f), (ref Ui u) => Content(ref u, 999f))) { }
        }

        FixedFrame(ref ui, ctx, 0.128, 400f, 300f);
        Check("fixed box misses once", ctx.Layout.Misses == 1 && ctx.Layout.Hits == 0,
            $"miss={ctx.Layout.Misses} hit={ctx.Layout.Hits}");

        FixedFrame(ref ui, ctx, 0.144, 640f, 480f);
        Check("fixed box survives parent resize", ctx.Layout.Hits == 1 && ctx.Layout.Misses == 0,
            $"miss={ctx.Layout.Misses} hit={ctx.Layout.Hits}");

        // 换字体/DPI 走 InvalidateLayout：缓存必须全部作废，下一帧重新量。
        Frame(ref ui, ctx, 0.160, 400f, 2, false);
        Frame(ref ui, ctx, 0.168, 400f, 2, false);
        Check("box tree hits before invalidation", ctx.Layout.Misses == 0, ctx.Layout.Misses.ToString());
        ctx.InvalidateLayout();
        Frame(ref ui, ctx, 0.176, 400f, 2, false);
        Check("InvalidateLayout drops cached measurements", ctx.Layout.MeasureNodes == 2,
            ctx.Layout.MeasureNodes.ToString());
    }

    private static void NestedLayout()
    {
        Console.WriteLine("[Layout/nested]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        float row1Y, row2Y, groupY, afterGroupY;
        using (ui.Column(new Rect(0, 0, 400f, 300f), 8f))
        {
            int a = ui.VertexCount;
            using (ui.Row(8f)) { ui.Button("r1", "A"); }
            row1Y = ui.Vertices[a].Y;

            int b = ui.VertexCount;
            using (ui.Row(8f)) { ui.Button("r2", "B"); }
            row2Y = ui.Vertices[b].Y;

            int g = ui.VertexCount;
            using (ui.Group("g", 100f)) { ui.Button("g1", "C"); }
            groupY = ui.Vertices[g].Y;

            int c = ui.VertexCount;
            using (ui.Row(8f)) { ui.Button("g2", "D"); }
            afterGroupY = ui.Vertices[c].Y;
        }

        Check("second row starts below first", row2Y > row1Y + 20f, $"{row1Y} -> {row2Y}");
        Check("group advances by outer height only",
            afterGroupY > groupY + 90f && afterGroupY < groupY + 130f,
            $"group={groupY} next={afterGroupY}");
    }

    private static void ContainerChecks()
    {
        Console.WriteLine("[Containers]");

        // ---- 约束：定尺寸容器裁剪子项 ----
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        using (ui.SizedBox(50f, 20f))
        {
            ui.Button("b", "x", 200f);
        }
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < ui.VertexCount; i++)
        {
            var v = ui.Vertices[i];
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y;
            if (v.Y > maxY) maxY = v.Y;
        }
        Check("sized box clamps child width", MathF.Abs((maxX - minX) - 50f) < 0.01f, $"{minX}..{maxX}");
        Check("sized box clamps child height", MathF.Abs((maxY - minY) - 20f) < 0.01f, $"{minY}..{maxY}");

        // ---- 测量遍：不提交几何、不触发交互 ----
        var ctx2 = new UiContext();
        ctx2.Glyphs = FakeGlyphs.Create();
        ctx2.BeginFrame(0, 400f, 300f);
        var ui2 = new Ui(ctx2);
        ctx2.Input.MouseX = 10f;
        ctx2.Input.MouseY = 10f;
        ctx2.Input.LeftPressed = true;
        int measureClicks = 0;
        Rect measured = ui2.MeasureContent((ref Ui u) =>
        {
            if (u.Button("m", "x", 80f).Clicked) measureClicks++;
        });
        Check("measure pass emits no geometry", ui2.VertexCount == 0, ui2.VertexCount.ToString());
        Check("measure pass does not trigger clicks", measureClicks == 0);
        Check("measure pass reports desired size", measured.W == 80f && measured.H > 0f, measured.ToString());
        Check("measure pass leaves focus untouched", ctx2.FocusedId == 0, ctx2.FocusedId.ToString());

        // ---- 自适应居中：先测量再摆放 ----
        var ctx3 = new UiContext();
        ctx3.Glyphs = FakeGlyphs.Create();
        ctx3.BeginFrame(0, 400f, 300f);
        var ui3 = new Ui(ctx3);
        using (ui3.CenterContent((ref Ui u) => u.Button("c", "x", 60f))) { }

        float centerMinX = float.MaxValue;
        for (int i = 0; i < ui3.VertexCount; i++)
            if (ui3.Vertices[i].X < centerMinX) centerMinX = ui3.Vertices[i].X;
        Check("center content centers measured child", MathF.Abs(centerMinX - 170f) < 0.01f,
            centerMinX.ToString());
        Check("center content draws exactly once", ui3.VertexCount > 0 && ui3.VertexCount < 200,
            ui3.VertexCount.ToString());

        // ---- 内边距：父级按「子项 + 内边距」推进 ----
        var ctx4 = new UiContext();
        ctx4.Glyphs = FakeGlyphs.Create();
        ctx4.BeginFrame(0, 400f, 300f);
        var ui4 = new Ui(ctx4);
        using (ui4.Column(0f))
        {
            using (ui4.Padding(10f)) { ui4.Button("p", "x", 40f); }
            ui4.Button("q", "y", 40f);
        }

        float secondMinY = float.MaxValue;
        for (int i = 0; i < ui4.VertexCount; i++)
        {
            float y = ui4.Vertices[i].Y;
            if (y > 45f && y < secondMinY) secondMinY = y;
        }
        Check("padding advances parent by child plus inset", MathF.Abs(secondMinY - 52f) < 0.01f,
            secondMinY.ToString());

        // ---- 层叠：不推进父级，子项用显式矩形 ----
        var ctx5 = new UiContext();
        ctx5.Glyphs = FakeGlyphs.Create();
        ctx5.BeginFrame(0, 400f, 300f);
        var ui5 = new Ui(ctx5);
        using (ui5.Column(0f))
        {
            using (ui5.Stack(new Rect(0, 0, 100f, 100f)))
            {
                ui5.Button("s1", "a", new Rect(10, 10, 30, 30));
                ui5.Button("s2", "b", new Rect(50, 50, 30, 30));
            }
            ui5.Button("after", "c", 40f);
        }

        bool sawStackSecond = false;
        float stackMinY = float.MaxValue;
        for (int i = 0; i < ui5.VertexCount; i++)
        {
            var v = ui5.Vertices[i];
            if (MathF.Abs(v.X - 50f) < 0.01f && MathF.Abs(v.Y - 50f) < 0.01f) sawStackSecond = true;
            if (v.Y < stackMinY) stackMinY = v.Y;
        }
        Check("stack places children by explicit rects", sawStackSecond);
        Check("stack does not advance parent cursor", MathF.Abs(stackMinY) < 0.01f, stackMinY.ToString());
    }
}
