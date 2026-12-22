using System;
using Spica.Abstractions;

namespace Spica.Runtime;

/// <summary>
/// 宿主层主题状态机：任意命名主题之间切换，默认用颜色 Token 过渡，不抓帧、不读回像素。
/// 过渡期间每帧通过 <see cref="Evaluate"/> 得到混合后的 Theme，结束后回到不可变目标主题。
/// </summary>
public sealed class ThemeController
{
    private Theme _current;
    private Theme _shown;
    private Theme? _from;
    private double _startAt;
    private bool _transitioning;

    public ThemeController(Theme initial, double transitionSeconds = 0.22)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
        _shown = initial;
        TransitionSeconds = transitionSeconds < 0.0 ? 0.0 : transitionSeconds;
    }

    public double TransitionSeconds { get; set; }

    public Theme Target => _current;

    public Theme Shown => _shown;

    public bool Transitioning => _transitioning;

    /// <summary>立即切到指定主题，不播放过渡。</summary>
    public void Snap(Theme target)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        _current = target;
        _shown = target;
        _from = null;
        _transitioning = false;
    }

    /// <summary>
    /// 设置目标主题；返回是否发生了目标变化。目标相同（同一缓存实例）时零成本返回 false。
    /// </summary>
    public bool SetTarget(Theme target, double now, bool animate = true)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (ReferenceEquals(target, _current)) return false;

        Theme from = _transitioning ? _shown : _current;
        _current = target;
        if (!animate || TransitionSeconds <= 0.0)
        {
            _shown = target;
            _from = null;
            _transitioning = false;
            return true;
        }
        _from = from;
        _startAt = now;
        _shown = from;
        _transitioning = true;
        return true;
    }

    /// <summary>推进并返回当前应绘制的主题；过渡结束后返回目标主题本身。</summary>
    public Theme Evaluate(double now)
    {
        if (!_transitioning) return _shown;
        double elapsed = now - _startAt;
        if (elapsed <= 0.0) return _shown;
        float t = TransitionSeconds <= 0.0 ? 1f : (float)(elapsed / TransitionSeconds);
        if (t >= 1f)
        {
            _shown = _current;
            _from = null;
            _transitioning = false;
            return _shown;
        }
        // fast-out：切换立刻有反馈，尾段平滑收束
        float eased = 1f - MathF.Pow(1f - t, 3f);
        _shown = ThemeMixer.Lerp(_from!, _current, eased);
        return _shown;
    }
}
