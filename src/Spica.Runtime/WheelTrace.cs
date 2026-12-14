using System;
using System.IO;

namespace Spica.Runtime;

public static class WheelTrace
{
    private static readonly string? Path = Environment.GetEnvironmentVariable("SPICA_WHEEL_TRACE");

    public static bool Enabled => Path is not null;

    public static void Log(string line)
    {
        if (Path is { } path) File.AppendAllText(path, line + "\n");
    }
}
