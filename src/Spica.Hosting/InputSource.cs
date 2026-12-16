using System;
using Spica.Runtime;

namespace Spica.Hosting;

// 这一帧画完之后要做什么。
public enum TimelineEnd : byte
{
    Continue = 0,
    Shot = 1,
}

// 输入源：回放用。时间与输入分两次给——
//   Time() 必须在 UiContext.BeginFrame 之前决定（动画/弹簧按它推进）；
//   Read() 必须在本帧 InputSnapshot.BeginFrame 之后覆盖（否则 pressed/released 会被清掉）。
public interface IInputSource
{
    string Name { get; }

    // 输入已经放完：之后用窗口时钟和真实输入继续跑（不会卡在最后一帧）。
    bool Finished { get; }

    // 播到终点时要截的图；null = 不截。
    string? ShotPath { get; }

    // 内容就绪时由宿主调用一次：动作脚本从这里开始算第 0 帧。
    void Begin(long frame);

    // 这一帧的时间（秒）。
    double Time(long frame, double windowNow);

    // 覆盖这一帧的输入。
    void Read(InputSnapshot input, long frame);

    // 这一帧画完后要做什么；截图由宿主执行，回放器不碰文件。
    TimelineEnd Exit(long frame);
}

// 输入汇：录制用。每帧在输入最终生效后写一次。
public interface IInputSink
{
    void Write(InputSnapshot input, long frame, double now);

    // 进程退出前收尾（刷新缓冲、写文件尾）。
    void Finish();
}

// 一次性按键/按住状态打包成 64 位：录制成一行里的一个整数，回放时还原。
// 位序是二进制格式的一部分（有单测锁定），只能追加，不能重排。
public static class InputBits
{
    public const int Capacity = 33;

    public const int LeftDown = 0;
    public const int LeftPressed = 1;
    public const int LeftReleased = 2;
    public const int RightDown = 3;
    public const int RightPressed = 4;
    public const int MiddleDown = 5;
    public const int MiddlePressed = 6;
    public const int MiddleReleased = 7;
    // 8 号位原为滚轮松手，已废弃；保留占位，后面的位序号不能变
    public const int WheelReleased = 8;
    public const int ShiftDown = 9;
    public const int CtrlDown = 10;
    public const int AltDown = 11;
    public const int GuiDown = 12;
    public const int PrimaryDown = 13;
    public const int TabPressed = 14;
    public const int EnterPressed = 15;
    public const int EscapePressed = 16;
    public const int BackspacePressed = 17;
    public const int DeletePressed = 18;
    public const int LeftPressedKey = 19;
    public const int RightPressedKey = 20;
    public const int HomePressed = 21;
    public const int EndPressed = 22;
    public const int AnyKeyPressed = 23;
    public const int SelectAllPressed = 24;
    public const int CopyPressed = 25;
    public const int PastePressed = 26;
    public const int CutPressed = 27;
    public const int UndoPressed = 28;
    public const int CtrlAPressed = 29;
    public const int SpacePressed = 30;
    public const int UpPressedKey = 31;
    public const int DownPressedKey = 32;
    public const int RedoPressed = 33;

