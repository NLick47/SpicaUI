using System;
using System.Collections.Generic;
using System.IO;

namespace Spica.Text;

public static class FontLocator
{
    private static string? _cached;
    private static string[]? _cachedAll;

    public static string Resolve() => ResolveAll()[0];

    public static string? ResolveBold()
    {
        string? overridePath = Environment.GetEnvironmentVariable("SPICA_BOLD_FONT_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
            return File.Exists(overridePath) ? overridePath : null;

        string[] candidates = OperatingSystem.IsMacOS() ? new[]
        {
            "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
            "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
            "/System/Library/Fonts/PingFang Semibold.ttc",
            "/System/Library/Fonts/HelveticaBold.ttc",
        } : OperatingSystem.IsWindows() ? new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyhbd.ttc"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf"),
        } : new[]
        {
            "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
            "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        };

        foreach (string path in candidates)
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
        return ScanBest(bold: true);
    }

    public static string[] ResolveAll()
    {
        if (_cachedAll is not null) return _cachedAll;

        var primary = ResolveCore();
        var list = new List<string>(8) { primary };

        void Add(string path)
        {
            if (!File.Exists(path)) return;
            if (string.Equals(path, primary, StringComparison.Ordinal)) return;
            if (!list.Contains(path)) list.Add(path);
        }

        if (OperatingSystem.IsMacOS())
        {
            Add("/System/Library/Fonts/Supplemental/Arial Unicode.ttf");
            Add("/System/Library/Fonts/PingFang.ttc");
            Add("/System/Library/Fonts/Supplemental/Songti.ttc");
            Add("/System/Library/Fonts/Supplemental/Arial.ttf");
        }
        else if (OperatingSystem.IsWindows())
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (!string.IsNullOrEmpty(fonts))
            {
                Add(Path.Combine(fonts, "msyh.ttc"));
                Add(Path.Combine(fonts, "simhei.ttf"));
                Add(Path.Combine(fonts, "segoeui.ttf"));
                Add(Path.Combine(fonts, "arial.ttf"));
            }
        }
        else
        {
            Add("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc");
            Add("/usr/share/fonts/truetype/noto/NotoSansCJK-Regular.ttc");
            Add("/usr/share/fonts/truetype/wqy/wqy-microhei.ttc");
            Add("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf");
        }

        return _cachedAll = list.ToArray();
    }

    private static string ResolveCore()
    {
        if (_cached is not null) return _cached;

        string? overridePath = Environment.GetEnvironmentVariable("SPICA_FONT_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            if (!File.Exists(overridePath))
                throw new FileNotFoundException($"SPICA_FONT_PATH 指向的字体不存在: {overridePath}");
            return _cached = overridePath;
        }

        var candidates = new List<string>();
        if (OperatingSystem.IsMacOS())
        {
            candidates.Add("/System/Library/Fonts/Supplemental/Arial Unicode.ttf");
            candidates.Add("/System/Library/Fonts/PingFang.ttc");
            candidates.Add("/System/Library/Fonts/STHeiti Light.ttc");
            candidates.Add("/System/Library/Fonts/Supplemental/Songti.ttc");
            candidates.Add("/System/Library/Fonts/Helvetica.ttc");
            candidates.Add("/System/Library/Fonts/Supplemental/Arial.ttf");
        }
        else if (OperatingSystem.IsWindows())
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (!string.IsNullOrEmpty(fonts))
            {
                candidates.Add(Path.Combine(fonts, "msyh.ttc"));
                candidates.Add(Path.Combine(fonts, "msyhbd.ttc"));
                candidates.Add(Path.Combine(fonts, "simhei.ttf"));
                candidates.Add(Path.Combine(fonts, "simsun.ttc"));
                candidates.Add(Path.Combine(fonts, "segoeui.ttf"));
                candidates.Add(Path.Combine(fonts, "arial.ttf"));
            }
        }
        else
        {
            candidates.Add("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc");
            candidates.Add("/usr/share/fonts/truetype/noto/NotoSansCJK-Regular.ttc");
            candidates.Add("/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc");
            candidates.Add("/usr/share/fonts/truetype/wqy/wqy-microhei.ttc");
            candidates.Add("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc");
            candidates.Add("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf");
            candidates.Add("/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf");
        }

        foreach (string path in candidates)
        {
            if (File.Exists(path)) return _cached = path;
        }

        string? scanned = ScanBest(bold: false);
        if (scanned is not null) return _cached = scanned;

        throw new FileNotFoundException(
            "找不到可用字体。请设置 SPICA_FONT_PATH 指向 .ttf/.otf/.ttc 文件。已搜索: " +
            string.Join(", ", candidates));
    }

    private static string? ScanBest(bool bold)
    {
        string? best = null;
        int bestScore = 0;

        foreach (string root in SearchRoots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    int score = Score(Path.GetFileName(path), bold);
                    if (score < bestScore) continue;
                    if (score == bestScore && string.CompareOrdinal(path, best) >= 0) continue;
                    bestScore = score;
                    best = path;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return best;
    }

    private static IEnumerable<string> SearchRoots()
    {
        yield return "/usr/share/fonts";
        yield return "/usr/local/share/fonts";
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, ".fonts");
        yield return Path.Combine(home, ".local", "share", "fonts");
    }

    private static int Score(string fileName, bool bold)
    {
        string name = fileName.ToLowerInvariant();
        if (!name.EndsWith(".ttf") && !name.EndsWith(".otf") && !name.EndsWith(".ttc"))
            return 0;

        bool isBold = name.Contains("bold");
        if (bold)
        {
            if (!isBold || name.Contains("italic") || name.Contains("oblique")) return 0;
        }
        else if (isBold || name.Contains("italic") || name.Contains("oblique")
            || name.Contains("light") || name.Contains("thin") || name.Contains("black") || name.Contains("heavy"))
        {
            return 0;
        }

        if (name.Contains("notosanscjk")) return 100;
        if (name.Contains("sourcehansans") || name.Contains("sourcehans")) return 95;
        if (name.Contains("wqy-microhei")) return 88;
        if (name.Contains("wqy-zenhei")) return 85;
        if (name.Contains("droidsansfallback")) return 75;
        if (name.Contains("notosans")) return 70;
        if (name.Contains("msyh")) return 90;
        if (name.Contains("simhei")) return 85;
        if (name.Contains("pingfang")) return 90;
        if (name.Contains("arial unicode")) return 80;
        if (name.Contains("dejavusans")) return 50;
        if (name.Contains("liberationsans")) return 45;
        if (name.Contains("serif")) return 5;
        return 0;
    }
}
