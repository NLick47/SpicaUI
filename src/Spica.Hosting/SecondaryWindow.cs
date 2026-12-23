using System;
using Spica.Abstractions;
using Spica.Platform;
using Spica.Render;
using Spica.Render.Sdl;
using Spica.Runtime;
using Spica.Text;
using Spica.Widgets;

namespace Spica.Hosting;

// 附属窗口里的内容：字体配方、每帧的 update / draw。主窗口的应用通过 HostServices.OpenWindow 创建。
public interface IWindowApp
{
    FontSession BuildFonts(in FontRecipeContext recipe) => recipe.BuildOnDemand();

    void Attach(SecondaryWindow window) { }

    void Update(in HostFrame frame);

    void Draw(ref Ui ui);

    void Detach() { }
}

public sealed class SecondaryWindowOptions
{
    public string Title { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }

    /// <summary>Atlas edge in pixels. Secondary windows mainly draw text and icons, so a small atlas is enough.</summary>
    public int AtlasSize { get; init; } = 1024;

    /// <summary>Reserve an image region and expose an ImageStore (shares the host decode cache).</summary>
    public bool Images { get; init; }

    public bool Borderless { get; init; } = true;
    public bool Transparent { get; init; }
    public bool AlwaysOnTop { get; init; }
    public bool Focusable { get; init; } = true;
    public bool Utility { get; init; }
    public int? X { get; init; }
    public int? Y { get; init; }
}

// 主窗口之外的一个窗口：有自己的渲染器、图集、UiContext 和字体。
// 宿主在主窗口画完之后驱动它；Visible 为 false 时不出帧。
public sealed class SecondaryWindow : IDisposable
{
    private readonly IWindowApp _app;
    private readonly IUiWindow _window;
    private readonly Window? _native;
    private readonly IRenderBackend _backend;
    private readonly GeometryRenderer _renderer;
    private readonly IPlatformServices? _platform;
    private readonly string _glyphs;
    private readonly bool _transparent;
    private FontSession? _font;
    private float _fontDpi;
    private long _lastGlyphEvict;
    private bool _visible;
    private bool _shown;
    private bool _activateOnShow;
    private bool _disposed;

    public UiContext Context { get; }

    public ImageStore? ImageStore { get; }

    public bool IsDisposed => _disposed;

