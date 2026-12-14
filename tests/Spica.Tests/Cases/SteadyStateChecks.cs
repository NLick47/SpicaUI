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

// 稳态护栏：把"零分配 / 零增长 / 缓存不再重测"从人工看日志变成断言。
// 这类指标不随机器性能漂移，却能精准拦住"迭代中偷偷加了每帧分配"。
internal static partial class Program
{
    private static void SteadyStateChecks()
    {
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        FrameAllocWatch.Enabled = true;
        FrameAllocWatch.Reset();

        const int Warmup = 3;
        const int Frames = 60;
        long peak = 0;
        int layoutMisses = 0;

        for (int i = 0; i < Frames; i++)
        {
            ctx.BeginFrame(i / 60.0, 400f, 300f);
            var ui = new Ui(ctx);
            using (ui.Column(new Rect(0f, 0f, 400f, 300f), 8f))
            {
                ui.Text("steady state", new Rect(0f, 0f, 200f, 20f));
                using (ui.Row(8f))
                {
                    ui.Button("sa", "A");
                    ui.Button("sb", "B");
                }
                using (ui.ScrollView("steady-list", 120f, DrawSteadyList)) { }
            }
            ui.EndFrame();

            if (i < Warmup) continue;
            if (FrameAllocWatch.LastFrameBytes > peak) peak = FrameAllocWatch.LastFrameBytes;
            layoutMisses += ctx.Layout.Misses;
        }

        FrameAllocWatch.Enabled = false;

        Check("steady state allocates nothing per frame", peak == 0, $"{peak} bytes");
        Check("steady state stops re-measuring scroll content", layoutMisses == 0, $"misses={layoutMisses}");

        int growths = ctx.Diagnostics.VertexBufferGrowths + ctx.Diagnostics.TextArenaGrowths
                      + ctx.Diagnostics.LayoutStackGrowths + ctx.Diagnostics.FocusOrderGrowths
                      + ctx.Diagnostics.ClipStackGrowths + ctx.Diagnostics.ClipSpanGrowths
                      + ctx.Diagnostics.TextRunGrowths;
        Check("no capacity growth after warmup", growths == 0, ctx.Diagnostics.GrowCounters);
    }

    // 内容用固定委托：避免每帧分配（ScrollView 的 build 是委托）。
    private static void DrawSteadyList(ref Ui ui)
    {
        for (int i = 0; i < 10; i++)
            ui.Slot(SizeSpec.FillRemaining(), SizeSpec.Fixed(24f));
    }
}
