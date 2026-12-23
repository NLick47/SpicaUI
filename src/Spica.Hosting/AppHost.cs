using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Spica.Abstractions;
using Spica.Platform;
using Spica.Render;
using Spica.Render.Sdl;
using Spica.Runtime;
using Spica.Text;
using Spica.Widgets;

namespace Spica.Hosting;

// 应用要写的东西只剩这些：我是谁、字号配方、每帧做什么。
// 窗口、渲染器、字体生命周期、主循环、present、空闲唤醒、截图/基准脚本都由 AppHost 负责。
public interface IHostedApp
{
    string Title { get; }

    int Width { get; }

    int Height { get; }

    /// <summary>
    /// Non-ASCII characters baked into the atlas at startup; ASCII is baked by range.
    /// Leave empty to bake glyphs on demand.
    /// </summary>
    string GlyphText => "";

    /// <summary>
    /// Optional subset of <see cref="GlyphText"/> baked at large sizes as well.
    /// Characters outside it are baked at body sizes only. Empty means all characters are core.
    /// </summary>
    string GlyphCore => "";

    /// <summary>应用主题目录（可包含任意数量的命名主题）。</summary>
    IThemeCatalog Themes { get; }

    /// <summary>当前选择的主题；默认跟随系统外观，由宿主解析为目标主题。</summary>
    ThemeSelection ThemeSelection => ThemeSelection.System;

    // 应用层帧率上限（Hz）；0 表示不限制，跟随显示器刷新率。
    int FrameRateLimit => 0;

    // 离屏默认关动画，动力性由应用的环境变量决定。
    bool AnimationsEnabled => false;

    // 字体配方：只决定烘哪些字号/字符集，Dispose、图集回收、接到 UiContext 由主机做。
    FontSession BuildFonts(in FontRecipeContext recipe);

    void Setup(HostServices services);

    // 帧首、输入之前：唤醒标志、脚本开关这类"这两帧之间不做也别睡"的事情。
    void Prepare(in HostFrame frame)
    {
    }

    void Update(in HostFrame frame);

    void Draw(ref Ui ui);

    /// <summary>取走应用排队的帧末过渡效果；没有返回 null，重复请求时新过渡替换旧过渡</summary>
    IFrameTransition? TakeTransitionRequest() => null;

    // 内容就绪：脚本从这里开始推进，基准从这里开始预热。
    bool ContentReady => true;

    // 截图等待条件（可以更严格：等歌词、等二维码、等自动播放就位）。
    bool ShotReady => ContentReady;

    // 按需出帧模式下逻辑 tick 的间隔（秒）；真实窗口才用，离屏/脚本/基准路径保留固定帧节拍。
    double TickInterval(bool windowVisible) => windowVisible ? 0.25 : 1.0;

    void Shutdown()
    {
    }
}

// 一帧的只读快照。
public readonly struct HostFrame
{
    public HostFrame(double now, float dt, long index, ColorScheme scheme, UiContext context,
        bool contentReady)
    {
        Now = now;
        Dt = dt;
        Index = index;
        Scheme = scheme;
        Context = context;
        ContentReady = contentReady;
    }

    public double Now { get; }

    public float Dt { get; }

    public long Index { get; }

    public ColorScheme Scheme { get; }

    public UiContext Context { get; }

    public bool ContentReady { get; }
}

// 主机给应用的服务：一次性建立，之后只读。
public sealed class HostServices
{
    private readonly Func<SecondaryWindowOptions, IWindowApp, SecondaryWindow> _openWindow;
    private readonly Action _requestFrame;

    internal HostServices(UiContext context, IUiWindow window, GeometryRenderer renderer,
        ImageAtlas images, ImageStore imageStore, ImageDecodeCache imageDecodeCache,
        PlatformServices? platform, bool headless,
        Func<SecondaryWindowOptions, IWindowApp, SecondaryWindow> openWindow, Action requestFrame)
    {
        Context = context;
        Window = window;
        Renderer = renderer;
        Images = images;
        ImageStore = imageStore;
        ImageDecodeCache = imageDecodeCache;
        Platform = platform;
        Headless = headless;
        _openWindow = openWindow;
        _requestFrame = requestFrame;
    }

    public UiContext Context { get; }

    public IUiWindow Window { get; }

    public GeometryRenderer Renderer { get; }

    public ImageAtlas Images { get; }

    public ImageStore ImageStore { get; }

    public ImageDecodeCache ImageDecodeCache { get; }

    public PlatformServices? Platform { get; }

    public bool Headless { get; }

    /// <summary>Opens a window in addition to the main one. Main thread only.</summary>
    public SecondaryWindow OpenWindow(SecondaryWindowOptions options, IWindowApp app) => _openWindow(options, app);

    /// <summary>
    /// 请求宿主尽快出一帧（按需出帧模式）；可从任意线程调用。
    /// 后台任务、媒体键、托盘命令等外部状态变化完成后调用它唤醒主循环。
    /// </summary>
    public void RequestFrame()
    {
        try { _requestFrame(); }
        catch (Exception ex) { Console.Error.WriteLine("[host] RequestFrame failed: " + ex.Message); }
    }
}

public sealed class HostOptions
{
    public int BenchWarmupFrames { get; init; } = 150;

    // 内容就绪后再画这么多帧才截图：过渡动画走完，画面才是稳定后的样子。
    public int ShotSettleFrames { get; init; } = 40;

    // 默认使用系统窗口边框和标题栏；需要透明/覆盖标题栏的应用自行设为 true。
    public bool OverlayChrome { get; init; }

