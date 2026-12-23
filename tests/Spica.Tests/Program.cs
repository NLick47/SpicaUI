using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Hosting;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

// 测试入口：只做三件事——列出用例、按筛选执行、汇总结果。
// 具体用例按主题拆在 Cases/ 下（partial class），断言状态在 Harness/。
internal static partial class Program
{
    // 用例表：标签用于 --filter / --list，顺序即执行顺序。
    private static readonly (string Label, Action Body)[] Cases =
    [
        ("vertex/layout", VertexLayout),
        ("alloc/zero", ZeroAllocation),
        ("layout/flow", LayoutFlow),
        ("layout/nested", NestedLayout),
        ("interaction/click", InteractionClick),
        ("widgets/menu", MenuChecks),
        ("widgets/clipping", Clipping),
        ("text/handler-format", TextHandlerFormatting),
        ("text/handler-growth", TextHandlerGrowth),
        ("text/format", TextFormatChecks),
        ("text/unicode", UnicodeTextChecks),
        ("text/api-alloc", TextApiZeroAllocation),
        ("text/handler-coverage", HandlerCoverageChecks),
        ("anim/ease", EaseSmoothing),
        ("text/semantics", TextSemanticsChecks),
        ("anim/primitives", AnimationPrimitiveChecks),
        ("interaction/scopes", InteractionScopeChecks),
        ("text/editing", TextEditingChecks),
        ("input/scripting", InputScripting),
        ("interaction/anim", InteractionAnimation),
        ("theme/composition", ThemeComposition),
        ("theme/catalog", ThemeCatalogChecks),
        ("theme/variants", VariantStyleChecks),
        ("text/layer", TextLayerChecks),
        ("keyboard/activation", KeyboardActivation),
        ("text/kerning-wrap", KerningAndWrap),
        ("font/resolution", FontResolution),
        ("font/fallback", FontFallbackChecks),
        ("font/metrics", FontMetricsChecks),
        ("font/glyph-record", GlyphRecorderChecks),
        ("backend/caps", BackendCapsChecks),
        ("responsive", ResponsiveChecks),
        ("anim/switch", AnimationSwitchChecks),
        ("virtual/window", VirtualWindowChecks),
        ("framework/hardening", FrameworkHardeningChecks),
        ("infra/layers-defer", LayerAndDeferChecks),
        ("infra/hover-scroll", HoverAndScrollChecks),
        ("infra/choice-strip", ChoiceStripChecks),
        ("infra/transitions", TransitionChecks),
        ("infra/graphics-extras", GraphicsExtrasChecks),
        ("infra/frame-transition", FrameSnapshotChecks),
        ("infra/image-palette", ImagePaletteChecks),
        ("infra/tray-icons", TrayIconFactoryChecks),
        ("input/shortcuts", ShortcutRoutingChecks),
        ("infra/image-store", ImageStoreChecks),
        ("ui/capabilities", ModernUiCapabilitiesChecks),
        ("widgets/container", ContainerChecks),
        ("layout/measure-scope", MeasureScopeChecks),
        ("layout/text-cache", TextLayoutCacheChecks),
        ("hosting/timeline", TimelineChecks),
        ("hosting/secondary", SecondaryWindowChecks),
        ("hosting/scheduler", SchedulerChecks),
        ("layout/scroll-keys", ScrollViewKeyChecks),
        ("layout/rect-queries", RectQueryChecks),
        ("layout/math", LayoutMathChecks),
        ("layout/box-cache", LayoutBoxChecks),
        ("layout/scale", ScaleGovernanceChecks),
        ("platform/abstractions", PlatformAbstractionChecks),
        ("window/chrome", WindowChromeChecks),
        ("font/faces", FontFaceSelectionChecks),
        ("icon/geometry", IconGeometryChecks),
        ("geometry/probe", () => GeometryChecks.Run(Check)),
        ("optimize/font", OptimizationFontChecks),
        ("optimize/scroll", OptimizationScrollChecks),
        ("optimize/adaptive", OptimizationAdaptiveChecks),
        ("optimize/image", OptimizationImageChecks),
        ("optimize/clip-empty", OptimizationClipChecks),
        ("optimize/ids", OptimizationIdChecks),
        ("optimize/wheel-gesture", OptimizationWheelGestureChecks),
        ("optimize/diagnostics", OptimizationDiagnosticsChecks),
        ("optimize/text-overloads", OptimizationTextOverloadChecks),
        ("bugs/runtime", BugRuntimeChecks),
        ("bugs/render", BugRenderChecks),
        ("bugs/widgets", BugWidgetChecks),
        ("bugs/widgets-2", BugWidgetChecks2),
        ("bugs/platform-fonts", BugPlatformChecks),
        ("contracts/api", ApiSurfaceChecks),
        ("invariants/layout", LayoutInvariantChecks),
        ("perf/steady-state", SteadyStateChecks),
    ];

    private static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--list") >= 0)
        {
            foreach (var (label, _) in Cases) Console.WriteLine(label);
            return;
        }

        try
        {
            TestRunner.ParseArgs(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Environment.Exit(2);
            return;
        }

        foreach (var (label, body) in Cases)
        {
            if (!TestRunner.ShouldRun(label)) continue;
            TestRunner.BeginGroup(label);
            body();
            TestRunner.EndGroup();
        }

        TestRunner.Finish();
    }

    // 所有断言都走这里：名称写"应该成立的事实"，detail 放实际值。
    private static void Check(string name, bool ok, string? detail = null)
    {
        if (ok) TestRunner.Pass(name);
        else TestRunner.Fail(name, detail);
    }
}
