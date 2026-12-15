using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Spica.Native.Sdl;

internal static class NativeLoader
{
    private static readonly Dictionary<string, nint> Cache = new(StringComparer.Ordinal);

    // 模块初始化器保证本程序集第一次 P/Invoke 前注册解析器 CA2255
#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Register()
        => NativeLibrary.SetDllImportResolver(typeof(NativeLoader).Assembly, Resolve);
#pragma warning restore CA2255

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

    internal static string[] CandidateNames(string libraryName)
    {
        if (OperatingSystem.IsWindows()) return [libraryName + ".dll"];
        if (OperatingSystem.IsMacOS()) return [libraryName + ".dylib", "lib" + libraryName + ".dylib", libraryName];
        return ["lib" + libraryName + ".so.0", "lib" + libraryName + ".so", libraryName + ".so", libraryName];
    }
}
