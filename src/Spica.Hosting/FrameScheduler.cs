using System;
using System.Threading;

namespace Spica.Hosting;

// 唤醒原因只用于计数与诊断，不参与调度正确性
internal enum WakeReason : byte
{
    Input = 0,
    AppWake = 1,
    Anim = 2,
    Transition = 3,
    ImageReady = 4,
    Visibility = 5,
    Theme = 6,
}

// 按需出帧的纯逻辑：脏标记自线程安全，截止时间与等待时长计算不依赖任何平台状态，方便单测。
internal sealed class FrameScheduler
{
    // 兜底等待切片：即使漏了某个唤醒源，最多这么久也会醒来看一眼
    public const int MaxSliceMs = 250;

    private const int ReasonCount = 8;
    private int _dirty;
    private long _markCount;
    private readonly int[] _reasonMarks = new int[ReasonCount];

    public bool HasDirty => Volatile.Read(ref _dirty) != 0;

    public long MarkCount => Interlocked.Read(ref _markCount);

    public int ReasonMarks(WakeReason reason) => Volatile.Read(ref _reasonMarks[(int)reason]);

    // 可以从任意线程调用
    public void MarkDirty(WakeReason reason)
    {
        Interlocked.Exchange(ref _dirty, 1);
        Interlocked.Increment(ref _reasonMarks[(int)reason]);
        Interlocked.Increment(ref _markCount);
    }

    public bool ConsumeDirty() => Interlocked.Exchange(ref _dirty, 0) != 0;

    // 距离下一次 tick/帧还有多久要等；已到期返回 0，最长不超过 MaxSliceMs
    public static int WaitMilliseconds(double now, double nextTickAt, double nextFrameAt)
    {
        double due = Math.Min(nextTickAt, nextFrameAt);
        double ms = Math.Ceiling((due - now) * 1000.0);
        if (double.IsNaN(ms) || ms <= 0) return 0;
        if (double.IsPositiveInfinity(ms) || ms > MaxSliceMs) return MaxSliceMs;
        return (int)ms;
    }

    // 一帧渲染完后，根据本帧所有窗口汇总的 NextWake 算下一次渲染时刻。
    // 连续动画（或附属窗口可见/过渡中）按封顶帧率排；请求比一帧还早的也按一帧间隔节流，避免空转。
    public static double NextFrameDeadline(double now, double nextWakeAt, double framePeriod, bool continuous)
    {
        if (continuous) return now + framePeriod;
        if (double.IsNaN(nextWakeAt) || double.IsPositiveInfinity(nextWakeAt))
            return double.PositiveInfinity;
        double delta = nextWakeAt - now;
        if (delta < framePeriod) delta = framePeriod;
        return now + delta;
    }
}
