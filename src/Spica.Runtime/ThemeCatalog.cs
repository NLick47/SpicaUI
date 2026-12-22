using System;
using System.Collections.Generic;
using Spica.Abstractions;

namespace Spica.Runtime;

public interface IThemeCatalog
{
    IReadOnlyList<ThemeInfo> Themes { get; }

    ThemeInfo? Find(string id);

    Theme Resolve(string id);

    Theme Resolve(ThemeSelection selection, ColorScheme systemScheme);

    string DefaultThemeId(ThemeAppearance appearance);
}

/// <summary>
/// 应用主题目录：支持任意数量的命名主题、按外观设置默认主题、懒构建并缓存。
/// 主题对象不可变；切换主题时解析到的实例在缓存失效前保持稳定。
/// </summary>
public sealed class ThemeCatalog : IThemeCatalog
{
    private readonly List<ThemeInfo> _infos = new();
    private readonly List<Func<Theme>> _factories = new();
    private readonly List<Theme?> _cache = new();
    private readonly Dictionary<string, int> _indexById = new(StringComparer.Ordinal);
    private readonly Dictionary<ThemeAppearance, string> _defaults = new();
    private readonly IReadOnlyList<ThemeInfo> _readOnly;
    private readonly object _gate = new();

    public ThemeCatalog()
    {
        _readOnly = _infos.AsReadOnly();
    }

    public IReadOnlyList<ThemeInfo> Themes => _readOnly;

    public ThemeCatalog Add(ThemeInfo info, Func<Theme> factory, bool isDefaultForAppearance = false)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (string.IsNullOrWhiteSpace(info.Id)) throw new ArgumentException("主题 Id 不能为空。", nameof(info));
        if (string.IsNullOrWhiteSpace(info.Name)) throw new ArgumentException("主题 Name 不能为空。", nameof(info));
        if (factory is null) throw new ArgumentNullException(nameof(factory));

        lock (_gate)
        {
            if (_indexById.ContainsKey(info.Id))
                throw new ArgumentException($"主题 Id 重复：{info.Id}", nameof(info));
            _indexById[info.Id] = _infos.Count;
            _infos.Add(info);
            _factories.Add(factory);
            _cache.Add(null);
            if (isDefaultForAppearance) _defaults[info.Appearance] = info.Id;
        }
        return this;
    }

    public ThemeCatalog Add(Theme theme, bool isDefaultForAppearance = false)
    {
        if (theme is null) throw new ArgumentNullException(nameof(theme));
        if (string.IsNullOrWhiteSpace(theme.Id))
            throw new ArgumentException("主题实例缺少 Id，请先用 WithIdentity 设置或改用 Add(ThemeInfo, factory)。", nameof(theme));
        return Add(new ThemeInfo(theme.Id, theme.Name, theme.Appearance), () => theme, isDefaultForAppearance);
    }

    public ThemeInfo? Find(string id)
    {
        lock (_gate)
            return _indexById.TryGetValue(id, out int index) ? _infos[index] : null;
    }

    public string DefaultThemeId(ThemeAppearance appearance)
    {
        lock (_gate) return DefaultThemeIdLocked(appearance);
    }

    private string DefaultThemeIdLocked(ThemeAppearance appearance)
    {
        if (_infos.Count == 0) throw new InvalidOperationException("主题目录为空，至少需要注册一个主题。");
        if (_defaults.TryGetValue(appearance, out string? explicitId)) return explicitId;
        for (int i = 0; i < _infos.Count; i++)
            if (_infos[i].Appearance == appearance) return _infos[i].Id;
        return _infos[0].Id;
    }

    public Theme Resolve(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("主题 Id 不能为空。", nameof(id));
        lock (_gate) return ResolveLocked(id);
    }

    public Theme Resolve(ThemeSelection selection, ColorScheme systemScheme)
    {
        string? requested = selection.NormalizedId;
        lock (_gate)
        {
            if (requested is not null && _indexById.ContainsKey(requested))
                return ResolveLocked(requested);
            ThemeAppearance appearance = systemScheme == ColorScheme.Light
                ? ThemeAppearance.Light
                : ThemeAppearance.Dark;
            return ResolveLocked(DefaultThemeIdLocked(appearance));
        }
    }

    private Theme ResolveLocked(string id)
    {
        if (!_indexById.TryGetValue(id, out int index))
            throw new KeyNotFoundException($"未找到主题：{id}");
        Theme? cached = _cache[index];
        if (cached is not null) return cached;
        ThemeInfo info = _infos[index];
        Theme built = _factories[index]()
            ?? throw new InvalidOperationException($"主题工厂返回 null：{id}");
        if (built.Id != info.Id || built.Name != info.Name || built.Appearance != info.Appearance)
            built = built.WithIdentity(info.Id, info.Name, info.Appearance);
        _cache[index] = built;
        return built;
    }

    /// <summary>清空已构建主题缓存；动态重建主题（如强调色变化）后调用。</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            for (int i = 0; i < _cache.Count; i++) _cache[i] = null;
        }
    }
}
