using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Platform;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

// 测试按主题拆文件：Program.cs 只留入口与断言，具体用例在 Cases/ 下。
internal static partial class Program
{
    private static void TimelineChecks()
    {
        Console.WriteLine("[Hosting/timeline]");

        // 位序是二进制格式的一部分：这三位的下标变了，旧 tape 就会静默错位。
        var probe = new InputSnapshot { LeftDown = true, PrimaryDown = true, AnyKeyPressed = true };
        ulong bits = InputBits.Capture(probe);
        Check("bit order is stable",
            bits == ((1UL << InputBits.LeftDown) | (1UL << InputBits.PrimaryDown) | (1UL << InputBits.AnyKeyPressed))
            && InputBits.LeftDown == 0 && InputBits.PrimaryDown == 13 && InputBits.AnyKeyPressed == 23,
            $"0x{bits:X}");

        var target = new InputSnapshot();
        InputBits.Apply(target, bits);
        Check("bits round-trip", target.LeftDown && target.PrimaryDown && target.AnyKeyPressed && !target.LeftPressed,
            InputBits.Capture(target).ToString("X"));

        // 整帧往返：鼠标、滚轮、修饰键、文本、事件都要过一遍。
        var src = new InputSnapshot
        {
            MouseX = 12.5f,
            MouseY = -3f,
            WheelNotches = 2f,
            Modifiers = KeyModifiers.Shift,
        };
        src.LeftPressed = true;
        src.AppendText("照");
        var state = InputState.Capture(src, 1.25);
        var dst = new InputSnapshot();
        state.ApplyTo(dst);
        Check("input state round-trip",
            dst.MouseX == 12.5f && dst.MouseY == -3f && dst.WheelNotches == 2f && dst.LeftPressed
            && dst.Modifiers == KeyModifiers.Shift && dst.TextInput.SequenceEqual("照".AsSpan())
            && dst.Events.Length == 1,
            $"{dst.MouseX}/{dst.WheelNotches}/{dst.TextInput.Length}/{dst.Events.Length}");

        // 动作脚本编译：帧数与旧实现的逐帧语义一致。
        var wait = Timeline.CompileActions("wait:2");
        Check("wait compiles to N+1 frames", wait.Count == 3, wait.Count.ToString());

        var click = Timeline.CompileActions("click:10:20");
        bool pressed = (click.StateAt(0).Bits & (1UL << InputBits.LeftPressed)) != 0;
        bool released = (click.StateAt(1).Bits & (1UL << InputBits.LeftReleased)) != 0;
        Check("click compiles to press + release frame", click.Count == 2 && pressed && released,
            $"n={click.Count} p={pressed} r={released}");

        var shot = Timeline.CompileActions("click:10:20;shot:/tmp/x.bmp");
        Check("shot keeps its own frame and path", shot.ShotFrame == 2 && shot.ShotPath == "/tmp/x.bmp",
            $"frame={shot.ShotFrame} path={shot.ShotPath}");

        // 回放器：动作脚本从"内容就绪帧"起算，且不接管时间；shot 只在那 一帧触发。
        var player = new TimelinePlayer(Timeline.CompileActions("shot:/tmp/y.bmp"), relative: true);
        player.Begin(10);
        Check("relative player keeps the window clock", player.Time(10, 3.5) == 3.5, player.Time(10, 3.5).ToString());
        // shot 只在自己那一帧触发
        Check("shot fires on its own frame only",
            player.Exit(10) == TimelineEnd.Shot && player.Exit(11) == TimelineEnd.Continue,
            $"{player.Exit(10)}/{player.Exit(11)}");

        // 内容就绪前不套用时间线帧：否则 Begin 那帧重置起点会把开头动作重放一次
        var staged = new TimelinePlayer(Timeline.CompileActions("click:10:20;wait:1"), relative: true);
        var snap = new InputSnapshot();
        staged.Read(snap, 0);
        Check("frames before content ready are ignored", !snap.LeftDown && !snap.LeftPressed);
        staged.Begin(2);
        staged.Read(snap, 2);
        Check("timeline starts at content-ready frame",
            snap.LeftDown && snap.LeftPressed && snap.MouseX == 10f && snap.MouseY == 20f,
            $"{snap.LeftDown}/{snap.LeftPressed}/{snap.MouseX},{snap.MouseY}");
        staged.Read(snap, 3);
        Check("timeline advances once after ready", !snap.LeftDown && snap.LeftReleased);

        var earlyShot = new TimelinePlayer(Timeline.CompileActions("shot:/tmp/z.bmp"), relative: true);
        Check("relative shot waits for content-ready frame", earlyShot.Exit(0) == TimelineEnd.Continue);
        earlyShot.Begin(2);
        Check("relative shot fires after begin", earlyShot.Exit(2) == TimelineEnd.Shot);
    }



    private sealed class FakeUiWindow : IUiWindow
    {
        public bool Disposed;
        public int PumpCount;

#pragma warning disable CS0618
        public nint Renderer => 0;
#pragma warning restore CS0618
        public int LogicalWidth { get; private set; } = 200;
        public int LogicalHeight { get; private set; } = 100;
        public int PixelWidth => LogicalWidth;
        public int PixelHeight => LogicalHeight;
        public float DpiScale => 1f;
        public double Now => 0;
        public bool ShouldClose { get; set; }
        public bool Visible { get; set; }
        public Func<bool>? OnCloseRequested { get; set; }

