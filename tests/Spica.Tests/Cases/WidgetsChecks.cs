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
    private static void IconGeometryChecks()
    {
        Console.WriteLine("[Icon geometry]");

        int bad = 0;
        string? firstBad = null;
        foreach (IconId id in Enum.GetValues<IconId>())
        {
            if (id == IconId.None) continue;
            var mask = new byte[32 * 32];
            IconGeometry.Rasterize(id, 32, mask);
            int on = 0;
            for (int i = 0; i < mask.Length; i++) if (mask[i] >= 128) on++;
            int corners = mask[0] + mask[31] + mask[31 * 32] + mask[32 * 32 - 1];
            if (on < 12 || corners != 0)
            {
                bad++;
                firstBad ??= $"{id}: on={on} corners={corners}";
            }
        }
        Check("every icon draws something and leaves its corners empty", bad == 0, firstBad);

        static byte At(IconId id, int size, float gx, float gy)
        {
            var mask = new byte[size * size];
            IconGeometry.Rasterize(id, size, mask);
            int x = Math.Clamp((int)(gx / IconGeometry.Grid * size), 0, size - 1);
            int y = Math.Clamp((int)(gy / IconGeometry.Grid * size), 0, size - 1);
            return mask[y * size + x];
        }

        Check("filled heart covers its center but not the notch",
            At(IconId.LikeFilled, 48, 12f, 11f) > 200 && At(IconId.LikeFilled, 48, 12f, 3.5f) < 60);
        Check("outlined heart leaves the center empty", At(IconId.Like, 48, 12f, 11f) < 60);
        Check("play triangle is solid in the middle and empty at the corner",
            At(IconId.Play, 48, 11f, 12f) > 200 && At(IconId.Play, 48, 17.5f, 6f) < 60);
        Check("pause leaves a gap between its two bars",
            At(IconId.Pause, 48, 12f, 12f) < 60 && At(IconId.Pause, 48, 8.5f, 12f) > 200);
        Check("strokes survive at small sizes", At(IconId.Repeat, 16, 12f, 6f) > 100);
    }

    private static void VertexLayout()
    {
        Console.WriteLine("[Vertex layout]");
        Check("sizeof(Vertex) == 32", Unsafe.SizeOf<Vertex>() == 32, Unsafe.SizeOf<Vertex>().ToString());
        Check("offset of R == 8", (int)Marshal.OffsetOf<Vertex>(nameof(Vertex.R)) == 8);
        Check("offset of U == 24", (int)Marshal.OffsetOf<Vertex>(nameof(Vertex.U)) == 24);
        Check("offset of V == 28", (int)Marshal.OffsetOf<Vertex>(nameof(Vertex.V)) == 28);
    }

    private static void ZeroAllocation()
    {
        Console.WriteLine("[Zero allocation]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();

        for (int i = 0; i < 2000; i++) Frame(ctx, i, warm: true);

        long before = GC.GetAllocatedBytesForCurrentThread();
        const int frames = 20000;
        for (int i = 0; i < frames; i++) Frame(ctx, i, warm: false);
        long after = GC.GetAllocatedBytesForCurrentThread();

        long total = after - before;
        Check("20000 frames allocate 0 bytes", total == 0, $"{total} bytes ({(double)total / frames:F2} B/frame)");
    }

    private static string _name = "Spica";
    private static readonly string[] Choices = ["A", "B", "C"];

    private static void Frame(UiContext ctx, int hp, bool warm)
    {
        ctx.BeginFrame(ctx.Now + 1.0 / 120.0, 800f, 600f);
        var ui = new Ui(ctx);

        using (ui.Column(8f))
        {
            ui.Text($"HP: {hp}/100");
            ui.Text("Static label");
            ui.Button("attack", "Attack");
            ui.ProgressBar(hp / 100f);
            bool flag = hp % 2 == 0;
            ui.Checkbox("flag", "Enabled", ref flag);
            float v = hp * 0.01f;
            ui.Slider("vol", ref v, 0f, 1f);
            ui.Input("name", ref _name, 160f, "name");
            float num = hp * 0.01f;
            ui.NumberInput("num", ref num, 0f, 1f);
            ui.ComboBox("combo", ref _name, Choices);
        }
    }

    private static void InteractionClick()
    {
        Console.WriteLine("[Interaction]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();

        int clicked = 0;
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        using (ui.Column(8f))
        {
            var st = ui.Button("b1", "Click");
            if (st.Clicked) clicked++;
        }

        var r = new Rect(0, 0, 400f, 40f);
        ctx.BeginFrame(0.1, 400f, 300f);
        ctx.Input.MouseX = 10f;
        ctx.Input.MouseY = 5f;
        ctx.Input.LeftPressed = true;
        ui = new Ui(ctx);
        using (ui.Column(8f)) { ui.Button("b1", "Click"); }

        ctx.BeginFrame(0.2, 400f, 300f);
        ctx.Input.MouseX = 10f;
        ctx.Input.MouseY = 5f;
        ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        using (ui.Column(8f))
        {
            var st = ui.Button("b1", "Click");
            if (st.Clicked) clicked++;
        }

        Check("press+release on same widget == click", clicked == 1, $"clicked={clicked}");
    }

    private static void Clipping()
    {
        Console.WriteLine("[Clipping]");
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);

        var ui = new Ui(ctx);
        using (ui.Clip(new Rect(0, 0, 100, 100)))
        {
            using (ui.Clip(new Rect(50, 50, 100, 100)))
            {
                var effective = ctx.CurrentClip;
                Check("nested clip intersects",
                    effective.X == 50f && effective.Y == 50f && effective.W == 50f && effective.H == 50f,
                    effective.ToString());
            }
        }
        Check("clip depth restored", ctx.CurrentClip.W == 0f);
    }

    private static void FrameworkHardeningChecks()
    {
        Console.WriteLine("[Framework hardening]");

        var ctx = new UiContext();
        // 文本类断言需要字形表：没有它 TextFit 画不出任何几何。
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var r = new Rect(10, 20, 100, 30);
        ctx.Input.MouseX = r.CenterX;
        ctx.Input.MouseY = r.CenterY;
        ctx.Input.LeftPressed = true;
        var down = Interaction.Widget(ctx, "custom", r, focusable: true);
        Check("custom widget hover/held", down.Hovered && down.Held);
        ctx.Input.LeftPressed = false;
        ctx.Input.LeftReleased = true;
        var up = Interaction.Widget(ctx, "custom", r, focusable: true);
        Check("custom widget click", up.Clicked);

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        var area = new Rect(0, 0, 300, 100);
        Span<float> weights = stackalloc float[] { 1f, 2f, 1f };
        using (ui.FlexRow(area, 10f, weights))
        {
            var a = ui.FlexItem(0, weights, 40f);
            var b = ui.FlexItem(1, weights, 40f);
            var c = ui.FlexItem(2, weights, 40f);
            Check("flex row weights", a.W == 70f && b.W == 140f && c.W == 70f,
                $"{a.W}/{b.W}/{c.W}");
            Check("flex row gap", b.X == a.Right + 10f && c.X == b.Right + 10f);
        }

        var rest = ui.DockLeft(area, 80f, out var left);
        Check("dock left", left.W == 80f && rest.X == 80f && rest.W == 220f);
        var bottomArea = ui.DockBottom(rest, 30f, out var bottom);
        Check("dock bottom", bottom.Y == 70f && bottomArea.H == 70f);

        var cell = ui.GridCell(area, 3, 2, 1, 0, 4f);
        Check("grid cell", MathF.Abs(cell.X - 101.333336f) < 0.01f && MathF.Abs(cell.W - 97.333336f) < 0.01f, cell.ToString());
        ui.SplitHorizontal(area, 0.25f, out var gridLeft, out var gridRight, 0f);
        Check("split horizontal", gridLeft.W == 75f && gridRight.X == 75f && gridRight.W == 225f);

        bool guarded = SpicaHost.Guard(() => throw new InvalidOperationException("boom"));
        Check("host guard catches", !guarded);

        var anim = new InteractionAnimator(8);
        ctx.BeginFrame(0, 400f, 300f);
        for (int i = 1; i <= 8; i++)
            anim.Advance(ctx, 1000 + i, false, false, 0.016f, Motion.Default);
        Check("animator tracks ids", anim.Count == 8, anim.Count.ToString());
        int removed = anim.SweepExpired(11.0, 10.0);
        Check("animator reclaims stale dynamic ids", removed == 8 && anim.Count == 0,
            $"removed={removed} count={anim.Count}");

        ctx.BeginFrame(20, 400f, 300f);
        ui = new Ui(ctx);
        ui.Fill(new Rect(0, 0, 10, 10), Spica.Abstractions.Color.White);
        ctx.ResetFrameContent();
        Check("reset frame clears geometry", ui.VertexCount == 0 && ctx.TextRuns.Count == 0);

        Check("diagnostics expose capacity", ctx.Diagnostics.AnimatorCapacity > 0 && ctx.Diagnostics.VertexCapacity > 0);
        Check("diagnostics expose growth counters", ctx.Diagnostics.GrowCounters.StartsWith("v="));

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        using (ui.ClipRounded(new Rect(0, 0, 200, 100), 16f))
        {
            int before = ui.VertexCount;
            ui.FillTriangle(10, 10, 10, 40, 40, 25, Color.White);
            Check("triangle emits geometry", ui.VertexCount > before);
            Check("rounded clip span has radius", ctx.SpanCount > 0 && ctx.Spans[ctx.SpanCount - 1].Radius == 16f);
        }
        ui.FillCircle(50, 50, 10, Color.White);
        ui.StrokeCircle(50, 50, 10, 2, Color.White);
        Check("circle primitives emit geometry", ui.VertexCount > 0);

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        using (ui.Clip(new Rect(0, 0, 100, 100)))
            ui.Fill(new Rect(10, 10, 20, 20), Color.White);
        int firstClipEnd = ui.VertexCount;
        ui.Fill(new Rect(150, 10, 20, 20), Color.White);   // unclipped content between clips
        int afterDefault = ui.VertexCount;
        using (ui.Clip(new Rect(200, 0, 100, 100)))
            ui.Fill(new Rect(210, 10, 20, 20), Color.White);
        Check("closed clip span is not reopened", ctx.Spans[0].End == firstClipEnd,
            $"firstEnd={ctx.Spans[0].End} expected={firstClipEnd}");
        Check("second clip starts after default content", ctx.Spans[1].Start == afterDefault,
            $"secondStart={ctx.Spans[1].Start} expected={afterDefault}");

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        Span<float> flexWeights = stackalloc float[] { 1f, 1f };
        using (ui.FlexRow(new Rect(0, 0, 200, 100), 10f, flexWeights))
        {
            var fixedCross = ui.FlexItem(0, flexWeights, 24f);
            Check("flex item cross size", fixedCross.H == 24f, fixedCross.ToString());
            var fillCross = ui.FlexItem(1, flexWeights, 0f);
            Check("flex item fill cross", fillCross.H == 100f, fillCross.ToString());
        }

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        ui.Button("rectButton", "OK", new Rect(10, 10, 80, 30));
        Check("button explicit rect emits geometry", ui.VertexCount > 0);

        ctx.BeginFrame(0, 400f, 300f);
        ui = new Ui(ctx);
        var fixedSlot = ui.SlotIn(new Rect(0, 0, 300, 200), SizeSpec.Fixed(80f), SizeSpec.Fixed(30f), 0.5f, 0.5f);
        Check("SizeSpec fixed", fixedSlot.Rect.W == 80f && fixedSlot.Rect.H == 30f && fixedSlot.Rect.CenterX == 150f);
        var fillSlot = ui.SlotIn(new Rect(0, 0, 300, 200), SizeSpec.FillRemaining(20f, 250f), SizeSpec.Fixed(20f));
        Check("SizeSpec fill clamps max", fillSlot.Rect.W == 250f);

        Span<float> cols = stackalloc float[] { 180f, -1f, -2f }; // fixed + 1fr + 2fr
        var cellA = ui.ProductGridCell(new Rect(0, 0, 600, 100), cols, rows: 1, col: 1, row: 0, gap: 0f);
        var cellB = ui.ProductGridCell(new Rect(0, 0, 600, 100), cols, rows: 1, col: 2, row: 0, gap: 0f);
        Check("product grid fr units", MathF.Abs(cellA.W - 140f) < 0.01f && MathF.Abs(cellB.W - 280f) < 0.01f,
            $"{cellA.W}/{cellB.W}");

        ui.TextFit("This is a very long product title that should be truncated",
            new Rect(0, 0, 120, 20), Spica.Abstractions.TextStyle.Default with { Color = Color.White });
        Check("TextFit emits geometry", ui.VertexCount > 0);

        var tokens = Theme.Light.ResolvedTokens;
        Check("semantic tokens derived", !tokens.IsDefault && tokens.Card.Background.A > 0);

        var navSkin = Theme.Light.Styles.Nav;
        var navNormal = navSkin.Body.Resolve(VisualState.Normal);
        var navSelected = navSkin.Body.Resolve(VisualState.Normal.WithSelected());
        Check("look normal/selected differ",
            navNormal.Fill != navSelected.Fill && navSkin.Label.Normal.Color != navSkin.Label.Selected.Color);

        var lookPriority = new Look<int>
        {
            Normal = 0, Hover = 1, Pressed = 2, Focused = 3, Selected = 4, Disabled = 5,
        };
        Check("look disabled wins", lookPriority.Resolve(VisualState.Normal.WithHover().WithPressed().WithDisabled()) == 5);
        Check("look selected wins over press", lookPriority.Resolve(VisualState.Normal.WithPressed().WithSelected()) == 4);

        var uvRect = new Spica.Abstractions.AtlasRect(0, 0, 16, 16, 256, 256);
        Check("atlas UV spans full texel cells", MathF.Abs(uvRect.U0) < 1e-6f
            && MathF.Abs(uvRect.U1 - 16f / 256f) < 1e-6f, $"{uvRect.U0:F6}/{uvRect.U1:F6}");
    }

    /// <summary>
    /// 新增的现代化 UI 能力：圆角渐变、字号梯度、虚拟化表格、连续值动画、浮动层。
    /// </summary>

    private static void ModernUiCapabilitiesChecks()
    {
        Console.WriteLine("[Modern UI capabilities]");

        // ---- 渐变 ----
        var grad = Gradient.Horizontal(Color.Black, Color.White);
        Check("gradient horizontal: left is From", grad.At(0f, 0.5f) == Color.Black);
        Check("gradient horizontal: right is To", grad.At(1f, 0.5f) == Color.White);
        Check("gradient horizontal: middle is mid", grad.At(0.5f, 0.5f).R == 127);

        var vgrad = Gradient.Vertical(Color.Black, Color.White);
        Check("gradient vertical: top is From", vgrad.At(0.5f, 0f) == Color.Black);
        Check("gradient vertical: bottom is To", vgrad.At(0.5f, 1f) == Color.White);

        // 圆角 + 渐变：九宫格路径必须真的产生带渐变顶点色的几何。
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        int beforeGrad = ui.VertexCount;
        ui.Box(new Rect(0, 0, 100, 60), new BoxStyle
        {
            Gradient = Gradient.Horizontal(Color.Black, Color.White),
            Radius = 12f,
            Border = Color.Transparent,
            BorderWidth = 0f,
        });
        int gradVerts = ui.VertexCount - beforeGrad;
        Check("rounded gradient emits geometry", gradVerts > 0, gradVerts.ToString());

        // 渐变顶点颜色必须真的在渐变（不能是纯色填充）。
        bool hasVaryingColor = false;
        var verts = ui.Vertices;
        for (int i = 0; i + 3 < gradVerts; i += 4)
        {
            if (MathF.Abs(verts[i].R - verts[i + 1].R) > 0.01f) { hasVaryingColor = true; break; }
        }
        Check("rounded gradient varies per vertex", hasVaryingColor);

        // ---- 字号梯度 ----
        var scale = new TypeScale(14f, new float[] { 11f, 12f, 14f, 18f, 28f });
        Check("type scale size count", scale.Count == 5, scale.Count.ToString());
        Check("type scale base index", scale.BaseIndex == 2, scale.BaseIndex.ToString());
        Check("type scale smallest/largest", scale.Smallest == 11f && scale.Largest == 28f);
        Check("type scale scaleFor", MathF.Abs(scale.ScaleFor(28f) - 2f) < 0.001f);
        Check("type scale snaps to ladder", scale.SnapLogical(13f) == 12f, scale.SnapLogical(13f).ToString());
        Check("type scale snaps scale back", MathF.Abs(scale.SnapScale(0.93f) - scale.ScaleFor(14f)) < 0.001f,
            scale.SnapScale(0.93f).ToString());

        // 主题必须把 token 里的字号吸附到梯度上。
        var tokens = new ThemeTokens
        {
            Body = new TextStyle { Color = Color.White, Scale = 0.93f },
            Title = new TextStyle { Color = Color.White, Scale = 1.45f },
        };
        var snapped = tokens.SnapToTypeScale(scale);
        Check("tokens snap to type scale", MathF.Abs(snapped.Body.Scale - scale.ScaleFor(14f)) < 0.001f,
            snapped.Body.Scale.ToString());

        // ---- 虚拟化表格 ----
        var table = new TableView
        {
            Columns = new[]
            {
                TableColumn.Fixed("#", 40f),
                TableColumn.Flexible("标题"),
                TableColumn.Fixed("时长", 60f, TableAlign.Right),
            },
            RowHeight = 40f,
            HeaderHeight = 28f,
            RowCount = 10000,
        };

        int rendered = 0;
        table.RowRenderer = (ref Ui u, TableView v, in TableRowInfo row) => rendered++;

        var ctx2 = new UiContext();
        ctx2.Glyphs = FakeGlyphs.Create();
        ctx2.BeginFrame(0, 400f, 300f);
        var ui2 = new Ui(ctx2);
        ui2.Table(table, new Rect(0, 0, 300f, 200f));

        Check("table virtualizes rows", rendered > 0 && rendered < 30, $"rendered={rendered}");
        Check("table column widths computed", table.ColumnRect(0).W == 40f && table.ColumnRect(2).W == 60f,
            $"{table.ColumnRect(0).W}/{table.ColumnRect(2).W}");
        // 可滚动时右侧给滚动条留一条（条宽 + 两侧各 3），弹性列填剩下的宽度
        float barGutter = ctx2.Theme.Metrics.ScrollBarWidth + 6f;
        Check("table flexible column fills", MathF.Abs(table.ColumnRect(1).W - (200f - barGutter)) < 0.01f,
            table.ColumnRect(1).W.ToString());
        Check("table columns are absolute", table.ColumnRect(0).X == 0f
            && MathF.Abs(table.ColumnRect(1).X - 40f) < 0.01f);

        // 滚到中段，只有那一段可见行被绘制。
        table.Scroll.Y = 4000f;
        rendered = 0;
        ctx2.BeginFrame(0.016, 400f, 300f);
        ui2 = new Ui(ctx2);
        ui2.Table(table, new Rect(0, 0, 300f, 200f));
        Check("table scrolled to mid", rendered > 0 && rendered < 30, $"rendered={rendered}");
        Check("table virtual window follows scroll", table.Scroll.Y == 4000f, table.Scroll.Y.ToString());

        // ---- 连续值动画 ----
        var values = new ValueAnimator(8);
        var ctx3 = new UiContext();
        ctx3.BeginFrame(0, 400f, 300f);
        float v0 = values.Advance(ctx3, 1, 10f, 0.08f);
        Check("value animator snaps on first call", v0 == 10f, v0.ToString());

        ctx3.BeginFrame(0.1, 400f, 300f);
        float v1 = values.Advance(ctx3, 1, 0f, 0.08f);
        Check("value animator eases toward target", v1 > 0f && v1 < 10f, v1.ToString());

        ctx3.BeginFrame(0.2, 400f, 300f);
        float v2 = values.Advance(ctx3, 1, 0f, 0.08f);
        Check("value animator keeps converging", v2 < v1, $"{v1} -> {v2}");
        Check("value animator requests wake while moving", ctx3.NeedsAnotherFrame);

        // ---- 浮动层 ----
        var ctx4 = new UiContext();
        ctx4.Glyphs = FakeGlyphs.Create();
        ctx4.BeginFrame(0, 400f, 300f);
        var ui4 = new Ui(ctx4);
        int beforeOverlay = ui4.VertexCount;
        using (ui4.Overlay(new Rect(10, 10, 200, 60), 12f))
        {
            ui4.Fill(new Rect(20, 20, 10, 10), Color.White);
        }
        Check("overlay emits geometry", ui4.VertexCount > beforeOverlay);
        Check("overlay restores clip depth", ctx4.CurrentClip.W == 0f);

        // ---- 交互连续性与行内控件 ----
        var gradientA = Gradient.Horizontal(Color.White, Color.Black);
        var gradientB = Gradient.Horizontal(Color.Black, Color.White);
        var mixedGradient = Gradient.Lerp(gradientA, gradientB, 0.5f);
        mixedGradient.Corners(out var gtl, out _, out _, out _);
        Check("gradient lerp preserves endpoints", gtl.R > 120 && gtl.R < 135, gtl.R.ToString());

        var boxA = new BoxStyle
        {
            Gradient = gradientA, Fill = Color.Transparent, Border = Color.Transparent,
            BorderWidth = 0f, Radius = 8f, Padding = 0f,
        };
        var boxB = new BoxStyle
        {
            Fill = Color.White, Border = Color.Transparent,
            BorderWidth = 0f, Radius = 8f, Padding = 0f,
        };
        var lerpedBox = Interaction.LerpBox(boxA, boxB, 0.5f);
        Check("box lerp keeps gradient when either side has one", lerpedBox.Gradient.HasValue);

        var ctx5 = new UiContext();
        ctx5.BeginFrame(0, 400f, 300f);
        var rowRect = new Rect(0, 0, 200f, 40f);
        var buttonRect = new Rect(10, 6, 28, 28);
        ctx5.Input.MouseX = buttonRect.CenterX;
        ctx5.Input.MouseY = buttonRect.CenterY;
        ctx5.Input.LeftPressed = true;
        var rowDown = Interaction.Update(ctx5, 100, rowRect, focusable: true);
        var buttonDown = Interaction.Update(ctx5, 101, buttonRect, focusable: true, priorityOver: 100);
        Check("row captures press before inline control", rowDown.Held && !buttonDown.Clicked);
        ctx5.Input.LeftPressed = false;
        ctx5.Input.LeftReleased = true;
        var rowUp = Interaction.Update(ctx5, 100, rowRect, focusable: true);
        var buttonUp = Interaction.Update(ctx5, 101, buttonRect, focusable: true, priorityOver: 100);
        Check("inline control steals release from row", buttonUp.Clicked && !rowUp.Clicked);

        // ---- 表格惯性 ----
        var inertiaTable = new TableView
        {
            Columns = new[] { TableColumn.Flexible("标题") },
            RowHeight = 40f,
            HeaderHeight = 0f,
            RowCount = 1000,
            InteractionId = 777,
        };
        var ctx6 = new UiContext();
        ctx6.Glyphs = FakeGlyphs.Create();
        ctx6.BeginFrame(0, 400f, 300f);
        var ui6 = new Ui(ctx6);
        ctx6.Input.MouseX = 50f;
        ctx6.Input.MouseY = 50f;
        ctx6.Input.WheelNotches = -1f;
        ui6.Table(inertiaTable, new Rect(0, 0, 300f, 200f));
        Check("table wheel sets a scroll goal", inertiaTable.Scroll.Goal is > 0f,
            inertiaTable.Scroll.Goal?.ToString() ?? "null");
        float afterWheel = inertiaTable.Scroll.Y;
        ctx6.BeginFrame(1.0 / 60.0, 400f, 300f);
        ui6 = new Ui(ctx6);
        ui6.Table(inertiaTable, new Rect(0, 0, 300f, 200f));
        Check("table inertia advances after wheel ends", inertiaTable.Scroll.Y > afterWheel,
            $"{afterWheel} -> {inertiaTable.Scroll.Y}");
        Check("table inertia keeps requesting frames", ctx6.NeedsAnotherFrame);

        // 触摸板：直接跟手，不留缓动目标。
        ctx6.Input.WheelPixelsY = -30f;
        ui6.Table(inertiaTable, new Rect(0, 0, 300f, 200f));
        Check("trackpad follows directly", inertiaTable.Scroll.Goal is null && inertiaTable.Scroll.Y > 0f,
            $"{inertiaTable.Scroll.Y} / {inertiaTable.Scroll.Goal?.ToString() ?? "null"}");

        // ---- 滚轮输入定性 ----
        // 原始增量：鼠标滚轮一格是 1，触摸板的点数被 SDL 乘过 0.1（10 个点也是 1.0）；trackpadScale = 10。
        var wheel = new InputSnapshot();
        wheel.AddWheel(0f, -1f, WheelKind.Unknown, 10f, 0.0);
        wheel.BeginFrame(0.016);
        Check("lone integer wheel event is held", wheel.WheelNotches == 0f && wheel.WheelPixelsY == 0f && wheel.WheelActive,
            $"{wheel.WheelNotches}/{wheel.WheelPixelsY}");
        wheel.BeginFrame(0.033);
        Check("lone integer wheel event stays held within the window", wheel.WheelNotches == 0f && wheel.WheelActive,
            wheel.WheelNotches.ToString());
        wheel.BeginFrame(0.050);
        Check("lone integer wheel event becomes a notch", wheel.WheelNotches == -1f && !wheel.WheelActive,
            wheel.WheelNotches.ToString());

        wheel = new InputSnapshot();
        double now = 0;
        float burstNotches = 0f;
        bool burstPixels = false;
        // 每帧先 BeginFrame 再来事件（和主循环顺序一致），快速拨轮的两格都要按格数算。
        for (int i = 0; i < 2; i++)
        {
            wheel.BeginFrame(now);
            wheel.AddWheel(0f, -1f, WheelKind.Unknown, 10f, now);
            burstNotches += wheel.WheelNotches;
            if (wheel.WheelPixelsY != 0f) burstPixels = true;
            now += 1.0 / 60.0;
        }
        for (int i = 0; i < 4; i++)
        {
            wheel.BeginFrame(now);
            burstNotches += wheel.WheelNotches;
            if (wheel.WheelPixelsY != 0f) burstPixels = true;
            now += 1.0 / 60.0;
        }
        Check("integer wheel burst stays mouse notches", MathF.Abs(burstNotches + 2f) < 0.001f && !burstPixels,
            $"{burstNotches}/{wheel.WheelPixelsY}");

        wheel = new InputSnapshot();
        wheel.AddWheel(0f, -1f, WheelKind.Unknown, 10f, 0.0);
        wheel.AddWheel(0f, -0.5f, WheelKind.Trackpad, 10f, 0.016);
        Check("integer wheel event followed by a trackpad one is a trackpad", wheel.WheelNotches == 0f && wheel.WheelPixelsY < 0f,
            $"{wheel.WheelNotches}/{wheel.WheelPixelsY}");

        // 触摸板：这一帧收到多少点就走多少点，不再攒着慢慢放。
        wheel = new InputSnapshot();
        float[] batches = [24, 12, 30, 7];
        bool exact = true;
        now = 0;
        for (int i = 0; i < batches.Length; i++)
        {
            now += 1.0 / 60.0;
            wheel.BeginFrame(now);
            wheel.AddWheel(0f, batches[i], WheelKind.Trackpad, 10f, now);
            if (wheel.WheelPixelsY != batches[i] * 10f) exact = false;
        }
        Check("trackpad pixels pass through unchanged", exact, wheel.WheelPixelsY.ToString("F1"));

        // 松手不补惯性：事件停了，滚动就停在原处。
        float gain = Theme.Default.Metrics.ScrollPixelGain;
        var directScroll = new ScrollState { Y = 100f };
        var directCtx = new UiContext();
        directCtx.Input.WheelPixelsY = -30f;
        ScrollWheel.Apply(ref directScroll, directCtx, Theme.Default);
        Check("trackpad follows pixels with no goal",
            directScroll.Y == 100f + 30f * gain && directScroll.Goal is null,
            $"{directScroll.Y}/{directScroll.Goal?.ToString() ?? "null"}");
        directCtx.Input.WheelPixelsY = 0f;
        bool more = directScroll.Step(Motion.Default, 1f / 60f, 5000f, 0.5);
        Check("trackpad release adds no coast",
            !more && directScroll.Y == 100f + 30f * gain && directScroll.Velocity == 0f,
            $"{directScroll.Y}/{directScroll.Velocity}");

        // ---- 松手后的惯性 ----
        var fling = new ScrollState { Y = 100f };
        fling.Fling(1000f);
        int steps = 0;
        while (fling.Step(Motion.Default, 1f / 60f, 5000f, steps / 60.0) && steps < 600) steps++;
        Check("fling travels speed times decay", MathF.Abs(fling.Y - 100f - 280f) < 12f, (fling.Y - 100f).ToString("F1"));
        Check("fling keeps requesting frames until it stops", steps > 30 && steps < 200, steps.ToString());

        fling = new ScrollState { Y = 100f };
        fling.Fling(1000f);
        steps = 0;
        while (fling.Step(Motion.Default, 1f / 60f, 200f, steps / 60.0) && steps < 600) steps++;
        Check("fling stops at the edge", fling.Y == 200f && fling.Velocity == 0f, fling.Y.ToString());

        fling = new ScrollState { Y = 100f };
        fling.Fling(1000f);
        fling.Step(Motion.Default, 1f / 60f, 5000f, 1.0);
        float beforePause = fling.Y;
        fling.Step(Motion.Default, 1f / 60f, 5000f, 3.0);
        Check("fling is dropped after a pause", fling.Velocity == 0f && fling.Y == beforePause, fling.Y.ToString());

        // 触摸板经表格：每帧点数按增益换成位移，事件停下就停在原处。
        var tpCtx = new UiContext();
        tpCtx.Glyphs = FakeGlyphs.Create();
        var tpTable = new TableView
        {
            Columns = new[] { TableColumn.Flexible("标题") },
            RowHeight = 40f,
            HeaderHeight = 0f,
            RowCount = 1000,
            InteractionId = 999,
        };
        var tpArea = new Rect(0, 0, 300f, 200f);
        tpCtx.BeginFrame(0, 400f, 300f);
        tpCtx.Input.MouseX = 50f;
        tpCtx.Input.MouseY = 50f;
        double clock = 0;
        for (int i = 0; i < 6; i++)
        {
            clock += 1.0 / 60.0;
            tpCtx.BeginFrame(clock, 400f, 300f);
            tpCtx.Input.AddWheel(0f, -8f, WheelKind.Trackpad, 10f, clock);
            var tpUi = new Ui(tpCtx);
            tpUi.Table(tpTable, tpArea);
        }
        Check("trackpad table scroll applies the gain",
            MathF.Abs(tpTable.Scroll.Y - 480f * gain) < 0.01f, tpTable.Scroll.Y.ToString("F1"));

        float stoppedAt = tpTable.Scroll.Y;
        for (int i = 0; i < 10; i++)
        {
            clock += 1.0 / 60.0;
            tpCtx.BeginFrame(clock, 400f, 300f);
            var tpUi = new Ui(tpCtx);
            tpUi.Table(tpTable, tpArea);
        }
        Check("trackpad release keeps the list still",
            tpTable.Scroll.Y == stoppedAt && tpTable.Scroll.Velocity == 0f,
            $"{stoppedAt:F1} -> {tpTable.Scroll.Y:F1} v={tpTable.Scroll.Velocity:F0}");

        // ---- 物理像素细线 ----
        var ctx7 = new UiContext { DpiScale = 2f };
        ctx7.BeginFrame(0, 400f, 300f);
        var ui7 = new Ui(ctx7);
        ui7.Hairline(10f, 20.25f, 100f, false, Color.White);
        ref readonly var hairline = ref ui7.Vertices[0];
        Check("hairline snaps to physical grid", hairline.Y == 20.5f, hairline.Y.ToString());
        Check("hairline is one physical pixel thick", ui7.Vertices[2].Y - hairline.Y == 0.5f,
            (ui7.Vertices[2].Y - hairline.Y).ToString());

        // ---- Tab 使用上一帧的焦点注册表 ----
        var ctx8 = new UiContext();
        ctx8.BeginFrame(0, 400f, 300f);
        Interaction.RegisterFocusOrder(ctx8, 11);
        Interaction.RegisterFocusOrder(ctx8, 22);
        ctx8.BeginFrame(0.016, 400f, 300f);
        ctx8.Input.TabPressed = true;
        Interaction.HandleTabNavigation(ctx8, reverse: false);
        Check("tab selects first control from previous frame", ctx8.FocusedId == 11,
            ctx8.FocusedId.ToString());
        Interaction.RegisterFocusOrder(ctx8, 11);
        Interaction.RegisterFocusOrder(ctx8, 22);
        ctx8.BeginFrame(0.032, 400f, 300f);
        ctx8.Input.TabPressed = true;
        Interaction.HandleTabNavigation(ctx8, reverse: false);
        Check("tab advances to next control", ctx8.FocusedId == 22, ctx8.FocusedId.ToString());

        // ---- 圆/细线图元几何 ----
        var ctx9 = new UiContext();
        ctx9.BeginFrame(0, 400f, 300f);
        var ui9 = new Ui(ctx9);
        ui9.FillCircle(50f, 50f, 10f, Color.White);
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < ui9.VertexCount; i++)
        {
            float y = ui9.Vertices[i].Y;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        Check("filled circle covers full vertical diameter",
            minY <= 40f && minY >= 39f && maxY >= 60f && maxY <= 61f,
            $"y={minY}..{maxY}");

        // ---- Switch / 滚动条交互 ----
        var ctx10 = new UiContext();
        ctx10.Glyphs = FakeGlyphs.Create();
        ctx10.BeginFrame(0, 400f, 300f);
        var ui10 = new Ui(ctx10);
        bool toggle = false;
        ui10.Switch("sw", ref toggle);
        int switchId = WidgetId.Hash("sw");
        ctx10.BeginFrame(0.016, 400f, 300f);
        ctx10.Input.MouseX = 10f;
        ctx10.Input.MouseY = 10f;
        ctx10.Input.LeftDown = true;
        ctx10.Input.LeftPressed = true;
        ui10 = new Ui(ctx10);
        ui10.Switch("sw", ref toggle);

        ctx10.BeginFrame(0.032, 400f, 300f);
        ctx10.Input.MouseX = 10f;
        ctx10.Input.MouseY = 10f;
        ctx10.Input.LeftReleased = true;
        ui10 = new Ui(ctx10);
        ui10.Switch("sw", ref toggle);
        Check("switch toggles on click", toggle);
        float switchOnT = ctx10.Values.Get(switchId ^ 0x5EED, 0f);
        Check("switch value animator starts from off", switchOnT >= 0f && switchOnT < 1f,
            switchOnT.ToString());

        var scrollTable = new TableView
        {
            Columns = new[] { TableColumn.Flexible("标题") },
            RowHeight = 40f,
            HeaderHeight = 0f,
            RowCount = 1000,
            Scroll = new ScrollState { Y = 1000f },
            InteractionId = 888,
        };
        var ctx11 = new UiContext();
        ctx11.Glyphs = FakeGlyphs.Create();
        ctx11.BeginFrame(0, 400f, 300f);
        var ui11 = new Ui(ctx11);
        var tableArea = new Rect(0, 0, 300f, 200f);
        ui11.Table(scrollTable, tableArea);

        float maxScroll = scrollTable.ContentHeight - 200f;
        float trackH = 200f - 6f;
        float thumbH = MathF.Max(18f, trackH * (200f / scrollTable.ContentHeight));
        float thumbY = 3f + (trackH - thumbH) * (scrollTable.Scroll.Y / maxScroll);
        float thumbX = 300f - 6f - 3f;
        ctx11.BeginFrame(0.016, 400f, 300f);
        ctx11.Input.MouseX = thumbX + 2f;
        ctx11.Input.MouseY = thumbY + thumbH * 0.5f;
        ctx11.Input.LeftDown = true;
        ctx11.Input.LeftPressed = true;
        ui11 = new Ui(ctx11);
        ui11.Table(scrollTable, tableArea);

        ctx11.BeginFrame(1.0 / 60.0, 400f, 300f);
        ctx11.Input.MouseX = thumbX + 2f;
        ctx11.Input.MouseY = 180f;
        ctx11.Input.LeftDown = true;
        ui11 = new Ui(ctx11);
        ui11.Table(scrollTable, tableArea);
        Check("table scrollbar thumb can be dragged", scrollTable.Scroll.Y > 1000f,
            scrollTable.Scroll.Y.ToString());

        // ---- 控件表面层级 ----
        var surfaceStyle = new BoxStyle
        {
            Fill = Color.White, Border = Color.Transparent, BorderWidth = 0f,
            Radius = 0f, Padding = 0f,
        };
        var surfaceRect = new Rect(10, 10, 80, 30);

        var ctx12 = new UiContext();
        ctx12.BeginFrame(0, 400f, 300f);
        var ui12 = new Ui(ctx12);
        ui12.Box(surfaceRect, surfaceStyle);
        int plainVerts = ui12.VertexCount;

        var ctx13 = new UiContext();
        ctx13.BeginFrame(0, 400f, 300f);
        var ui13 = new Ui(ctx13);
        ui13.Surface(surfaceRect, surfaceStyle, SurfaceLevel.Base);
        Check("base surface stays flat", ui13.VertexCount == plainVerts,
            $"{ui13.VertexCount} vs {plainVerts}");

        var ctx14 = new UiContext();
        ctx14.BeginFrame(0, 400f, 300f);
        var ui14 = new Ui(ctx14);
        ui14.Surface(surfaceRect, surfaceStyle, SurfaceLevel.Raised);
        int raisedVerts = ui14.VertexCount;
        Check("raised surface adds highlight and shade", raisedVerts == plainVerts + 8,
            $"{raisedVerts} vs {plainVerts}");

        var ctx15 = new UiContext();
        ctx15.BeginFrame(0, 400f, 300f);
        var ui15 = new Ui(ctx15);
        ui15.Surface(surfaceRect, surfaceStyle, SurfaceLevel.Raised, 0f, 1f);
        Check("pressed surface drops the top highlight", ui15.VertexCount == plainVerts + 4,
            $"{ui15.VertexCount} vs {plainVerts}");

        var ctx16 = new UiContext();
        ctx16.BeginFrame(0, 400f, 300f);
        var ui16 = new Ui(ctx16);
        ui16.Surface(surfaceRect, surfaceStyle, SurfaceLevel.Sunken);
        // 凹陷面上沿是暗线：第一个内描边 quad 的颜色接近黑。
        ref readonly var sunkenTop = ref ui16.Vertices[plainVerts];
        Check("sunken surface shades its top edge", sunkenTop.R < 0.25f && sunkenTop.A > 0.05f,
            $"r={sunkenTop.R} a={sunkenTop.A}");

        var ctx17 = new UiContext();
        ctx17.BeginFrame(0, 400f, 300f);
        var ui17 = new Ui(ctx17);
        ui17.CaretDown(20f, 20f, 8f, 1.5f, Color.White);
        // 每段线按外扩、真实、内缩叠三层做边缘抗锯齿
        Check("caret is two feathered segments", ui17.VertexCount == 24, ui17.VertexCount.ToString());
        Check("feather layers fade outward",
            MathF.Abs(ui17.Vertices[0].A - 0.25f) < 0.01f &&
            MathF.Abs(ui17.Vertices[4].A - 0.667f) < 0.01f &&
            ui17.Vertices[8].A > 0.99f,
            $"{ui17.Vertices[0].A:F2}/{ui17.Vertices[4].A:F2}/{ui17.Vertices[8].A:F2}");

        // ---- 进度条 / 标签页指示条连续推进 ----
        var ctx18 = new UiContext();
        ctx18.Glyphs = FakeGlyphs.Create();
        ctx18.BeginFrame(0, 400f, 300f);
        var ui18 = new Ui(ctx18);
        ui18.ProgressBar(0f, 8f, new Rect(0, 0, 200, 8), null, 4242);
        ctx18.BeginFrame(0.016, 400f, 300f);
        ui18 = new Ui(ctx18);
        ui18.ProgressBar(1f, 8f, new Rect(0, 0, 200, 8), null, 4242);
        float progressT = ctx18.Values.Get(4242, -1f);
        Check("progress bar eases toward target", progressT > 0f && progressT < 1f,
            progressT.ToString());

        var ctx19 = new UiContext();
        ctx19.Glyphs = FakeGlyphs.Create();
        ctx19.BeginFrame(0, 400f, 300f);
        var ui19 = new Ui(ctx19);
        string[] tabLabels = { "一", "二", "三" };
        ui19.Tabs("tabs", tabLabels, 0);
        ctx19.BeginFrame(0.016, 400f, 300f);
        ui19 = new Ui(ctx19);
        ui19.Tabs("tabs", tabLabels, 2);
        float indicatorPos = ctx19.Values.Get(WidgetId.Hash("tabs") ^ 0x54414253, -1f);
        Check("tab indicator slides between tabs", indicatorPos > 0f && indicatorPos < 2f,
            indicatorPos.ToString());

        // ---- 慢速滚动：滚轮事件空档帧不能让悬停闪回（播放图标逐帧闪） ----
        var slowCtx = new UiContext();
        slowCtx.Glyphs = FakeGlyphs.Create();
        var slowTable = new TableView
        {
            Columns = new[] { TableColumn.Flexible("标题") },
            RowHeight = 40f,
            HeaderHeight = 0f,
            RowCount = 1000,
            InteractionId = 1002,
        };
        bool pointerRowHovered = false;
        slowTable.RowRenderer = (ref Ui u, TableView v, in TableRowInfo row) =>
        {
            if (row.Row.Y <= 50f && 50f < row.Row.Bottom) pointerRowHovered = row.Hovered;
        };
        var slowArea = new Rect(0, 0, 300f, 200f);
        double slowClock = 0;
        slowCtx.BeginFrame(slowClock, 400f, 300f);
        slowCtx.Input.MouseX = 50f;
        slowCtx.Input.MouseY = 50f;
        var slowUi = new Ui(slowCtx);
        slowUi.Table(slowTable, slowArea);
        Check("pointer row starts hovered", pointerRowHovered && !slowCtx.ScrollActive,
            $"active={slowCtx.ScrollActive} hover={pointerRowHovered}");

        slowClock = 1.0 / 60.0;
        slowCtx.BeginFrame(slowClock, 400f, 300f);
        slowCtx.Input.MouseX = 50f;
        slowCtx.Input.MouseY = 50f;
        slowCtx.Input.AddWheel(0f, -1f, WheelKind.Trackpad, 10f, slowClock);
        slowUi = new Ui(slowCtx);
        slowUi.Table(slowTable, slowArea);
        Check("wheel frame suppresses hover", slowCtx.ScrollActive && !pointerRowHovered,
            $"active={slowCtx.ScrollActive} hover={pointerRowHovered}");

        slowClock = 2.0 / 60.0;
        slowCtx.BeginFrame(slowClock, 400f, 300f);
        slowCtx.Input.MouseX = 50f;
        slowCtx.Input.MouseY = 50f;
        slowUi = new Ui(slowCtx);
        slowUi.Table(slowTable, slowArea);
        Check("scroll hover stays suppressed through slow event gap",
            slowCtx.ScrollActive && !pointerRowHovered,
            $"active={slowCtx.ScrollActive} hover={pointerRowHovered}");

        slowClock = 1.0 / 60.0 + 0.2;
        slowCtx.BeginFrame(slowClock, 400f, 300f);
        slowCtx.Input.MouseX = 50f;
        slowCtx.Input.MouseY = 50f;
        slowUi = new Ui(slowCtx);
        slowUi.Table(slowTable, slowArea);
        Check("hover returns after scroll settles", !slowCtx.ScrollActive && pointerRowHovered,
            $"active={slowCtx.ScrollActive} hover={pointerRowHovered}");
    }

    private static void ScaleGovernanceChecks()
    {
        Console.WriteLine("[Scale governance]");

        var m = Metrics.Default;
        var scaled = m.Scaled(1.5f);
        Check("metrics scale geometry",
            MathF.Abs(scaled.ControlHeight - m.ControlHeight * 1.5f) < 0.001f);
        Check("metrics keep physical border", scaled.BorderWidth == m.BorderWidth);
        Check("metrics keep drag threshold", scaled.DragThreshold == m.DragThreshold);
        Check("metrics scale control tokens",
            MathF.Abs(scaled.CheckboxSize - m.CheckboxSize * 1.5f) < 0.001f &&
            MathF.Abs(scaled.SliderKnobRadius - m.SliderKnobRadius * 1.5f) < 0.001f);
        Check("metrics identity at scale 1", m.Scaled(1f).Equals(m));

        var ts = TypeScale.Default;
        var tsScaled = ts.Scaled(2f);
        Check("type scale doubles sizes",
            MathF.Abs(tsScaled.BaseSize - ts.BaseSize * 2f) < 0.001f &&
            MathF.Abs(tsScaled.Smallest - ts.Smallest * 2f) < 0.001f);
        Check("type scale keeps ratios",
            MathF.Abs(tsScaled.ScaleFor(24f) - ts.ScaleFor(12f)) < 0.0001f);

        var theme = Theme.Dark.WithScale(1.25f);
        Check("theme scale keeps palette", theme.Palette.Equals(Theme.Dark.Palette));
        Check("theme scale scales metrics",
            MathF.Abs(theme.Metrics.ControlHeight - Theme.Dark.Metrics.ControlHeight * 1.25f) < 0.001f);
        Check("theme scale scales type ladder",
            MathF.Abs(theme.TypeScale.BaseSize - Theme.Dark.TypeScale.BaseSize * 1.25f) < 0.001f);

        // 控件内部尺寸来自 Metrics token，不再按控件高度现算。
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        bool flag = false;
        ui.Checkbox("c", "x", ref flag);
        float boxWidth = ui.Vertices[1].X - ui.Vertices[0].X;
        Check("checkbox uses metrics token",
            MathF.Abs(boxWidth - Metrics.Default.CheckboxSize) < 0.01f, boxWidth.ToString());
    }

    // 固定字宽整形器：验证 MeasureText 确实走 ITextShaper 边界。
    private sealed class FixedWidthShaper : Spica.Runtime.ITextShaper
    {
        private readonly float _advance;
        public FixedWidthShaper(float advance) => _advance = advance;

        public float Measure(ReadOnlySpan<char> text, in Spica.Runtime.TextShapeRequest request)
            => text.Length * _advance;

        public int Shape(ReadOnlySpan<char> text, in Spica.Runtime.TextShapeRequest request,
            Span<Spica.Runtime.ShapedGlyph> output)
        {
            int count = 0;
            for (int i = 0; i < text.Length && count < output.Length; i++)
                output[count++] = new Spica.Runtime.ShapedGlyph(i, text[i], _advance);
            return count;
        }
    }

    private sealed class RecordingChrome : IWindowChrome
    {
        public WindowChromeCapabilities Caps => new()
        {
            SupportsSystemButtons = true,
            SupportsOverlayContent = true,
        };

        public WindowChromeOptions Options { get; private set; } = WindowChromeOptions.Default;
        public float TitleBarHeight => 0f;
        public Rect SystemButtons = new(0f, 0f, 72f, 28f);
        public Rect SystemButtonRegion => Options.TitleBar == TitleBarStyle.Overlay
            ? SystemButtons
            : default;

        public int CaptionCount;
        public int InteractiveCount;
        public Rect LastCaption;
        public Rect LastInteractive;
        public int SystemButtonCount;
        public CaptionButtonKind LastSystemButtonKind;
        public Rect LastSystemButton;
        public int DragCount;
        public float DragX;
        public float DragY;
        public int ZoomCount;
        public int MinimizeCount;
        public int CloseCount;

        public void Apply(in WindowChromeOptions options) => Options = options;

        public void BeginFrame()
        {
            CaptionCount = 0;
            InteractiveCount = 0;
            SystemButtonCount = 0;
        }

        public void AddCaptionRegion(in Rect r) { CaptionCount++; LastCaption = r; }
        public void AddInteractiveRegion(in Rect r) { InteractiveCount++; LastInteractive = r; }
        public void AddSystemButtonRegion(CaptionButtonKind kind, in Rect r)
        {
            SystemButtonCount++;
            LastSystemButtonKind = kind;
            LastSystemButton = r;
        }
        public void BeginDrag(float x, float y) { DragCount++; DragX = x; DragY = y; }
        public void ToggleMaximize() => ZoomCount++;
        public void Minimize() => MinimizeCount++;
        public void Close() => CloseCount++;
    }

    private static void InputScripting()
    {
        Console.WriteLine("[Input/scripting]");
        var scripted = new InputSnapshot
        {
            MouseX = 12.5f,
            MouseY = 34.5f,
            LeftDown = true,
            LeftPressed = true,
        };
        scripted.AppendText("中");

        var frame = new InputSnapshot();
        frame.CopyFrom(scripted);
        Check("scripted mouse copied", frame.MouseX == 12.5f && frame.MouseY == 34.5f);
        Check("scripted click copied", frame.LeftDown && frame.LeftPressed);
        Check("scripted text copied", frame.TextInput.SequenceEqual("中"));
    }

    private static void VirtualAndReorderListChecks()
    {
        Console.WriteLine("[VirtualList/list]");
        const float W = 400f, H = 300f;
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();

        int drawn = 0;
        int firstDrawn = int.MaxValue, lastDrawn = -1;
        var list = new VirtualListView
        {
            Count = 1000,
            RowHeight = 20f,
            Overscan = 2,
        };
        list.RowRenderer = (ref Ui u, in VirtualRowInfo info) =>
        {
            drawn++;
            if (info.Index < firstDrawn) firstDrawn = info.Index;
            if (info.Index > lastDrawn) lastDrawn = info.Index;
        };
        int selectionChanged = -1;
        list.OnSelectionChanged = i => selectionChanged = i;

        ctx.BeginFrame(0, W, H);
        var ui = new Ui(ctx);
        ui.VirtualList("vl", list, new Rect(0, 0, 200, 100));
        Check("virtual list draws only visible rows plus overscan",
            drawn == 7 && firstDrawn == 0 && lastDrawn == 6 && list.FirstVisible == 0 && list.LastVisible == 7,
            $"drawn={drawn} {firstDrawn}..{lastDrawn} bounds={list.FirstVisible}..{list.LastVisible}");

        drawn = 0;
        firstDrawn = int.MaxValue;
        lastDrawn = -1;
        list.ScrollTo(500, 100f);
        ctx.BeginFrame(0.1, W, H);
        ui = new Ui(ctx);
        ui.VirtualList("vl", list, new Rect(0, 0, 200, 100));
        Check("virtual list scroll to index jumps and clips",
            list.FirstVisible == 498 && list.LastVisible == 507 && drawn == 9,
            $"first={list.FirstVisible} last={list.LastVisible} drawn={drawn}");

        list.ScrollTo(0, 100f);
        list.SelectedIndex = 0;
        int baseId = WidgetId.Hash("vl");
        ctx.FocusedId = Interaction.Mix(baseId, 0);
        ctx.BeginFrame(0.2, W, H);
        ctx.Input.DownPressedKey = true;
        ui = new Ui(ctx);
        ui.VirtualList("vl", list, new Rect(0, 0, 200, 100));
        Check("virtual list keyboard moves selection and focus",
            list.SelectedIndex == 1 && selectionChanged == 1
            && ctx.FocusedId == Interaction.Mix(baseId, 1),
            $"sel={list.SelectedIndex} changed={selectionChanged} focus={ctx.FocusedId}");

        list.ScrollTo(500, 100f);
        list.EnsureVisible(10, 100f);
        Check("virtual list ensure visible sets scroll goal",
            list.Scroll.Goal is { } goal && MathF.Abs(goal - 200f) < 0.01f,
            list.Scroll.Goal?.ToString() ?? "null");

        // 互换行：拖动阈值、放置指示、松手回调与点击选中
        var reorder = new ReorderableListView
        {
            Count = 5,
            RowHeight = 20f,
            Overscan = 0,
        };
        int rowsDrawn = 0;
        int moveFrom = -1, moveTo = -1, clicked = -1;
        reorder.RowRenderer = (ref Ui u, in ReorderRowInfo info) => rowsDrawn++;
        reorder.OnMove = (from, to) => { moveFrom = from; moveTo = to; };
        reorder.OnRowClicked = i => clicked = i;

        var ctx2 = new UiContext();
        ctx2.Glyphs = FakeGlyphs.Create();
        ctx2.BeginFrame(0, W, H);
        ctx2.Input.MouseX = 50f;
        ctx2.Input.MouseY = 30f;
        ctx2.Input.LeftPressed = true;
        ctx2.Input.LeftDown = true;
        var ui2 = new Ui(ctx2);
        ui2.ReorderableList("rl", reorder, new Rect(0, 0, 200, 100));
        Check("reorder press starts drag tracking",
            reorder.DragIndex == 1 && !reorder.IsDragging && rowsDrawn == 5,
            $"drag={reorder.DragIndex} dragging={reorder.IsDragging} rows={rowsDrawn}");

        rowsDrawn = 0;
        ctx2.BeginFrame(0.1, W, H);
        ctx2.Input.MouseX = 50f;
        ctx2.Input.MouseY = 70f;
        ctx2.Input.LeftDown = true;
        ui2 = new Ui(ctx2);
        ui2.ReorderableList("rl", reorder, new Rect(0, 0, 200, 100));
        Check("reorder drag past threshold shows drop target",
            reorder.IsDragging && reorder.DropIndex == 3 && reorder.InsertIndex == 4,
            $"dragging={reorder.IsDragging} drop={reorder.DropIndex} insert={reorder.InsertIndex}");

        ctx2.BeginFrame(0.2, W, H);
        ctx2.Input.MouseX = 50f;
        ctx2.Input.MouseY = 70f;
        ctx2.Input.LeftReleased = true;
        ctx2.Input.LeftDown = false;
        ui2 = new Ui(ctx2);
        ui2.ReorderableList("rl", reorder, new Rect(0, 0, 200, 100));
        Check("reorder drop calls OnMove with target row",
            moveFrom == 1 && moveTo == 3 && reorder.DragIndex == -1 && !reorder.IsDragging,
            $"from={moveFrom} to={moveTo} drag={reorder.DragIndex}");

        ctx2.BeginFrame(0.3, W, H);
        ctx2.Input.MouseX = 50f;
        ctx2.Input.MouseY = 10f;
        ctx2.Input.LeftPressed = true;
        ctx2.Input.LeftDown = true;
        ui2 = new Ui(ctx2);
        ui2.ReorderableList("rl", reorder, new Rect(0, 0, 200, 100));
        ctx2.BeginFrame(0.4, W, H);
        ctx2.Input.MouseX = 50f;
        ctx2.Input.MouseY = 10f;
        ctx2.Input.LeftReleased = true;
        ctx2.Input.LeftDown = false;
        ui2 = new Ui(ctx2);
        ui2.ReorderableList("rl", reorder, new Rect(0, 0, 200, 100));
        Check("reorder click selects row without moving",
            clicked == 0 && reorder.SelectedIndex == 0 && moveFrom == 1 && moveTo == 3,
            $"clicked={clicked} selected={reorder.SelectedIndex}");

        // 边缘自动滚动
        var auto = new ReorderableListView { Count = 50, RowHeight = 20f, Overscan = 0 };
        auto.RowRenderer = (ref Ui u, in ReorderRowInfo info) => { };
        var ctx3 = new UiContext();
        ctx3.Glyphs = FakeGlyphs.Create();
        ctx3.BeginFrame(0, W, H);
        ctx3.Input.MouseX = 50f;
        ctx3.Input.MouseY = 10f;
        ctx3.Input.LeftPressed = true;
        ctx3.Input.LeftDown = true;
        var ui3 = new Ui(ctx3);
        ui3.ReorderableList("auto", auto, new Rect(0, 0, 200, 100));
        ctx3.BeginFrame(0.1, W, H);
        ctx3.Input.MouseX = 50f;
        ctx3.Input.MouseY = 95f;
        ctx3.Input.LeftDown = true;
        ui3 = new Ui(ctx3);
        ui3.ReorderableList("auto", auto, new Rect(0, 0, 200, 100));
        Check("reorder auto scrolls near viewport edge",
            auto.IsDragging && auto.Scroll.Y > 0.5f, $"scroll={auto.Scroll.Y:F2}");
    }

    private static void VirtualWindowChecks()
    {
        Console.WriteLine("[VirtualList/window]");
        var win = new VirtualWindow(rowHeight: 20, overscan: 2);
        var r = win.Range(scrollY: 100, viewportHeight: 100, count: 100);
        Check("virtual first includes overscan", r.First == 3, r.ToString());
        Check("virtual last includes viewport + overscan", r.Last > 10 && r.Last <= 100, r.ToString());

        bool changed = win.Poll(100, 100, 100, 1, out int a, out int b);
        bool same = win.Poll(100, 100, 100, 1, out _, out _);
        bool versioned = win.Poll(100, 100, 100, 2, out _, out _);
        Check("virtual poll detects first", changed && a == r.First && b == r.Last);
        Check("virtual poll skips identical", !same);
        Check("virtual poll sees version", versioned);
    }

    private static void InteractionAnimation()
    {
        Console.WriteLine("[InteractionAnimator]");
        var ctx = new UiContext();
        var anim = new InteractionAnimator(64);
        ctx.BeginFrame(0, 400, 300);

        int key = WidgetId.Hash("btn");

        // 首次登记时按当前状态初始化（hovered=true 直接为 1），
        // 所以要先以未悬停状态登记，再验证上升过程。
        anim.Advance(ctx, key, hovered: false, pressed: false, 1f / 120f, ctx.Theme.Motion);
        anim.Get(key, out float h0, out _);

        for (int i = 0; i < 30; i++)
        {
            ctx.BeginFrame(ctx.Now + 1.0 / 120.0, 400, 300);
            anim.Advance(ctx, key, hovered: true, pressed: false, 1f / 120f, ctx.Theme.Motion);
        }
        anim.Get(key, out float h1, out _);
        Check("hover ramps up", h1 > h0 && h1 > 0.9f, $"{h0:F3} -> {h1:F3}");

        for (int i = 0; i < 80; i++)
        {
            ctx.BeginFrame(ctx.Now + 1.0 / 120.0, 400, 300);
            anim.Advance(ctx, key, hovered: false, pressed: false, 1f / 120f, ctx.Theme.Motion);
        }
        anim.Get(key, out float h2, out _);
        Check("hover decays to zero", h2 < 0.01f, h2.ToString("F4"));
    }

    private static void KeyboardActivation()
    {
        Console.WriteLine("[Keyboard]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();

        // 焦点在按钮上，按 Enter 应产生 Activated
        ctx.BeginFrame(0, 400, 300);
        var ui = new Ui(ctx);
        using (ui.Column(8f)) { ui.Button("kb", "OK"); }
        int id = WidgetId.Hash("kb");
        ctx.FocusedId = id;

        ctx.BeginFrame(0.1, 400, 300);
        ctx.Input.EnterPressed = true;
        ui = new Ui(ctx);
        bool activated = false;
        using (ui.Column(8f))
        {
            var st = ui.Button("kb", "OK");
            activated = st.Activated;
        }
        Check("enter activates focused button", activated);

        // 未聚焦时不激活
        ctx.BeginFrame(0.2, 400, 300);
        ctx.FocusedId = 0;
        ctx.Input.EnterPressed = true;
        ui = new Ui(ctx);
        bool activated2 = false;
        using (ui.Column(8f)) { var st = ui.Button("kb", "OK"); activated2 = st.Activated; }
        Check("enter does nothing without focus", !activated2);

        // Space 同样
        ctx.BeginFrame(0.3, 400, 300);
        ctx.FocusedId = id;
        ctx.Input.SpacePressed = true;
        ui = new Ui(ctx);
        bool activated3 = false;
        using (ui.Column(8f)) { var st = ui.Button("kb", "OK"); activated3 = st.Activated; }
        Check("space activates focused button", activated3);
    }

    private static void VariantStyleChecks()
    {
        Console.WriteLine("[Variant styles]");

        var accent = Variant.Of("test-accent");
        var danger = Variant.Of("test-danger");
        Check("variant interning stable", accent == Variant.Of("test-accent") && !accent.IsNone);
        Check("builtin variants distinct",
            Variants.Primary != Variants.Danger && Variants.Danger != Variants.Ghost);

        var theme = Theme.Dark.WithStyles(t =>
        {
            var s = ThemeStyles.Create(t);
            s.SetButton(accent, new ButtonStyle
            {
                Body = Look.Of(new BoxStyle { Fill = t.Palette.Accent }),
                Label = Look.Of(new TextStyle { Color = Color.White }),
            });
            s.SetButton(danger, new ButtonStyle
            {
                Body = Look.Of(new BoxStyle { Fill = t.Palette.Danger }),
                Label = Look.Of(new TextStyle { Color = Color.White }),
            });
            return s;
        });

        var styles = theme.Styles;
        Check("variant style resolves", styles.GetButton(accent).Body.Normal.Fill == theme.Palette.Accent);
        Check("base style stays", styles.Button.Body.Normal.Fill == theme.Palette.SurfaceRaised);

        var scaled = theme.WithScale(1.25f);
        Check("scaled theme rebuilds styles",
            scaled.Styles.Button.Body.Normal.Radius > theme.Styles.Button.Body.Normal.Radius);

        var ctx = new UiContext(4096, 1024);
        ctx.Theme = theme;
        var ui = new Ui(ctx);

        using (ui.Variant(accent))
        {
            Check("scope resolves variant", ctx.Styles.Button().Body.Normal.Fill == theme.Palette.Accent);
            using (ui.Variant(danger))
                Check("inner variant wins", ctx.Styles.Button().Body.Normal.Fill == theme.Palette.Danger);
            Check("outer variant restored", ctx.Styles.Button().Body.Normal.Fill == theme.Palette.Accent);
        }
        Check("scope exits", ctx.Styles.Button().Body.Normal.Fill == theme.Palette.SurfaceRaised);

        var look = Look.Of(Color.Black, selected: Color.White);
        var mid = Interaction.ResolveAnimated(look, VisualState.Normal, 0f, 0f, 0.5f);
        Check("select blend is continuous", mid.A > 0 && mid.R > 0 && mid.R < 255,
            $"{mid.R},{mid.A}");
        var full = Interaction.ResolveAnimated(look, VisualState.Normal, 0f, 0f, 1f);
        Check("select blend reaches selected", full == Color.White);

        var focusLook = Look.Of(Color.Black, focused: Color.White);
        var focusMid = Interaction.ResolveAnimated(focusLook, VisualState.Normal, 0f, 0f, 0f, 0.5f);
        Check("focus blend is continuous", focusMid.R > 0 && focusMid.R < 255, focusMid.R.ToString());

        // 没定义焦点/按下样式的控件，获得焦点或被按住时不能把选中态抹掉
        var focusedSelected = Interaction.ResolveAnimated(look,
            new VisualState { Selected = true, Focused = true }, 0f, 0f);
        Check("focus keeps selected look", focusedSelected == Color.White, focusedSelected.R.ToString());
        var pressedSelected = Interaction.ResolveAnimated(look,
            new VisualState { Selected = true, Pressed = true }, 0f, 1f);
        var hoveredSelected = Interaction.ResolveAnimated(look,
            new VisualState { Selected = true, Hovered = true }, 1f, 0f);
        Check("press tints selected like hover",
            pressedSelected == hoveredSelected && pressedSelected != Color.Black,
            pressedSelected.R.ToString());
    }
}
