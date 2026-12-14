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
        Check("shot fires on its own frame only",
            player.Exit(10) == TimelineEnd.Shot && player.Exit(11) == TimelineEnd.Continue,
            $"{player.Exit(10)}/{player.Exit(11)}");
    }
}
