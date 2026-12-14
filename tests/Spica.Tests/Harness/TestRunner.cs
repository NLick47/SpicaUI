using System;
using System.Collections.Generic;

namespace Spica.Tests;

// 断言状态与执行控制：筛选、分组统计、失败清单。
// 刻意保持零依赖：测试工程只引用框架，不引第三方测试框架。
internal static class TestRunner
{
    private static readonly List<(string Label, int Total, int Failed)> _groups = new();
    private static readonly List<string> _failures = new();

    private static string _label = "";
    private static int _groupTotal;
    private static int _groupFailed;

    private static string? _filter;
    private static bool _stopOnFail;
    private static bool _quiet;

    public static int Passed { get; private set; }

    public static int Failed { get; private set; }

    public static void ParseArgs(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--filter":
                    if (i + 1 >= args.Length) throw new ArgumentException("--filter 需要一个标签片段");
                    _filter = args[++i];
                    break;
                case "--stop":
                    _stopOnFail = true;
                    break;
                case "--quiet":
                    _quiet = true;
                    break;
                case "--list":
                    break;
                default:
                    throw new ArgumentException($"未知参数：{args[i]}（可用：--filter <片段> / --list / --stop / --quiet）");
            }
        }
    }

    public static bool ShouldRun(string label)
        => _filter is null || label.Contains(_filter, StringComparison.OrdinalIgnoreCase);

    public static void BeginGroup(string label)
    {
        _label = label;
        _groupTotal = 0;
        _groupFailed = 0;
        Console.WriteLine($"== {label}");
    }

    public static void EndGroup()
    {
        _groups.Add((_label, _groupTotal, _groupFailed));
        if (_groupFailed > 0) Console.WriteLine($"-- {_label}: {_groupFailed}/{_groupTotal} 失败");
        else Console.WriteLine($"-- {_label}: {_groupTotal} 项通过");
    }

    public static void Pass(string name)
    {
        Passed++;
        _groupTotal++;
        if (!_quiet) Console.WriteLine($"  ok   {name}");
    }

    public static void Fail(string name, string? detail)
    {
        Failed++;
        _groupTotal++;
        _groupFailed++;
        _failures.Add($"{_label} :: {name}{(detail is null ? "" : $"  ({detail})")}");
        Console.WriteLine($"  FAIL {name}{(detail is null ? "" : "  -> " + detail)}");
        if (_stopOnFail) Finish();
    }

    public static void Finish()
    {
        int total = Passed + Failed;
        Console.WriteLine();

        if (_failures.Count > 0)
        {
            Console.WriteLine($"失败清单（{_failures.Count}）：");
            foreach (string f in _failures) Console.WriteLine($"  - {f}");
            Console.WriteLine();
        }

        Console.WriteLine(Failed == 0
            ? $"ALL PASSED ({total} checks)"
            : $"FAILED: {Failed} of {total} checks");
        Environment.Exit(Failed == 0 ? 0 : 1);
    }
}
