using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Spica.Abstractions;

public static class NativeLoader
{
    private static readonly HashSet<Assembly> Registered = new();
    private static readonly Dictionary<string, nint> Cache = new(StringComparer.Ordinal);

    public static void Register(Assembly assembly)
    {
        lock (Registered)
        {
            if (!Registered.Add(assembly)) return;
        }
        NativeLibrary.SetDllImportResolver(assembly, Resolve);
    }

    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        _ = assembly;
        _ = searchPath;
        if (libraryName is not ("SDL3" or "SDL3_ttf")) return 0;

        lock (Cache)
        {
            if (Cache.TryGetValue(libraryName, out nint cached)) return cached;

            string envVar = "SPICA_" + libraryName.ToUpperInvariant().Replace('.', '_') + "_PATH";
            string? overridePath = Environment.GetEnvironmentVariable(envVar);

            string[] candidates = CandidateNames(libraryName);
            string baseDir = AppContext.BaseDirectory;
            nint handle = 0;

            if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
                NativeLibrary.TryLoad(overridePath, out handle);

            foreach (string candidate in candidates)
            {
                if (handle != 0) break;
                string local = Path.Combine(baseDir, candidate);
                if (File.Exists(local)) NativeLibrary.TryLoad(local, out handle);
                // 不带 assembly 重载，否则会再次进入本解析器
                if (handle == 0) NativeLibrary.TryLoad(candidate, out handle);
            }

            if (handle == 0)
            {
                throw new DllNotFoundException(
                    $"找不到原生库 {libraryName}（已尝试：{string.Join(", ", candidates)}）。" +
                    $"Linux 请安装 SDL3 运行库（lib{libraryName}.so.0），或用 {envVar} 指向库文件；" +
                    "macOS / Windows 可把库放到程序目录。");
            }

            Cache[libraryName] = handle;
            return handle;
        }
    }

    public static string[] CandidateNames(string libraryName)
    {
        if (OperatingSystem.IsWindows()) return [libraryName + ".dll"];
        if (OperatingSystem.IsMacOS()) return [libraryName + ".dylib", "lib" + libraryName + ".dylib", libraryName];
        return ["lib" + libraryName + ".so.0", "lib" + libraryName + ".so", libraryName + ".so", libraryName];
    }
}