    /// <summary>Hidden windows are not drawn. The window appears only after its first drawn frame.</summary>
    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value) return;
            _visible = value;
            _shown = false;
            if (!value)
            {
                _activateOnShow = false;
                if (_native is not null) _native.Visible = false;
                // 隐藏期间收不到释放：不清掉，重新显示后会一直按着
                var input = Context.Input;
                input.LeftDown = false;
                input.MiddleDown = false;
                input.RightDown = false;
            }
        }
    }

    public int X => _native?.X ?? 0;

    public int Y => _native?.Y ?? 0;

    public bool PointerInside => _native?.PointerInside ?? false;

    /// <summary>把当前全局鼠标位置换算成窗口逻辑坐标；指针在窗口内时返回 true。</summary>
    public bool TryGetPointer(out float x, out float y)
    {
        if (_native is not null) return _native.TryGetPointer(out x, out y);
        x = y = 0f;
        return false;
    }

    /// <summary>窗口位置/全局鼠标坐标与逻辑坐标之间的倍率。</summary>
    public float CoordinateScale => _native?.CoordinateScale ?? 1f;

    private readonly record struct WindowBackend(IUiWindow Window, Window? Native, IRenderBackend Backend);

    internal SecondaryWindow(SecondaryWindowOptions options, IWindowApp app, bool headless, float scale,
        IPlatformServices? platform, string frameworkGlyphs, bool animationsEnabled,
        ImageDecodeCache? decodeCache = null)
        : this(options, app, CreateWindowBackend(options, headless, scale), platform, frameworkGlyphs,
            animationsEnabled, decodeCache)
    {
    }

    internal SecondaryWindow(SecondaryWindowOptions options, IWindowApp app, IUiWindow window,
        IRenderBackend backend, string frameworkGlyphs, bool animationsEnabled)
        : this(options, app, new WindowBackend(window, null, backend), null, frameworkGlyphs,
            animationsEnabled, null)
    {
    }

    private SecondaryWindow(SecondaryWindowOptions options, IWindowApp app, WindowBackend windowBackend,
        IPlatformServices? platform, string frameworkGlyphs, bool animationsEnabled,
        ImageDecodeCache? decodeCache)
    {
        _app = app;
        _window = windowBackend.Window;
        _native = windowBackend.Native;
        _backend = windowBackend.Backend;
        _platform = platform;
        _glyphs = frameworkGlyphs;
        _transparent = options.Transparent;

        _renderer = new GeometryRenderer(_backend, Math.Max(256, options.AtlasSize), _window.DpiScale);
        if (options.Images)
        {
            int atlasSize = Math.Max(256, options.AtlasSize);
            _renderer.Atlas.ReserveImages(atlasSize * 9 / 16);
            ImageStore = new ImageStore(_renderer.Atlas, decodeCache: decodeCache);
        }

        Context = new UiContext
        {
            IconAtlas = _renderer.Icons,
            Backdrop = _renderer.Backdrop,
            StyleAtlas = _renderer.StyleAtlas,
            Platform = platform,
            Chrome = _window.Chrome,
            WhiteU = _renderer.WhiteU,
            WhiteV = _renderer.WhiteV,
            AnimationsEnabled = animationsEnabled,
        };
        RebuildFonts(_window.DpiScale);
        try
        {
            _app.Attach(this);
        }
        catch
        {
            _disposed = true;
            ImageStore?.Dispose();
            _font?.Dispose();
            _renderer.Dispose();
            _window.Dispose();
            throw;
        }
    }

    private static WindowBackend CreateWindowBackend(SecondaryWindowOptions options, bool headless, float scale)
    {
        IUiWindow window;
        Window? native = null;
        if (headless)
        {
            window = new OffscreenWindow(options.Title, options.Width, options.Height, scale);
        }
        else
        {
            native = new Window(new WindowOptions
            {
                Title = options.Title,
                Width = options.Width,
                Height = options.Height,
                Resizable = false,
                Borderless = options.Borderless,
                Transparent = options.Transparent,
                AlwaysOnTop = options.AlwaysOnTop,
                Focusable = options.Focusable,
                Utility = options.Utility,
                Hidden = true,
                X = options.X,
                Y = options.Y,
            });
            window = native;
        }

        try
        {
#pragma warning disable CS0618 // Legacy IUiWindow.Renderer is the SDL host handle used to create the backend.
            var backend = new SdlRenderBackend(window.Renderer, logicalPresentation: true);
#pragma warning restore CS0618
            return new WindowBackend(window, native, backend);
        }
        catch
        {
            window.Dispose();
            throw;
        }
    }

    public void SetPosition(int x, int y) => _native?.SetPosition(x, y);

    /// <summary>按逻辑尺寸调整附属窗口大小（macOS 是点，Windows 由窗口实现换算物理像素）。</summary>
    public void SetSize(int width, int height) => _window.SetLogicalSize(Math.Max(1, width), Math.Max(1, height));

    /// <summary>把附属窗口激活到前台；还没显示时会等到第一帧画完再激活。</summary>
    public void Activate()
    {
        if (_native is null) return;
        if (_visible && _shown) _native.Activate();
        else _activateOnShow = true;
    }

    public Rect UsableBounds => _native?.UsableBounds ?? default;

    public void SetHitTest(Func<int, int, WindowHit>? test) => _native?.SetHitTest(test);

    public void SetClickThrough(bool enabled) => _native?.SetClickThrough(enabled);

    public bool Capture(string path) => _renderer.Backend.Capture(path, _window.PixelWidth, _window.PixelHeight);

    internal void Frame(in HostFrame main, Theme theme)
    {
        if (_disposed) return;
        try { FrameCore(main, theme); }
        catch (Exception ex) { AppHost.ReportFrameError("SecondaryWindow", ex); }
    }

    private void FrameCore(in HostFrame main, Theme theme)
    {
        var ctx = Context;
        ctx.BeginFrame(main.Now, _window.LogicalWidth, _window.LogicalHeight);
        ImageStore?.BeginFrame(main.Index);
        ctx.Caps = _renderer.Caps;
        ctx.DpiScale = _window.DpiScale;
        _renderer.DpiScale = _window.DpiScale;
        if (MathF.Abs(_window.DpiScale - _fontDpi) > 0.01f) RebuildFonts(_window.DpiScale);

        _window.PumpEvents(ctx.Input);

        // Update 一直跑：显示和隐藏就是它决定的；隐藏时不画也不提交
        var frame = new HostFrame(main.Now, main.Dt, main.Index, main.Scheme, ctx, main.ContentReady);
        try { _app.Update(frame); }
        catch (Exception ex) { AppHost.ReportFrameError("SecondaryWindow.Update", ex); }
        // 窗口尺寸可能在 Update 中通过 SetSize 改变；本帧绘制必须立刻使用新的逻辑尺寸
        ctx.ViewportW = _window.LogicalWidth;
        ctx.ViewportH = _window.LogicalHeight;
        if (!_visible) return;
        ctx.Theme = theme;

        // 字形区满了：有按需字形块分配时立即回收最久远的一批并一次腾够等待重烘的字形；
        // 旧式整块字形区才整体回卷并保留节流。
        if (_font is { } session && session.EvictRequested)
        {
            if (_renderer.Atlas.DemandGlyphRegionActive)
            {
                int budget = Math.Max(32, session.PendingCount + 8);
                session.EvictOnDemand(budget);
                _lastGlyphEvict = Environment.TickCount64;
            }
            else if (Environment.TickCount64 - _lastGlyphEvict > 250)
            {
                _lastGlyphEvict = Environment.TickCount64;
                session.RewindOnDemand();
                _renderer.Atlas.RewindGlyphs();
            }
        }

        _backend.BeginFrame(_transparent ? new Color(0, 0, 0, 0) : theme.Palette.Background);
        var ui = new Ui(ctx);
        try
        {
            _app.Draw(ref ui);
            ui.EndFrame();
        }
        catch (Exception ex)
        {
            AppHost.ReportFrameError("SecondaryWindow.Draw", ex);
            ctx.ResetFrameContent();
            AppHost.DrawSafeFrame(ref ui);
        }
        _renderer.Submit(ui);
        _backend.EndFrame();

        // 第一帧画完再显示，窗口不会先闪一下空白；绘制期间被隐藏时不能又显示出来
        if (_visible && !_shown && _native is not null)
        {
            _native.Visible = true;
            _shown = true;
            if (_activateOnShow)
            {
                _activateOnShow = false;
                _native.Activate();
            }
        }
    }

    // 字体管线按像素密度整体重建：回收上一轮图集空间与字体句柄，再按新字号重烘
    private void RebuildFonts(float dpi)
    {
        _font?.Dispose();
        _renderer.Atlas.RewindGlyphs();
        _renderer.Icons.Clear();

        float uiScale = dpi <= 0f ? 1f : dpi;
        int phaseCount = uiScale > 1.01f ? 1 : GlyphTable.PhaseCount;
        var recipe = new FontRecipeContext(dpi, phaseCount, FontLocator.Resolve(), FontLocator.ResolveBold(),
            _glyphs, _glyphs, _renderer.Atlas);

        _font = _app.BuildFonts(recipe);
        _font.MarkStartup();
        _renderer.Atlas.MarkGlyphEpoch();

        Context.Glyphs = _font.Primary.Table;
        Context.Fonts = _font.Fonts;
        _fontDpi = dpi;
        Context.InvalidateLayout();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _app.Detach(); }
        catch (Exception ex) { AppHost.ReportFrameError("SecondaryWindow.Detach", ex); }
        ImageStore?.Dispose();
        _font?.Dispose();
        _renderer.Dispose();
        _window.Dispose();
    }
}