        public void PumpEvents(InputSnapshot input) => PumpCount++;
        public void SyncTextInput(in InputSnapshot input, bool anyFocused) { }
        public void Delay(int ms) { }
        public void SetTitle(string title) { }
        public void SetLogicalSize(int width, int height)
        {
            LogicalWidth = Math.Max(1, width);
            LogicalHeight = Math.Max(1, height);
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class TestWindowApp : IWindowApp
    {
        public int AttachCount;
        public int DetachCount;
        public int DrawCount;
        public bool Posted;
        public bool Resized;
        public float DrawW;
        public float DrawH;
        public SecondaryWindow? Window;

        public void Attach(SecondaryWindow window)
        {
            AttachCount++;
            Window = window;
        }

        public void Update(in HostFrame frame)
        {
            if (Window is { } window && !Resized)
            {
                Resized = true;
                window.SetSize(123, 77);
            }
        }

        public void Draw(ref Ui ui)
        {
            DrawCount++;
            DrawW = ui.Context.ViewportW;
            DrawH = ui.Context.ViewportH;
            ui.Post(() => Posted = true);
        }

        public void Detach() => DetachCount++;
    }

    private static void SecondaryWindowChecks()
    {
        Console.WriteLine("[Hosting/secondary window]");
        var fakeWindow = new FakeUiWindow();
        var backend = new FakeBackend();
        var app = new TestWindowApp();
        var window = new SecondaryWindow(new SecondaryWindowOptions
        {
            Title = "secondary",
            Width = 200,
            Height = 100,
            AtlasSize = 512,
        }, app, fakeWindow, backend, "", animationsEnabled: false);

        Check("secondary window attaches in constructor",
            app.AttachCount == 1 && ReferenceEquals(app.Window, window));
        Check("secondary window keeps native window hidden until first frame",
            !window.Visible && fakeWindow.PumpCount == 0);

        var main = new HostFrame(0.0, 0.016f, 0, ColorScheme.Dark, new UiContext(), true);
        window.Visible = true;
        window.Frame(in main, Theme.Dark);
        Check("secondary window pumps input and draws once",
            fakeWindow.PumpCount == 1 && app.DrawCount == 1,
            $"pump={fakeWindow.PumpCount} draw={app.DrawCount}");
        Check("secondary window syncs viewport after update resize",
            app.DrawW == 123f && app.DrawH == 77f,
            $"{app.DrawW}x{app.DrawH}");
        Check("secondary window ends frame for deferred work", app.Posted);

        window.Dispose();
        window.Dispose();
        Check("secondary window detaches exactly once on first dispose",
            app.DetachCount == 1 && window.IsDisposed && fakeWindow.Disposed,
            $"detach={app.DetachCount} disposed={fakeWindow.Disposed}");
    }

    private static void SchedulerChecks()
    {
        Console.WriteLine("[Hosting/scheduler]");

        // 空闲：等待时长按最近截止时间折算
        Check("wait aligns to next tick",
            FrameScheduler.WaitMilliseconds(10.0, 10.25, double.PositiveInfinity) == 250);
        Check("frame deadline wins when earlier",
            FrameScheduler.WaitMilliseconds(10.0, 10.25, 10.02) == 20);
        // 再久也不许睡过兜底切片
        Check("wait is capped by guard slice",
            FrameScheduler.WaitMilliseconds(10.0, 15.0, double.PositiveInfinity) == FrameScheduler.MaxSliceMs);
        Check("infinite deadlines still use guard slice",
            FrameScheduler.WaitMilliseconds(10.0, double.PositiveInfinity, double.PositiveInfinity)
            == FrameScheduler.MaxSliceMs);
        Check("overdue is zero wait",
            FrameScheduler.WaitMilliseconds(10.3, 10.25, double.PositiveInfinity) == 0);

        const double frame = 1.0 / 60.0;
        // 没有窗口请求时只剩 tick，不排帧
        Check("no wake schedules no frame",
            double.IsPositiveInfinity(FrameScheduler.NextFrameDeadline(10.0, double.PositiveInfinity, frame, false)));
        // 连续动画请求 now 或比一帧更早：按一帧间隔节流，避免空转
        Check("continuous now request is paced to one frame",
            Math.Abs(FrameScheduler.NextFrameDeadline(10.0, 10.0, frame, false) - (10.0 + frame)) < 1e-9);
        Check("sub-frame request is paced to one frame",
            Math.Abs(FrameScheduler.NextFrameDeadline(10.0, 10.0 + 1.0 / 120.0, frame, false) - (10.0 + frame)) < 1e-9);
        // 未来的定时请求（光标闪烁、toast 到期）精确排到那一刻
        Check("future wake keeps its deadline",
            Math.Abs(FrameScheduler.NextFrameDeadline(10.0, 10.53, frame, false) - 10.53) < 1e-9);
        // 过渡/可见附属窗口按帧节拍连续排
        Check("continuous mode uses frame period",
            Math.Abs(FrameScheduler.NextFrameDeadline(10.0, 12.0, frame, true) - (10.0 + frame)) < 1e-9);

        var sched = new FrameScheduler();
        Check("scheduler starts clean", !sched.HasDirty && !sched.ConsumeDirty());
        // 跨线程置脏：多线程同时标记后能看到，并且只需要消费一次
        var threads = new System.Threading.Thread[4];
        for (int i = 0; i < threads.Length; i++)
        {
            threads[i] = new System.Threading.Thread(() =>
            {
                for (int k = 0; k < 1000; k++) sched.MarkDirty(WakeReason.AppWake);
            });
            threads[i].Start();
        }
        foreach (var t in threads) t.Join();
        Check("cross-thread mark is visible and consumed once",
            sched.HasDirty && sched.ConsumeDirty() && !sched.HasDirty && sched.MarkCount == 4000
            && sched.ReasonMarks(WakeReason.AppWake) == 4000,
            $"count={sched.MarkCount}");
    }
}
