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

// 契约快照：public API 面一旦变化就必须显式更新基线。
// 框架最隐蔽的回归不是算错数，而是"删了一个没人调用的公开成员"——测试全绿、API 已破。
internal static partial class Program
{
    private static readonly string[] ContractAssemblies =
    [
        "Spica.Abstractions", "Spica.Runtime", "Spica.Widgets",
        "Spica.Render", "Spica.Render.Sdl", "Spica.Platform", "Spica.Text", "Spica.Hosting",
    ];

    private static void ApiSurfaceChecks()
    {
        string root = RepoRoot();
        string path = Path.Combine(root, "tests", "contracts", "public-api.txt");
        string actual = BuildApiSurface();

        if (Environment.GetEnvironmentVariable("SPICA_UPDATE_API") is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            Check("api surface baseline rewritten", true, path);
            return;
        }

        if (!File.Exists(path))
        {
            Check("api surface baseline exists", false, $"缺 {path}；用 SPICA_UPDATE_API=1 生成");
            return;
        }

        string expected = File.ReadAllText(path).Replace("\r\n", "\n");
        if (expected == actual)
        {
            Check("public api surface unchanged", true);
            return;
        }

        string[] a = expected.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string[] b = actual.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var missing = new List<string>();
        var added = new List<string>();
        Diff(a, b, missing, added);

        var detail = new StringBuilder();
        detail.Append($"删除 {missing.Count} / 新增 {added.Count}");
        for (int i = 0; i < Math.Min(3, missing.Count); i++) detail.Append($"\n      - {missing[i]}");
        for (int i = 0; i < Math.Min(3, added.Count); i++) detail.Append($"\n      + {added[i]}");
        detail.Append("\n      确认是想要的变化后：SPICA_UPDATE_API=1 dotnet run --project tests/Spica.Tests");
        Check("public api surface unchanged", false, detail.ToString());
    }

    private static void Diff(string[] expected, string[] actual, List<string> missing, List<string> added)
    {
        var left = new HashSet<string>(expected);
        var right = new HashSet<string>(actual);
        foreach (string line in expected)
            if (!right.Contains(line)) missing.Add(line);
        foreach (string line in actual)
            if (!left.Contains(line)) added.Add(line);
    }

    // 导出的签名清单：类型 + 构造/方法/属性/字段/事件，逐行排序。
    // 只记录"签名"，不记录实现；记录的是源码兼容面，够挡住无声破坏。
    private static string BuildApiSurface()
    {
        var lines = new List<string>();
        foreach (string name in ContractAssemblies)
        {
            Assembly? asm = TryLoad(name);
            if (asm is null)
            {
                lines.Add($"! assembly {name} missing");
                continue;
            }

            foreach (Type type in asm.GetExportedTypes())
            {
                if (type.Name.Contains('<')) continue;
                lines.Add($"T {TypeName(type)}");
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static
                                           | BindingFlags.DeclaredOnly;

                foreach (ConstructorInfo c in type.GetConstructors(flags))
                    lines.Add($"C {TypeName(type)}({Params(c.GetParameters())})");

                foreach (MethodInfo m in type.GetMethods(flags))
                {
                    if (m.IsSpecialName && !m.Name.StartsWith("op_", StringComparison.Ordinal)) continue;
                    lines.Add($"M {TypeName(type)}.{m.Name}({Params(m.GetParameters())}) -> {TypeName(m.ReturnType)}");
                }

                foreach (PropertyInfo p in type.GetProperties(flags))
                    lines.Add($"P {TypeName(type)}.{p.Name} : {TypeName(p.PropertyType)}");

                foreach (FieldInfo f in type.GetFields(flags))
                    lines.Add($"F {TypeName(type)}.{f.Name} : {TypeName(f.FieldType)}");

                foreach (EventInfo e in type.GetEvents(flags))
                    lines.Add($"E {TypeName(type)}.{e.Name} : {TypeName(e.EventHandlerType ?? typeof(void))}");
            }
        }

        lines.Sort(StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.Append("# public API 快照。改动公共面后：SPICA_UPDATE_API=1 dotnet run --project tests/Spica.Tests\n");
        foreach (string line in lines) sb.Append(line).Append('\n');
        return sb.ToString();
    }

    private static Assembly? TryLoad(string name)
    {
        try { return Assembly.Load(new AssemblyName(name)); }
        catch { return null; }
    }

    private static string Params(ParameterInfo[] ps)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < ps.Length; i++)
        {
            if (i > 0) sb.Append(", ");
            ParameterInfo p = ps[i];
            if (p.ParameterType.IsByRef) sb.Append(p.IsOut ? "out " : p.IsIn ? "in " : "ref ");
            sb.Append(TypeName(p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType));
        }
        return sb.ToString();
    }

    private static string TypeName(Type t)
    {
        if (t.IsGenericType)
        {
            string name = t.GetGenericTypeDefinition().FullName ?? t.Name;
            int tick = name.IndexOf('`');
            if (tick >= 0) name = name[..tick];
            name += "<";
            Type[] args = t.GetGenericArguments();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) name += ",";
                name += TypeName(args[i]);
            }
            return name + ">";
        }
        return t.FullName ?? t.Name;
    }

    // 从测试输出目录往上找仓库根（找 Spica.slnx），不依赖运行目录。
    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(Path.GetFullPath(AppContext.BaseDirectory));
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Spica.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? Path.GetFullPath(AppContext.BaseDirectory);
    }
}