    // 使用逐像素 alpha 的透明窗口；自绘圆角时开启才能在系统合成层得到抗锯齿边缘。
    public bool TransparentWindow { get; init; }

    // 应用自绘窗口圆角半径（逻辑像素）。0 表示使用系统默认或直角。
    public float WindowCornerRadius { get; init; }

    // 0 = 读 SPICA_ATLAS_SIZE，再退回 4096。
    public int AtlasSize { get; init; }

    /// <summary>真实窗口允许缩到的最小逻辑尺寸；0 表示不设最小尺寸（框架默认）。</summary>
    public int MinWindowWidth { get; init; }

    /// <summary>真实窗口允许缩到的最小逻辑高度；0 表示不设最小尺寸（框架默认）。</summary>
    public int MinWindowHeight { get; init; }

    /// <summary>主题切换过渡时长（秒）；≤0 表示瞬时切换。</summary>
    public double ThemeTransitionSeconds { get; init; } = 0.22;
}

// 一个走完整个生命周期的 UI 主机：建窗口 → 建渲染器 → 烘字体 → 主循环 → 释放。
// 关键约束：present 只有一处（循环末尾）。以前每个 app 各写一份主循环，
// 少写一行 backend.EndFrame() 就是"离屏截图正常、真实窗口黑屏"。
public static class AppHost
{
    public static void Run(IHostedApp app, HostOptions? options = null,
        IInputSource? input = null, IInputSink? sink = null)
    {
        options ??= new HostOptions();

        string? shotPath = Environment.GetEnvironmentVariable("SPICA_SHOT");
        bool headless = Environment.GetEnvironmentVariable("SPICA_HEADLESS") is not null;
        float scale = 2f;
        if (float.TryParse(Environment.GetEnvironmentVariable("SPICA_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float requestedScale) && requestedScale > 0f)
            scale = requestedScale;

        int windowW = app.Width;
        int windowH = app.Height;
        if (TryParseSize(Environment.GetEnvironmentVariable("SPICA_SIZE"), out int requestedW, out int requestedH))
        {
            windowW = requestedW;
            windowH = requestedH;
        }

        bool transparentWindow = !headless && options.TransparentWindow;
        var offscreen = headless ? new OffscreenWindow(app.Title, windowW, windowH, scale) : null;
        IUiWindow window = offscreen is not null
            ? offscreen
            : new Window(new WindowOptions
            {
                Title = app.Title,
                Width = windowW,
                Height = windowH,
                MinWidth = options.MinWindowWidth,
                MinHeight = options.MinWindowHeight,
                Transparent = transparentWindow,
            });
        if (!headless && options.OverlayChrome)
            window.Chrome.Apply(WindowChromeOptions.Overlay with { CornerRadius = MathF.Max(0f, options.WindowCornerRadius) });

        int atlasSize = options.AtlasSize > 0 ? options.AtlasSize : 4096;
        if (int.TryParse(Environment.GetEnvironmentVariable("SPICA_ATLAS_SIZE"), out int requestedAtlas) && requestedAtlas >= 512)
            atlasSize = requestedAtlas;

#pragma warning disable CS0618 // Legacy IUiWindow.Renderer is the SDL host handle used to create the backend.
        var backend = new SdlRenderBackend(window.Renderer, logicalPresentation: true);
#pragma warning restore CS0618
        var renderer = new GeometryRenderer(backend, atlasSize, window.DpiScale);
        IFrameTransition? transition = null;
        // 封面和字形各占图集的一块行区：封面再多也挤不掉字形（反过来也一样）。
        renderer.Atlas.ReserveImages(atlasSize * 9 / 16);
        var images = new ImageAtlas(renderer.Atlas);
        var imageDecodeCache = new ImageDecodeCache();
        var imageStore = new ImageStore(renderer.Atlas, decodeCache: imageDecodeCache);
        PlatformServices? platform = headless ? null : new PlatformServices();

        var ctx = new UiContext();
        // 抽样帧分配：SPICA_ALLOC=1 时每帧在 EndFrame 采样，稳态应当是 0 字节。
        FrameAllocWatch.Enabled = Environment.GetEnvironmentVariable("SPICA_ALLOC") is not null;
        // 记录实际用到的非 ASCII 字符：产物可以直接当 AdditionalFiles 白名单
        string? glyphRecordPath = Environment.GetEnvironmentVariable("SPICA_GLYPH_RECORD");
        GlyphRecorder.Enabled = glyphRecordPath is not null;
        ctx.IconAtlas = renderer.Icons;
        ctx.Backdrop = renderer.Backdrop;
        ctx.StyleAtlas = renderer.StyleAtlas;
        ctx.WhiteU = renderer.WhiteU;
        ctx.WhiteV = renderer.WhiteV;
        ctx.Platform = platform;
        ctx.Chrome = window.Chrome;
        ctx.IdCollisionChecks = Environment.GetEnvironmentVariable("SPICA_ID_DEBUG") is not null;

        // 输入源：SPICA_PLAY 回放录制带子；否则离屏下用 SPICA_SCRIPT 编译动作脚本。
        input ??= CreateInputSource(offscreen is not null, shotPath);
        int benchFrames = int.TryParse(Environment.GetEnvironmentVariable("SPICA_BENCH"), out int requestedBench)
                          && requestedBench > 0
            ? requestedBench
            : 0;
        // 按需出帧只用于真实窗口的日常运行；离屏、脚本、回放、基准都保持固定节拍，基线才逐帧确定。
        bool legacySchedule = Environment.GetEnvironmentVariable("SPICA_SCHED") is "legacy" or "0";
        bool modernSchedule = !headless && input is null && benchFrames == 0 && !legacySchedule;
        FrameScheduler? scheduler = modernSchedule ? new FrameScheduler() : null;
        Action requestFrame = () =>
        {
            scheduler?.MarkDirty(WakeReason.AppWake);
            window.Wake();
        };

        var secondaryWindows = new List<SecondaryWindow>();
        var services = new HostServices(ctx, window, renderer, images, imageStore, imageDecodeCache,
            platform, headless,
            (windowOptions, windowApp) =>
            {
                var extra = new SecondaryWindow(windowOptions, windowApp, headless, scale, platform,
                    FrameworkGlyphs, app.AnimationsEnabled, imageDecodeCache);
                secondaryWindows.Add(extra);
                return extra;
            }, requestFrame);
        app.Setup(services);
        ctx.AnimationsEnabled = app.AnimationsEnabled;

        FontSession? font = null;
        float fontDpi = 0f;

        // 字体管线按像素密度整体重建：回收上一轮图集空间与字体句柄，再按新字号重烘。
        void RebuildFonts(float dpi)
        {
            font?.Dispose();
            renderer.Atlas.RewindGlyphs();
            renderer.Icons.Clear();

            float uiScale = dpi <= 0f ? 1f : dpi;
            int phaseCount = uiScale > 1.01f ? 1 : GlyphTable.PhaseCount;
            string glyphs = app.GlyphText + FrameworkGlyphs;
            string core = app.GlyphCore.Length == 0 ? glyphs : app.GlyphCore + FrameworkGlyphs;
            var recipe = new FontRecipeContext(dpi, phaseCount, FontLocator.Resolve(), FontLocator.ResolveBold(),
                glyphs, core, renderer.Atlas);

            font = app.BuildFonts(recipe);
            // 启动烘的字形到此为止：之后按需烘的都可以整体回收。
            font.MarkStartup();
            renderer.Atlas.MarkGlyphEpoch();

            ctx.Glyphs = font.Primary.Table;
            ctx.Fonts = font.Fonts;
            fontDpi = dpi;
            string? snapSetting = Environment.GetEnvironmentVariable("SPICA_FONT_SNAP");
            ctx.FontSizePolicy = snapSetting == "0" ? FontSizePolicy.Warn
                : snapSetting == "1" ? FontSizePolicy.Snap
                : FontSizePolicy.Guard;
            // 字号、字体度量、DPI 可能全变了：上一套测量结果不能再用。
            ctx.InvalidateLayout();
        }

        RebuildFonts(window.DpiScale);

        Theme initialTheme = ResolveTheme(app, platform);
        ctx.Theme = initialTheme;
        var themeController = new ThemeController(initialTheme, options.ThemeTransitionSeconds);

        var benchDraw = benchFrames > 0 ? new List<double>(benchFrames) : null;
        var benchSubmit = benchFrames > 0 ? new List<double>(benchFrames) : null;
        var benchWatch = new Stopwatch();
        long benchStart = -1;
        long benchAllocMax = 0;
        long benchAllocSum = 0;
        int fontTablesSeen = font?.CreatedTables ?? 0;
        long glyphsBakedSeen = font?.GlyphsBaked ?? 0;

        // 动作脚本模式记每帧耗时：结束时打印，卡顿出在哪一段一眼可见。
        var frameWatch = Stopwatch.StartNew();
        var slowLog = new System.Text.StringBuilder();
        int slowFrames = 0, worstFrameMs = 0, maxVerts = 0;
        double totalFrameMs = 0;

        long shotStart = Environment.TickCount64;
        long lastGlyphEvict = 0;
        bool mainImagesPaused = false;
        long frame = 0;
        long readyFrame = -1;
        double prevNow = window.Now;

        // 固定节拍：只靠 vsync 时快时慢，滚动减速的尾巴会一抖一抖
        double framePeriod = 1.0 / Math.Max(30f, window.RefreshRate);
        double frameDue = window.Now;

        // 按需出帧状态（仅 modernSchedule 使用）：tick 与渲染帧分离，空转时只走 tick。
        double ModernFramePeriod()
        {
            double hz = Math.Max(30f, window.RefreshRate);
            int limit = app.FrameRateLimit;
            if (limit > 0) hz = Math.Min(hz, limit);
            return 1.0 / Math.Max(30.0, hz);
        }
        double nextTickAt = window.Now;
        double nextFrameAt = window.Now;
        double lastFrameNow = double.NegativeInfinity;
        bool prevVisible = window.Visible;
        ColorScheme observedScheme = platform?.ColorScheme ?? ColorScheme.Dark;
        ThemeSelection observedSelection = app.ThemeSelection;
        long schedTicks = 0, schedFrames = 0, schedPresents = 0, schedSliceWakeups = 0;
        bool schedTrace = Environment.GetEnvironmentVariable("SPICA_SCHED_TRACE") is not null;
        double schedStart = window.Now;
        double nextSchedTraceAt = schedStart + 1.0;
        void TraceSched(double traceNow)
        {
            if (!schedTrace || traceNow < nextSchedTraceAt) return;
            nextSchedTraceAt = traceNow + 1.0;
            Console.WriteLine($"[sched] t={traceNow - schedStart:F1}s ticks={schedTicks} frames={schedFrames} " +
                              $"presents={schedPresents} marks={scheduler!.MarkCount} sliceWakeups={schedSliceWakeups} " +
                              $"nextFrame={nextFrameAt - traceNow:F3}s reasons[in={scheduler.ReasonMarks(WakeReason.Input)} " +
                              $"app={scheduler.ReasonMarks(WakeReason.AppWake)} anim={scheduler.ReasonMarks(WakeReason.Anim)} " +
                              $"trans={scheduler.ReasonMarks(WakeReason.Transition)} img={scheduler.ReasonMarks(WakeReason.ImageReady)} " +
                              $"vis={scheduler.ReasonMarks(WakeReason.Visibility)} theme={scheduler.ReasonMarks(WakeReason.Theme)}]");
        }

        while (!window.ShouldClose)
        {
            bool framePass = true;
            if (input is null && benchFrames == 0)
            {
                if (!modernSchedule)
                {
                    bool fast = window.Visible || AnyWindowVisible(secondaryWindows);
                    double period = fast ? framePeriod : Math.Max(framePeriod, HiddenFramePeriod);
                    double wait = frameDue - window.Now;
                    if (wait > 0.0005) window.Delay((int)Math.Ceiling(wait * 1000.0));
                    frameDue += period;
                    // 慢帧后不追帧，避免连播
                    if (frameDue < window.Now) frameDue = window.Now;
                }
                else
                {
                    double schedNow = window.Now;
                    var schemeNow = platform?.ColorScheme ?? ColorScheme.Dark;
                    var selectionNow = app.ThemeSelection;
                    if (schemeNow != observedScheme || selectionNow != observedSelection)
                    {
                        observedScheme = schemeNow;
                        observedSelection = selectionNow;
                        scheduler!.MarkDirty(WakeReason.Theme);
                    }
                    bool visibleNow = window.Visible;
                    if (visibleNow != prevVisible)
                    {
                        prevVisible = visibleNow;
                        scheduler!.MarkDirty(WakeReason.Visibility);
                        nextFrameAt = Math.Min(nextFrameAt, schedNow);
                        nextTickAt = Math.Min(nextTickAt, schedNow);
                    }
                    // 待处理事件：附属窗口 pump 时可能把目标为主窗口的事件排进了主窗口队列，必须立刻出帧处理，不能睡过去
                    bool modernFrameDue = scheduler!.HasDirty || window.HasPendingEvents
                                          || schedNow >= nextFrameAt - 1e-9;
                    bool modernTickDue = modernFrameDue || schedNow >= nextTickAt - 1e-9;
                    if (!modernFrameDue && !modernTickDue)
                    {
                        double dueBeforeWait = Math.Min(nextTickAt, nextFrameAt);
                        double waitSeconds = dueBeforeWait - schedNow;
                        bool gotEvent = false;
                        int waitMs = 0;
                        bool waitedSlice = false;
                        // 高刷新率下毫秒取整会直接错过 vsync：临近帧截止时用高精度等待，
                        // 事件留到下一帧 PumpEvents 统一处理（延迟不超过一帧间隔）。
                        if (nextFrameAt <= nextTickAt && waitSeconds > 0.0 && waitSeconds <= 0.05)
                        {
                            window.DelayPrecise(waitSeconds);
                        }
                        else
                        {
                            waitMs = FrameScheduler.WaitMilliseconds(schedNow, nextTickAt, nextFrameAt);
                            if (waitMs > 0) gotEvent = window.WaitEvents(waitMs);
                            if (gotEvent) scheduler.MarkDirty(WakeReason.Input);
                            waitedSlice = waitMs == FrameScheduler.MaxSliceMs;
                        }
                        schedNow = window.Now;
                        modernFrameDue = scheduler.HasDirty || window.HasPendingEvents
                                         || schedNow >= nextFrameAt - 1e-9;
                        modernTickDue = modernFrameDue || schedNow >= nextTickAt - 1e-9;
                        if (!modernFrameDue && !modernTickDue)
                        {
                            // 只有最近截止时间本身就超出兜底切片时，这次醒来才算兜底命中
                            if (waitedSlice
                                && dueBeforeWait > schedNow + FrameScheduler.MaxSliceMs / 1000.0)
                                schedSliceWakeups++;
                            continue;
                        }
                    }
                    framePass = modernFrameDue;
                    if (framePass) scheduler.ConsumeDirty();
                }
            }

            // 内容就绪：动作脚本从这一帧开始算第 0 帧（录制带子固定从进程第 0 帧算）。
            bool contentReady = app.ContentReady;
            if (contentReady) input?.Begin(frame);

            // 按需模式里的纯逻辑 tick：不开始 UI 帧、不消费输入、不绘制，只推进应用状态与定时逻辑。
            if (modernSchedule && !framePass)
            {
                int windowCountBefore = secondaryWindows.Count;
                double tickNow = window.Now;
                float tickDt = (float)Math.Min(0.1, Math.Max(0.0, tickNow - prevNow));
                prevNow = tickNow;
                var tickFrame = new HostFrame(tickNow, tickDt, frame, observedScheme, ctx, contentReady);
                try { app.Update(tickFrame); }
                catch (Exception ex) { ReportFrameError("Update", ex); }
                Theme tickTarget = ResolveTheme(app, platform);
                bool tickThemeChanged = themeController.SetTarget(tickTarget, tickNow,
                    ctx.AnimationsEnabled && !ctx.SystemReduceMotion);
                ctx.Theme = themeController.Evaluate(tickNow);
                if (tickThemeChanged || themeController.Transitioning)
                {
                    scheduler!.MarkDirty(WakeReason.Theme);
                    nextFrameAt = Math.Min(nextFrameAt, tickNow);
                }

                // 图片解码结果入账/上传仍在 tick 里推进；有新上传就安排一帧显示新图
                if (window.Visible)
                {
                    if (mainImagesPaused)
                    {
                        imageStore.Resume();
                        mainImagesPaused = false;
                    }
                    imageStore.BeginFrame(frame);
                    ctx.Diagnostics.ImageDecodes = imageStore.LastFrameDecodes;
                    ctx.Diagnostics.ImageUploads = imageStore.LastFrameUploads;
                    ctx.Diagnostics.ImageUploadBytes = imageStore.LastFrameUploadBytes;
                    ctx.Diagnostics.ImageEvictions = imageStore.LastFrameEvictions;
                    if (imageStore.LastFrameUploads > 0 || imageStore.LastFrameDecodes > 0)
                    {
                        scheduler!.MarkDirty(WakeReason.ImageReady);
                        nextFrameAt = Math.Min(nextFrameAt, tickNow);
                    }
                }
                else
                {
                    if (!mainImagesPaused)
                    {
                        imageStore.Pause();
                        mainImagesPaused = true;
                    }
                    // 隐藏期间不再需要主题切换旧画面，提前释放整窗快照纹理
                    if (transition is not null)
                    {
                        transition.Dispose();
                        transition = null;
                    }
                }

                for (int i = secondaryWindows.Count - 1; i >= 0; i--)
                    if (secondaryWindows[i].IsDisposed) secondaryWindows.RemoveAt(i);
                if (secondaryWindows.Count != windowCountBefore)
                {
                    scheduler!.MarkDirty(WakeReason.Visibility);
                    nextFrameAt = Math.Min(nextFrameAt, tickNow);
                }
                // Update 里显式排的帧（仅当比上一帧留下的请求更早时采纳）
                if (ctx.NextWakeAt > lastFrameNow && ctx.NextWakeAt < nextFrameAt)
                    nextFrameAt = Math.Max(tickNow, ctx.NextWakeAt);

                double tickPeriod = app.TickInterval(window.Visible);
                if (!(tickPeriod >= 1.0 / 240.0)) tickPeriod = 1.0 / 240.0;
                if (tickPeriod > 2.0) tickPeriod = 2.0;
                nextTickAt = tickNow + tickPeriod;

                try { window.SyncTextInput(ctx.Input, window.Visible && ctx.HasFocus); }
                catch (Exception ex) { ReportFrameError("SyncTextInput", ex); }

                schedTicks++;
                frame++;
                TraceSched(tickNow);
                frameWatch.Restart();
                continue;
            }

            // 回放带的帧时间优先：动画/弹簧都按它推进，回放才能复刻录制的节奏。
            double windowNow = window.Now;
            double frameNow = input?.Time(frame, windowNow) ?? windowNow;
            // 手感排查：这一帧距上一帧多久（上一轮末尾到现在的整段耗时）
            if (WheelTrace.Enabled)
                WheelTrace.Log($"[iter] frame={frame} now={frameNow:F4} period={frameWatch.Elapsed.TotalMilliseconds:F1}ms");
            ctx.BeginFrame(frameNow, window.LogicalWidth, window.LogicalHeight);
            ctx.Caps = renderer.Caps;
            float dpiScale = window.DpiScale;
            ctx.DpiScale = dpiScale;
            renderer.DpiScale = dpiScale;
            if (MathF.Abs(dpiScale - fontDpi) > 0.01f)
            {
                try { RebuildFonts(dpiScale); }
                catch (Exception ex)
                {
                    ReportFrameError("RebuildFonts", ex);
                    fontDpi = dpiScale;
                }
                fontTablesSeen = font?.CreatedTables ?? 0;
                glyphsBakedSeen = font?.GlyphsBaked ?? 0;
            }

            // 字形区满了：有按需字形块分配时立即回收最久远的一批，并一次腾够等待重烘的字形；
            // 旧式整块字形区才整体回卷并保留节流。
            if (font is { } glyphSession && glyphSession.EvictRequested)
            {
                if (renderer.Atlas.DemandGlyphRegionActive)
                {
                    int budget = Math.Max(32, glyphSession.PendingCount + 8);
                    glyphSession.EvictOnDemand(budget);
                    lastGlyphEvict = Environment.TickCount64;
                }
                else if (Environment.TickCount64 - lastGlyphEvict > 250)
                {
                    lastGlyphEvict = Environment.TickCount64;
                    glyphSession.RewindOnDemand();
                    renderer.Atlas.RewindGlyphs();
                }
            }

            var scheme = platform?.ColorScheme ?? ColorScheme.Dark;
            observedScheme = scheme;
            double now = ctx.Now;
            lastFrameNow = now;
            float dt = (float)(now - prevNow);
            if (modernSchedule && dt > 0.1f) dt = 0.1f;
            prevNow = now;
            var hostFrame = new HostFrame(now, dt, frame, scheme, ctx, contentReady);

            try { app.Prepare(hostFrame); }
            catch (Exception ex) { ReportFrameError("Prepare", ex); }

            // 输入源还没开始（等网络）：别空转。
            if (input is { Finished: false } && !contentReady) Thread.Sleep(4);

            bool visibleBeforePump = window.Visible;
            try { window.PumpEvents(ctx.Input); }
            catch (Exception ex) { ReportFrameError("PumpEvents", ex); }

            // 回放覆盖本帧输入（在 InputSnapshot.BeginFrame 之后，否则 pressed 会被清掉）；
            // 录制读的也是同一位置"最终生效"的输入。
            try { input?.Read(ctx.Input, frame); }
            catch (Exception ex) { ReportFrameError("Input", ex); }
            try { sink?.Write(ctx.Input, frame, frameNow); }
            catch (Exception ex) { ReportFrameError("Sink", ex); }

            try { app.Update(hostFrame); }
            catch (Exception ex) { ReportFrameError("Update", ex); }
            Theme targetTheme = ResolveTheme(app, platform);
            themeController.SetTarget(targetTheme, now, ctx.AnimationsEnabled && !ctx.SystemReduceMotion);
            ctx.Theme = themeController.Evaluate(now);
            observedSelection = app.ThemeSelection;

            bool drawMain = window.Visible;
            if (drawMain && !visibleBeforePump) frameDue = window.Now;
            if (drawMain)
            {
                if (mainImagesPaused)
                {
                    imageStore.Resume();
                    mainImagesPaused = false;
                }
                imageStore.BeginFrame(frame);
                ctx.Diagnostics.ImageDecodes = imageStore.LastFrameDecodes;
                ctx.Diagnostics.ImageUploads = imageStore.LastFrameUploads;
                ctx.Diagnostics.ImageUploadBytes = imageStore.LastFrameUploadBytes;
                ctx.Diagnostics.ImageEvictions = imageStore.LastFrameEvictions;
            }
            else
            {
                if (!mainImagesPaused)
                {
                    imageStore.Pause();
                    mainImagesPaused = true;
                }
                // 隐藏期间不再需要主题切换旧画面，提前释放整窗快照纹理
                if (transition is not null)
                {
                    transition.Dispose();
                    transition = null;
                }
            }

            long tDraw = frameWatch.ElapsedMilliseconds;
            long tSubmit = tDraw;
            long tPresent = tDraw;
            double drawMs = 0;
            double submitMs = 0;
            int frameVertices = 0;
            if (drawMain)
            {
                try
                {
                    backend.BeginFrame(transparentWindow
                        ? new Color(0, 0, 0, 0)
                        : ctx.Theme.Palette.Background);

                    var ui = new Ui(ctx);
                    if (benchFrames > 0) benchWatch.Restart();
                    try
                    {
                        app.Draw(ref ui);
                        ui.EndFrame();
                    }
                    catch (Exception ex)
                    {
                        ReportFrameError("Draw", ex);
                        ctx.ResetFrameContent();
                        DrawSafeFrame(ref ui);
                    }
                    tSubmit = frameWatch.ElapsedMilliseconds;
                    drawMs = benchFrames > 0 ? benchWatch.Elapsed.TotalMilliseconds : 0;
                    if (font is not null)
                    {
                        int tables = font.CreatedTables;
                        long baked = font.GlyphsBaked;
                        ctx.Diagnostics.FontTablesCreated = tables - fontTablesSeen;
                        ctx.Diagnostics.GlyphsBaked = (int)Math.Min(int.MaxValue, baked - glyphsBakedSeen);
                        fontTablesSeen = tables;
                        glyphsBakedSeen = baked;
                    }

                    if (benchFrames > 0) benchWatch.Restart();
                    renderer.Submit(ui);
                    frameVertices = ui.VertexCount;

                    // 主题切换的扫描过渡叠在场景最上层；再次切换时把当前合成画面作为新的旧画面
                    if (transition is { Active: true })
                    {
                        transition.Draw(renderer, ctx.ViewportW, ctx.ViewportH, ctx.Theme.Palette.Accent, now);
                        if (!transition.Active)
                        {
                            transition.Dispose();
                            transition = null;
                        }
                    }
                    if (app.TakeTransitionRequest() is { } request)
                    {
                        bool captured = ctx.AnimationsEnabled && !ctx.SystemReduceMotion
                            && request.Capture(renderer.Backend, new Rect(0f, 0f, ctx.ViewportW, ctx.ViewportH),
                                window.PixelWidth, window.PixelHeight, now);
                        if (captured)
                        {
                            transition?.Dispose();
                            transition = request;
                        }
                        else
                        {
                            request.Dispose();
                        }
                    }
                    if (transition is { Active: true })
                        ctx.RequestWakeAt(now + (modernSchedule ? ModernFramePeriod() : 1.0 / 60.0));

                    // 透明窗口：帧末把四角之外按抗锯齿圆角裁掉
                    if (transparentWindow && options.WindowCornerRadius > 0f)
                        backend.ApplyRoundedWindowMask(ctx.ViewportW, ctx.ViewportH, options.WindowCornerRadius);

                    tPresent = frameWatch.ElapsedMilliseconds;
                    submitMs = benchFrames > 0 ? benchWatch.Elapsed.TotalMilliseconds : 0;

                    // 时间线到点截图：动作脚本的 shot: 和录制带子的最后一帧都走这里，
                    // 截完直接收工（和 SPICA_SHOT 一样是"拍一张就走"）。
                    if (input?.Exit(frame) == TimelineEnd.Shot && input.ShotPath is { } timedShot)
                    {
                        SaveShot(renderer, window, timedShot);
                        backend.EndFrame();
                        break;
                    }

                    if (shotPath is not null && input is null)
                    {
                        bool ready = app.ShotReady;
                        if (ready && readyFrame < 0) readyFrame = frame;
                        if ((readyFrame >= 0 && frame >= readyFrame + options.ShotSettleFrames)
                            || Environment.TickCount64 - shotStart > 30_000)
                        {
                            SaveShot(renderer, window, shotPath);
                            backend.EndFrame();
                            break;
                        }
                        // 离屏模式没有事件可等，等网络时别空转。
                        if (headless) Thread.Sleep(4);
                    }

                    // 每帧都要提交到屏幕：真实窗口靠这一步出画面。
                    backend.EndFrame();
                }
                catch (Exception ex)
                {
                    ReportFrameError("Submit/Present", ex);
                    try { backend.EndFrame(); }
                    catch (Exception endEx) { ReportFrameError("EndFrame", endEx); }
                }
            }

            // 附属窗口在主窗口之后画：事件队列已经被主窗口抽干，这里只是把输入绑到各自的窗口上
            for (int i = secondaryWindows.Count - 1; i >= 0; i--)
                if (secondaryWindows[i].IsDisposed) secondaryWindows.RemoveAt(i);
            for (int i = 0; i < secondaryWindows.Count; i++)
            {
                try { secondaryWindows[i].Frame(hostFrame, ctx.Theme); }
                catch (Exception ex) { ReportFrameError("SecondaryWindow", ex); }
            }

            // 光标在所有窗口画完后统一落定：本帧没有控件登记才回到箭头，
            // 避免悬停时每帧在箭头和手型之间来回切换导致闪烁。
            try { platform?.ResetCursor(); }
            catch (Exception ex) { ReportFrameError("ResetCursor", ex); }

            if (WheelTrace.Enabled)
                WheelTrace.Log($"[draw] now={frameNow:F4} draw={tSubmit - tDraw}ms submit={tPresent - tSubmit}ms " +
                               $"present={frameWatch.ElapsedMilliseconds - tPresent}ms");

            frame++;
            try { window.SyncTextInput(ctx.Input, drawMain && ctx.HasFocus); }
            catch (Exception ex) { ReportFrameError("SyncTextInput", ex); }

            // 输入处理（Draw 内点击）可能改了主题选择：立刻排下一帧启动过渡，不等下一个 tick
            if (modernSchedule)
            {
                var selectionAfterDraw = app.ThemeSelection;
                if (selectionAfterDraw != observedSelection)
                {
                    observedSelection = selectionAfterDraw;
                    scheduler!.MarkDirty(WakeReason.Theme);
                    nextFrameAt = Math.Min(nextFrameAt, now);
                }
            }

            if (modernSchedule)
            {
                schedTicks++;
                schedFrames++;
                if (drawMain) schedPresents++;
                // 主题过渡与可见附属窗口按连续帧驱动；其余情况以本帧排出的 NextWake 为准
                bool continuous = themeController.Transitioning || transition is { Active: true }
                    || AnyWindowVisible(secondaryWindows);
                nextFrameAt = FrameScheduler.NextFrameDeadline(now, ctx.NextWakeAt,
                    ModernFramePeriod(), continuous);
                double tickPeriod = app.TickInterval(window.Visible);
                if (!(tickPeriod >= 1.0 / 240.0)) tickPeriod = 1.0 / 240.0;
                if (tickPeriod > 2.0) tickPeriod = 2.0;
                nextTickAt = now + tickPeriod;
                TraceSched(now);
            }

            // 基准：等内容就绪后先空跑一段（预热字形/图集/布局缓存），再连续采 N 帧。
            if (benchFrames > 0 && benchDraw is not null && benchSubmit is not null)
            {
                if (benchStart < 0 && contentReady)
                {
                    benchStart = frame + options.BenchWarmupFrames;
                    FrameAllocWatch.Reset();
                }
                if (benchStart >= 0 && frame >= benchStart)
                {
                    benchDraw.Add(drawMs);
                    benchSubmit.Add(submitMs);
                    benchAllocSum += FrameAllocWatch.LastFrameBytes;
                    if (FrameAllocWatch.LastFrameBytes > benchAllocMax) benchAllocMax = FrameAllocWatch.LastFrameBytes;
                    if (benchDraw.Count >= benchFrames)
                    {
                        PrintBench(benchDraw, benchSubmit, benchAllocMax, benchAllocSum);
                        break;
                    }
                }
            }

            // 离屏又没截图任务也没输入源：画一帧就够（单帧测试用）。
            if (headless && shotPath is null && (input is null || input.Finished) && benchFrames == 0) break;

            if (input is { Finished: false })
            {
                int ms = (int)frameWatch.ElapsedMilliseconds;
                totalFrameMs += ms;
                if (ms > worstFrameMs) worstFrameMs = ms;
                if (frameVertices > maxVerts) maxVerts = frameVertices;
                if (ms > 50)
                {
                    slowFrames++;
                    if (slowLog.Length < 1600)
                        slowLog.Append($" [f{frame} {ms}ms 画{tSubmit - tDraw}+提交{ms - (tSubmit - tDraw)} " +
                                       $"{ctx.Diagnostics.Attribution}]");
                }
            }

            // 回放模式按 60 帧/秒走：虚拟播放器按真实时间推进，帧跑太快它来不及进入播放状态。
            if (input is { Finished: false }) Thread.Sleep(16);
            else if (benchFrames > 0) { }
            frameWatch.Restart();
        }

        if (schedTrace)
            Console.WriteLine($"[sched] done t={window.Now - schedStart:F1}s ticks={schedTicks} frames={schedFrames} " +
                              $"presents={schedPresents} marks={scheduler?.MarkCount ?? 0} sliceWakeups={schedSliceWakeups}");

        if (input is not null)
            Console.WriteLine($"[replay] {input.Name} frames={frame} avg={totalFrameMs / Math.Max(1, frame):F1}ms " +
                              $"worst={worstFrameMs}ms maxVerts={maxVerts} slow(>50ms)={slowFrames}{slowLog}");

        sink?.Finish();
        if (glyphRecordPath is not null) WriteGlyphRecord(glyphRecordPath);
        app.Shutdown();
        ctx.Layout.DumpSummary();
        ctx.Probe.Dump();

        for (int i = 0; i < secondaryWindows.Count; i++) secondaryWindows[i].Dispose();
        font?.Dispose();
        imageStore.Dispose();
        transition?.Dispose();
        renderer.Dispose();
        platform?.Dispose();
        window.Dispose();
    }

    private static Theme ResolveTheme(IHostedApp app, PlatformServices? platform)
        => app.Themes.Resolve(app.ThemeSelection, platform?.ColorScheme ?? ColorScheme.Unknown);

    private static long _lastErrorLogAt;
    private static int _suppressedFrameErrors;

    // 帧内异常限频输出，避免持续出错时刷爆 stderr
    internal static void ReportFrameError(string stage, Exception ex)
    {
        long now = Environment.TickCount64;
        if (now - _lastErrorLogAt >= 1000)
        {
            if (_suppressedFrameErrors > 0)
            {
                Console.Error.WriteLine($"[host] {_suppressedFrameErrors} error(s) suppressed");
                _suppressedFrameErrors = 0;
            }
            _lastErrorLogAt = now;
            Console.Error.Write($"[host] {stage}: ");
            SpicaHost.Report(ex);
        }
        else
        {
            _suppressedFrameErrors++;
        }
    }

    // 主窗口隐藏到托盘且没有附属窗口时降低刷新频率，逻辑照常更新但不绘制主窗口。
    private const double HiddenFramePeriod = 1.0 / 30.0;

    private static bool AnyWindowVisible(List<SecondaryWindow> secondaryWindows)
    {
        for (int i = 0; i < secondaryWindows.Count; i++)
            if (!secondaryWindows[i].IsDisposed && secondaryWindows[i].Visible) return true;
        return false;
    }

    // 框架自己绘制的字：控件符号、恢复模式提示。应用的源码里扫不到这些
    private const string FrameworkGlyphs = "⋮✓›…界面恢复模式：资源或控件绘制失败，已阻止进程退出。";

    // 输入源的两个来源：录制带子（绝对帧）与动作脚本（内容就绪后从第 0 帧算）。
    private static IInputSource? CreateInputSource(bool offscreen, string? shotPath)
    {
        string? play = Environment.GetEnvironmentVariable("SPICA_PLAY");
        if (!string.IsNullOrWhiteSpace(play))
        {
            if (Timeline.TryLoad(play, out Timeline? tape, out string? error))
                return new TimelinePlayer(tape!, relative: false, shotPath);

            Console.Error.WriteLine($"[replay] {error}");
            return null;
        }

        if (!offscreen || shotPath is not null) return null;

        string? actions = Environment.GetEnvironmentVariable("SPICA_SCRIPT");
        return string.IsNullOrWhiteSpace(actions)
            ? null
            : new TimelinePlayer(Timeline.CompileActions(actions!), relative: true);
    }

    private static void SaveShot(GeometryRenderer renderer, IUiWindow window, string path)
        => renderer.Backend.Capture(path, window.PixelWidth, window.PixelHeight);

    private static void WriteGlyphRecord(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, GlyphRecorder.Dump());
            Console.WriteLine($"[glyph] {GlyphRecorder.Count} 个非 ASCII 字符 -> {full}");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[glyph] 写 {path} 失败：{e.Message}");
        }
    }

    private static bool TryParseSize(string? value, out int w, out int h)
    {
        w = h = 0;
        int split = value?.IndexOf('x') ?? -1;
        if (split <= 0) return false;
        return int.TryParse(value.AsSpan(0, split), NumberStyles.Integer, CultureInfo.InvariantCulture, out w)
            && int.TryParse(value.AsSpan(split + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out h)
            && w >= 640 && h >= 480;
    }

    // 绘制里抛异常时画一屏可读的提示，而不是留一屏黑。
    internal static void DrawSafeFrame(ref Ui ui)
    {
        var p = ui.Theme.Palette;
        ui.Fill(new Rect(0, 0, ui.Context.ViewportW, ui.Context.ViewportH), p.Background);
        ui.Box(new Rect(24, 24, ui.Context.ViewportW - 48, 80), new BoxStyle
        {
            Fill = p.Danger.WithAlpha(0.16f), Border = p.Danger,
            BorderWidth = 1, Radius = 8, Padding = 12,
        });
        ui.Text("界面恢复模式：资源或控件绘制失败，已阻止进程退出。",
            new Rect(40, 40, ui.Context.ViewportW - 80, 40),
            ui.Theme.TextStyle with { Color = p.Danger });
    }

    // 分位数：最近秩法，和手写基线用同一套算法。
    private static double Percentile(double[] sorted, double p)
        => sorted.Length == 0
            ? 0
            : sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];

    private static void PrintBench(List<double> draw, List<double> submit, long allocMax, long allocSum)
    {
        var d = draw.ToArray();
        var s = submit.ToArray();
        Array.Sort(d);
        Array.Sort(s);
        Console.WriteLine($"[bench] frames={d.Length} draw p50={Percentile(d, 0.5):F3} p99={Percentile(d, 0.99):F3} " +
                          $"submit p50={Percentile(s, 0.5):F3} p99={Percentile(s, 0.99):F3} " +
                          $"total p50={Percentile(d, 0.5) + Percentile(s, 0.5):F3} p99={Percentile(d, 0.99) + Percentile(s, 0.99):F3} " +
                          $"allocAvg={allocSum / Math.Max(1, draw.Count)}B allocMax={allocMax}B");
    }
}
