using System;
using Spica.Runtime;

namespace Spica.Hosting;

// 唯一的回放器：吃一条时间线，按"相对起点的第几帧"给时间、输入和结束动作。
//   - 录制带子（relative = false）：帧号就是进程帧号，时间用带子里记的；
//   - 动作脚本（relative = true）：从内容就绪那一帧开始算第 0 帧，时间仍用窗口时钟。
// 结束动作由回放器自己声明（Exit），宿主不需要知道"最后一帧"这种实现细节。
public sealed class TimelinePlayer : IInputSource
{
    private readonly Timeline _timeline;
    private readonly bool _relative;
    private long _start;
    private bool _began;

    public TimelinePlayer(Timeline timeline, bool relative, string? shotPath = null)
    {
        _timeline = timeline;
        _relative = relative;
        ShotPath = shotPath ?? timeline.ShotPath;
    }

    public string Name => _timeline.Name;

    public bool Finished { get; private set; }

    public string? ShotPath { get; }

    public void Begin(long frame)
    {
        if (_began) return;
        _began = true;
        _start = _relative ? frame : 0;
    }

    public double Time(long frame, double windowNow)
    {
        if (!_began) return windowNow;
        long local = frame - _start;
        if (local >= _timeline.Count)
        {
            Finished = true;
            return windowNow;
        }
        if (_relative) return windowNow;
        return _timeline.StateAt((int)local).Time;
    }

    public void Read(InputSnapshot input, long frame)
    {
        if (!_began) return;
        long local = frame - _start;
        if (local < 0 || local >= _timeline.Count) return;
        _timeline.StateAt((int)local).ApplyTo(input);
    }

    public TimelineEnd Exit(long frame)
    {
        if (!_began || ShotPath is null) return TimelineEnd.Continue;

        long local = frame - _start;
        if (local < 0) return TimelineEnd.Continue;

        // 动作脚本有显式的 shot 帧；录制带子默认落在最后一帧。
        int shot = _timeline.ShotFrame >= 0 ? _timeline.ShotFrame : _timeline.Count - 1;
        return local == shot ? TimelineEnd.Shot : TimelineEnd.Continue;
    }
}