    public static ulong Capture(in InputSnapshot s)
    {
        ulong b = 0;
        if (s.LeftDown) b |= 1UL << LeftDown;
        if (s.LeftPressed) b |= 1UL << LeftPressed;
        if (s.LeftReleased) b |= 1UL << LeftReleased;
        if (s.RightDown) b |= 1UL << RightDown;
        if (s.RightPressed) b |= 1UL << RightPressed;
        if (s.MiddleDown) b |= 1UL << MiddleDown;
        if (s.MiddlePressed) b |= 1UL << MiddlePressed;
        if (s.MiddleReleased) b |= 1UL << MiddleReleased;
        if (s.ShiftDown) b |= 1UL << ShiftDown;
        if (s.CtrlDown) b |= 1UL << CtrlDown;
        if (s.AltDown) b |= 1UL << AltDown;
        if (s.GuiDown) b |= 1UL << GuiDown;
        if (s.PrimaryDown) b |= 1UL << PrimaryDown;
        if (s.TabPressed) b |= 1UL << TabPressed;
        if (s.EnterPressed) b |= 1UL << EnterPressed;
        if (s.EscapePressed) b |= 1UL << EscapePressed;
        if (s.BackspacePressed) b |= 1UL << BackspacePressed;
        if (s.DeletePressed) b |= 1UL << DeletePressed;
        if (s.LeftPressedKey) b |= 1UL << LeftPressedKey;
        if (s.RightPressedKey) b |= 1UL << RightPressedKey;
        if (s.HomePressed) b |= 1UL << HomePressed;
        if (s.EndPressed) b |= 1UL << EndPressed;
        if (s.AnyKeyPressed) b |= 1UL << AnyKeyPressed;
        if (s.SelectAllPressed) b |= 1UL << SelectAllPressed;
        if (s.CopyPressed) b |= 1UL << CopyPressed;
        if (s.PastePressed) b |= 1UL << PastePressed;
        if (s.CutPressed) b |= 1UL << CutPressed;
        if (s.UndoPressed) b |= 1UL << UndoPressed;
        if (s.CtrlAPressed) b |= 1UL << CtrlAPressed;
        if (s.SpacePressed) b |= 1UL << SpacePressed;
        if (s.UpPressedKey) b |= 1UL << UpPressedKey;
        if (s.DownPressedKey) b |= 1UL << DownPressedKey;
        if (s.RedoPressed) b |= 1UL << RedoPressed;
        return b;
    }

    public static void Apply(InputSnapshot s, ulong b)
    {
        s.LeftDown = (b & (1UL << LeftDown)) != 0;
        s.LeftPressed = (b & (1UL << LeftPressed)) != 0;
        s.LeftReleased = (b & (1UL << LeftReleased)) != 0;
        s.RightDown = (b & (1UL << RightDown)) != 0;
        s.RightPressed = (b & (1UL << RightPressed)) != 0;
        s.MiddleDown = (b & (1UL << MiddleDown)) != 0;
        s.MiddlePressed = (b & (1UL << MiddlePressed)) != 0;
        s.MiddleReleased = (b & (1UL << MiddleReleased)) != 0;
        s.ShiftDown = (b & (1UL << ShiftDown)) != 0;
        s.CtrlDown = (b & (1UL << CtrlDown)) != 0;
        s.AltDown = (b & (1UL << AltDown)) != 0;
        s.GuiDown = (b & (1UL << GuiDown)) != 0;
        s.PrimaryDown = (b & (1UL << PrimaryDown)) != 0;
        s.TabPressed = (b & (1UL << TabPressed)) != 0;
        s.EnterPressed = (b & (1UL << EnterPressed)) != 0;
        s.EscapePressed = (b & (1UL << EscapePressed)) != 0;
        s.BackspacePressed = (b & (1UL << BackspacePressed)) != 0;
        s.DeletePressed = (b & (1UL << DeletePressed)) != 0;
        s.LeftPressedKey = (b & (1UL << LeftPressedKey)) != 0;
        s.RightPressedKey = (b & (1UL << RightPressedKey)) != 0;
        s.HomePressed = (b & (1UL << HomePressed)) != 0;
        s.EndPressed = (b & (1UL << EndPressed)) != 0;
        s.AnyKeyPressed = (b & (1UL << AnyKeyPressed)) != 0;
        s.SelectAllPressed = (b & (1UL << SelectAllPressed)) != 0;
        s.CopyPressed = (b & (1UL << CopyPressed)) != 0;
        s.PastePressed = (b & (1UL << PastePressed)) != 0;
        s.CutPressed = (b & (1UL << CutPressed)) != 0;
        s.UndoPressed = (b & (1UL << UndoPressed)) != 0;
        s.CtrlAPressed = (b & (1UL << CtrlAPressed)) != 0;
        s.SpacePressed = (b & (1UL << SpacePressed)) != 0;
        s.UpPressedKey = (b & (1UL << UpPressedKey)) != 0;
        s.DownPressedKey = (b & (1UL << DownPressedKey)) != 0;
        s.RedoPressed = (b & (1UL << RedoPressed)) != 0;
    }
}
