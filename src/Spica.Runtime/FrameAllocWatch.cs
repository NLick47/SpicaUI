using System;

namespace Spica.Runtime;

public static class FrameAllocWatch
{
    public static bool Enabled;
    public static long LastFrameBytes;
    public static long PeakFrameBytes;

    private static long _last;

    public static void Sample()
    {
        if (!Enabled) return;
        long now = GC.GetAllocatedBytesForCurrentThread();
        LastFrameBytes = _last == 0 ? 0 : now - _last;
        _last = now;
        if (LastFrameBytes > PeakFrameBytes) PeakFrameBytes = LastFrameBytes;
    }

    public static void Reset()
    {
        _last = 0;
        LastFrameBytes = 0;
        PeakFrameBytes = 0;
    }
}
