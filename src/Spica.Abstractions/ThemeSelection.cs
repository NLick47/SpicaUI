namespace Spica.Abstractions;

/// <summary>主题的外观倾向；仅用于系统外观匹配与平台默认行为，组件绘制应读取语义 Token。</summary>
public enum ThemeAppearance
{
    Light,
    Dark,
}

/// <summary>主题目录中的条目信息：不构建 Theme 也能展示主题列表。</summary>
public sealed record ThemeInfo(string Id, string Name, ThemeAppearance Appearance, string Description = "");

/// <summary>
/// 用户选择的主题：ThemeId 为 null 时跟随系统外观，由主题目录选择对应外观的默认主题。
/// </summary>
public readonly record struct ThemeSelection(string? ThemeId)
{
    public bool FollowsSystem => string.IsNullOrWhiteSpace(ThemeId);

    public string? NormalizedId => string.IsNullOrWhiteSpace(ThemeId) ? null : ThemeId;

    public static ThemeSelection System => default;

    public static ThemeSelection Of(string themeId) => new(themeId);
}
