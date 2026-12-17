using System;
using System.IO;
using Spica.Abstractions;
using Spica.Render;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

internal static partial class Program
{
    private static void OptimizationFontChecks()
    {
        Console.WriteLine("[Optimize/font policy + prewarm]");
        var theme = Theme.Default.With(m: Metrics.Default with { FontSize = 14f });

        var t14 = new GlyphTable(128, 19, 15, 14f);
        var warnSet = new FontSet(t14);
        float warnAsked = 0f;
        warnSet.SetFactory(size =>
        {
            warnAsked = size;
            return new GlyphTable(128, (int)(size * 1.4f), (int)size, size);
        });
        var ctx = new UiContext { Theme = theme, Fonts = warnSet };
        ctx.BeginFrame(0, 400f, 300f);
        ctx.ResolveFont(24f, out float rWarn);
        Check("warn policy still bakes off-grid size", warnAsked == 24f && warnSet.CreatedTables == 1
            && ctx.Diagnostics.OffGridFontRequests == 1, $"asked={warnAsked} created={warnSet.CreatedTables} off={ctx.Diagnostics.OffGridFontRequests}");
        Check("warn policy keeps exact residual", MathF.Abs(rWarn - 1f) < 1e-4f, rWarn.ToString("F3"));

        var t14Snap = new GlyphTable(128, 19, 15, 14f);
        var snapSet = new FontSet(t14Snap);
        float snapAsked = 0f;
        snapSet.SetFactory(size =>
        {
            snapAsked = size;
            return new GlyphTable(128, (int)(size * 1.4f), (int)size, size);
        });
        ctx.Theme = theme;
        ctx.Fonts = snapSet;
        ctx.FontSizePolicy = FontSizePolicy.Snap;
        ctx.BeginFrame(0.016, 400f, 300f);
        var snapped = ctx.ResolveFont(24f, out float rSnap);
        Check("snap policy snaps to nearest type-scale bucket", snapAsked == 22f && snapped is not null
            && MathF.Abs(snapped.Size - 22f) < 0.01f && MathF.Abs(rSnap - 1f) < 1e-4f
            && ctx.Diagnostics.FontSizesSnapped == 1,
            $"asked={snapAsked} size={snapped?.Size} snapped={ctx.Diagnostics.FontSizesSnapped}");
        int tablesBefore = snapSet.CreatedTables;
        ctx.ResolveFont(14f, out _);
        Check("snap policy leaves base font size alone", snapSet.CreatedTables == tablesBefore && snapAsked == 22f,
            $"created={snapSet.CreatedTables} asked={snapAsked}");

        var t14Guard = new GlyphTable(128, 19, 15, 14f);
        var t22Guard = new GlyphTable(128, 29, 23, 22f);
        var guardSet = new FontSet(t14Guard, t22Guard);
        int guardFactoryCalls = 0;
        guardSet.SetFactory(size =>
        {
            guardFactoryCalls++;
            return new GlyphTable(128, (int)(size * 1.4f), (int)size, size);
        });
        ctx.Fonts = guardSet;
        ctx.FontSizePolicy = FontSizePolicy.Guard;
        ctx.BeginFrame(0.032, 400f, 300f);
        var guarded = ctx.ResolveFont(24f, out float rGuard);
        Check("guard policy scales from nearest table without baking",
            guardFactoryCalls == 0 && ReferenceEquals(guarded, t22Guard)
            && MathF.Abs(rGuard - 24f / 22f) < 1e-4f && ctx.Diagnostics.FontSizesGuarded == 1,
            $"calls={guardFactoryCalls} table={guarded?.Size} residual={rGuard:F3} guarded={ctx.Diagnostics.FontSizesGuarded}");

        var prewarmTable = new GlyphTable(128, 16, 12, 21f);
        int bakes = 0;
        prewarmTable.OnDemandBaker = cp =>
        {
            if (cp < 32 || cp > 126) return false;
            prewarmTable.Set(cp, new Glyph
            {
                Advance = 8f, Width = 6, Height = 10, BearingX = 1f, BearingY = 10f,
                Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
            });
            bakes++;
            return true;
        };
        var preCtx = new UiContext { Glyphs = prewarmTable };
        preCtx.BeginFrame(0, 400f, 300f);
        var preUi = new Ui(preCtx);
        int first = preUi.PrepareText($"AB", maxGlyphs: 1);
        int second = preUi.PrepareText($"AB", maxGlyphs: 1);
        int third = preUi.PrepareText($"AB", maxGlyphs: 1);
        Check("PrepareText respects glyph budget", first == 1 && second == 1 && third == 0 && bakes == 2
            && preCtx.Diagnostics.GlyphsPrewarmed == 2,
            $"first={first} second={second} third={third} bakes={bakes} pre={preCtx.Diagnostics.GlyphsPrewarmed}");
    }

    private static void OptimizationScrollChecks()
    {
        Console.WriteLine("[Optimize/axis scroll]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        var ui = new Ui(ctx);

        UiFrame rowBody = (ref Ui u) =>
        {
            for (int i = 0; i < 3; i++)
            {
                var r = u.Slot(SizeSpec.Fixed(100f), SizeSpec.Fixed(50f)).Rect;
                u.Fill(r, Color.White);
            }
        };

        ctx.BeginFrame(0, 400f, 300f);
        float maxX0 = 0f;
        using (var sv = ui.ScrollView("h-scroll", new Rect(0f, 0f, 200f, 50f), rowBody, ScrollAxis.Horizontal))
            maxX0 = sv.MaxScrollX;
        Check("horizontal content measures width", MathF.Abs(maxX0 - 100f) < 0.01f, maxX0.ToString("F2"));

        ctx.BeginFrame(0.016, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 10f;
        ctx.Input.MouseY = 10f;
        ctx.Input.WheelPixelsX = -30f;
        float scrollX1 = 0f;
        using (var sv = ui.ScrollView("h-scroll", new Rect(0f, 0f, 200f, 50f), rowBody, ScrollAxis.Horizontal))
            scrollX1 = sv.ScrollX;
        Check("horizontal wheel scrolls content", scrollX1 > 0.01f, scrollX1.ToString("F2"));
        Check("horizontal cached layout hits without re-measure", ctx.Layout.MeasureNodes == 0,
            ctx.Layout.MeasureNodes.ToString());

        ctx.BeginFrame(0.032, 400f, 300f);
        ui = new Ui(ctx);
        float beforeEnsure = 0f;
        using (var sv = ui.ScrollView("h-scroll", new Rect(0f, 0f, 200f, 50f), rowBody, ScrollAxis.Horizontal))
        {
            beforeEnsure = sv.ScrollX;
            sv.EnsureVisibleX(280f, 40f);
        }
        ctx.BeginFrame(0.048, 400f, 300f);
        ui = new Ui(ctx);
        float afterEnsure = 0f;
        using (var sv = ui.ScrollView("h-scroll", new Rect(0f, 0f, 200f, 50f), rowBody, ScrollAxis.Horizontal))
            afterEnsure = sv.ScrollX;
        Check("EnsureVisibleX animates toward the item", afterEnsure > beforeEnsure && afterEnsure <= 100f,
            $"before={beforeEnsure:F2} after={afterEnsure:F2}");

        UiFrame canvasBody = (ref Ui u) =>
        {
            var r = u.Context.Allocate(400f, 300f);
            u.Fill(r, Color.White);
        };
        ctx.BeginFrame(0.064, 400f, 300f);
        ctx.Input.MouseX = 30f;
        ctx.Input.MouseY = 30f;
        ctx.Input.WheelPixelsX = -5f;
        ctx.Input.WheelPixelsY = -10f;
        float bothX = 0f, bothY = 0f, bothMaxX = 0f, bothMaxY = 0f;
        ui = new Ui(ctx);
        using (var sv = ui.ScrollView("both-scroll", new Rect(20f, 30f, 200f, 100f), canvasBody, ScrollAxis.Both))
        {
            bothX = sv.ScrollX;
            bothY = sv.ScrollY;
            bothMaxX = sv.MaxScrollX;
            bothMaxY = sv.MaxScrollY;
        }
        Check("dual-axis measures both extents", MathF.Abs(bothMaxX - 200f) < 0.01f && MathF.Abs(bothMaxY - 200f) < 0.01f,
            $"{bothMaxX}x{bothMaxY}");
        Check("dual-axis wheel updates both axes", bothX > 0.01f && bothY > 0.01f,
            $"x={bothX:F2} y={bothY:F2}");
    }

    private static void OptimizationAdaptiveChecks()
    {
        Console.WriteLine("[Optimize/adaptive layout + cards]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        var cells = new Rect[5];
        float afterY = 0f;
        using (ui.Column(new Rect(0f, 0f, 250f, 300f), gap: 0f))
        {
            using (ui.Wrap(gapX: 10f, gapY: 5f))
            {
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = ctx.Allocate(100f, 40f);
            }
            afterY = ctx.Allocate(0f, 10f).Y;
        }
        Check("wrap moves overflow item to next row",
            MathF.Abs(cells[0].X) < 0.01f && MathF.Abs(cells[1].X - 110f) < 0.01f
            && MathF.Abs(cells[2].X) < 0.01f && MathF.Abs(cells[2].Y - 45f) < 0.01f
            && MathF.Abs(cells[4].Y - 90f) < 0.01f,
            $"c1={cells[1]} c2={cells[2]} c4={cells[4]}");
        Check("wrap reports row-computed auto height", MathF.Abs(afterY - 130f) < 0.01f, afterY.ToString("F2"));

        Check("aspect helpers derive height/width", MathF.Abs(ui.AspectHeight(160f, 2f) - 80f) < 0.01f
            && MathF.Abs(ui.AspectWidth(80f, 2f) - 160f) < 0.01f);
        var fitted = ui.AspectRect(new Rect(0f, 0f, 100f, 100f), 2f, 0.5f, 0.5f);
        Check("AspectRect fits inside area and aligns", MathF.Abs(fitted.W - 100f) < 0.01f
            && MathF.Abs(fitted.H - 50f) < 0.01f && MathF.Abs(fitted.Y - 25f) < 0.01f, fitted.ToString());

        var adaptiveGrid = new GridLayout(new Rect(10f, 20f, 320f, 0f), 3, 8f, 40f);
        float[] rowHeights = [30f, 70f];
        var cell4 = adaptiveGrid.Cell(4, rowHeights);
        Check("GridLayout accepts per-row heights", MathF.Abs(cell4.Y - 58f) < 0.01f
            && MathF.Abs(cell4.H - 70f) < 0.01f && MathF.Abs(adaptiveGrid.ContentHeight(rowHeights) - 108f) < 0.01f,
            $"cell4={cell4} total={adaptiveGrid.ContentHeight(rowHeights)}");

        ctx.BeginFrame(0.016, 400f, 300f);
        ui = new Ui(ctx);
        int beforeVertices = ui.VertexCount;
        using (ui.Card(new Rect(10f, 10f, 120f, 90f), ui.Theme.BoxStyle with { Padding = 8f }, shadow: true))
        {
            Rect inner = ctx.Allocate(0f, 20f);
            Check("card content is inset by padding", MathF.Abs(inner.X - 18f) < 0.01f
                && MathF.Abs(inner.Y - 18f) < 0.01f, inner.ToString());
        }
        Check("card draws surface vertices", ui.VertexCount > beforeVertices);

        ctx.BeginFrame(0.032, 400f, 300f);
        ctx.Input.MouseX = 80f;
        ctx.Input.MouseY = 80f;
        ctx.Input.LeftPressed = true;
        ctx.Input.LeftDown = true;
        ctx.IdCollisionChecks = true;
        ui = new Ui(ctx);
        var tileRect = new Rect(10f, 10f, 172f, 220f);
        AtlasRect? noCover = null;
        WidgetState pressState;
        using (ui.IdScope("page-a"))
            pressState = ui.MediaTile("tile", tileRect, noCover, $"{0} Title", "Sub");
        Check("media tile captures press", pressState.Held, $"held={pressState.Held}");

        ctx.BeginFrame(0.048, 400f, 300f);
        ctx.Input.MouseX = 80f;
        ctx.Input.MouseY = 80f;
        ctx.Input.LeftDown = false;
        ctx.Input.LeftReleased = true;
        ui = new Ui(ctx);
        WidgetState clickState;
        using (ui.IdScope("page-a"))
            clickState = ui.MediaTile("tile", tileRect, noCover, $"{0} Title", "Sub");
        Check("media tile clicks", clickState.Clicked);
        using (ui.IdScope("page-b"))
            ui.MediaTile("tile", new Rect(220f, 10f, 172f, 220f), noCover, "Other", "Sub");
        Check("scoped media tiles do not collide", ctx.Diagnostics.DuplicateIds == 0,
            ctx.Diagnostics.DuplicateIds.ToString());
    }

    private sealed class FakeBackdrop : IBackdrop
    {
        public void Request(in Rect rect) { }
        public bool TryGet(in Rect rect, out AtlasRect src, out Rect area)
        {
            src = new AtlasRect(0, 0, 4, 4, 64, 64);
            area = new Rect(0, 0, 4, 4);
            return true;
        }
    }

    private static void OptimizationImageChecks()
    {
        Console.WriteLine("[Optimize/image pipeline]");
        string dir = Path.Combine(Path.GetTempPath(), "spica-image-opt-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            string whitePath = Path.Combine(dir, "white.png");
            WritePng(whitePath, 16, 16, SolidRgba(16, 16, 255, 255, 255));
            string smallPath = Path.Combine(dir, "small.png");
            WritePng(smallPath, 4, 4, SolidRgba(4, 4, 240, 20, 20));
            string bigPath = Path.Combine(dir, "big.png");
            WritePng(bigPath, 32, 32, SolidRgba(32, 32, 20, 20, 240));
            string blurPath = Path.Combine(dir, "blur.png");
            var blurSource = new byte[7 * 7 * 4];
            for (int i = 0; i < 49; i++) blurSource[i * 4 + 3] = 255;
            int center = (3 * 7 + 3) * 4;
            blurSource[center] = 255; blurSource[center + 1] = 255; blurSource[center + 2] = 255;
            WritePng(blurPath, 7, 7, blurSource);

            var backend = new FakeBackend();
            using var atlas = new Atlas(backend, 64);
            atlas.ReserveImages(48);
            using (var store = new ImageStore(atlas, synchronousDecode: true))
            {
                var raw = store.Request("raw", whitePath, 16, 16,
                    new ImageOptions { Fit = ImageFit.Contain, CornerRatio = 0.25f, BakeCorners = false });
                store.BeginFrame(1);
                bool rawOk = store.TryGet(raw, out var rawRect);
                var rawPixels = ReadAtlasRgba(atlas, rawRect);
                Check("unbaked corners keep source alpha and metadata",
                    rawOk && rawPixels[3] == 255 && MathF.Abs(store.CornerRatio(raw) - 0.25f) < 1e-4f
                    && store.LastFrameDecodes == 1 && store.LastFrameUploads == 1,
                    $"corner={rawPixels[3]} ratio={store.CornerRatio(raw)} decodes={store.LastFrameDecodes}");

                store.BeginFrame(2);
                Check("steady frame reports zero image work",
                    store.LastFrameDecodes == 0 && store.LastFrameUploads == 0);

                var blurred = store.Request("blur", blurPath, 7, 7,
                    new ImageOptions { Fit = ImageFit.Contain, BakeCorners = false, BlurRadius = 1.5f });
                store.BeginFrame(3);
                bool blurOk = store.TryGet(blurred, out var blurRect);
                var blurPixels = ReadAtlasRgba(atlas, blurRect);
                int neighbor = (3 * 7 + 2) * 4;
                Check("decode blur spreads center into neighbors", blurOk
                    && blurPixels[center] > 0 && blurPixels[neighbor] > 0, $"center={blurPixels[center]} near={blurPixels[neighbor]}");

                ImageVariant[] variants = [new(smallPath, 4, 4), new(bigPath, 32, 32)];
                Check("responsive variant picks smallest fitting",
                    ImageStore.SelectVariant(variants, 3, 3) == 0
                    && ImageStore.SelectVariant(variants, 10, 10) == 1
                    && ImageStore.SelectVariant(variants, 3, 3, pixelRatio: 4f) == 1);
                var small = store.RequestResponsive("resp", variants, 3, 3, new ImageOptions());
                var large = store.RequestResponsive("resp", variants, 10, 10, new ImageOptions());
                store.BeginFrame(4);
                bool smallOk = store.TryGet(small, out var smallRect) && store.State(large) == ImageState.Ready;
                bool largeOk = store.TryGet(large, out var largeRect);
                var smallPixels = ReadAtlasRgba(atlas, smallRect);
                var largePixels = ReadAtlasRgba(atlas, largeRect);
                Check("responsive requests decode the chosen variant",
                    smallOk && largeOk && smallPixels[0] > 200 && smallPixels[2] < 60
                    && largePixels[2] > 200 && largePixels[0] < 60,
                    $"small=({smallPixels[0]},{smallPixels[2]}) large=({largePixels[0]},{largePixels[2]})");
            }

            var rgba = new byte[5 * 5 * 4];
            for (int i = 0; i < 25; i++) { rgba[i * 4] = 255; rgba[i * 4 + 1] = 255; rgba[i * 4 + 2] = 255; rgba[i * 4 + 3] = 255; }
            var image = PngImage.FromRgba(5, 5, rgba);
            var masked = image.CornerMasked(0.25f);
            Check("CornerMasked returns a masked copy", image.Pixel(0, 0).A == 255 && masked.Pixel(0, 0).A < 40,
                $"orig={image.Pixel(0, 0).A} masked={masked.Pixel(0, 0).A}");
            var blurImg = PngImage.FromRgba(5, 5, rgba);
            var blurredImg = blurImg.Blurred(1f);
            Check("PngImage.Blurred keeps uniform colors intact", blurredImg.Pixel(2, 2).A == 255);

            var ctx = new UiContext();
            ctx.Backdrop = new FakeBackdrop();
            ctx.BeginFrame(0, 400f, 300f);
            var ui = new Ui(ctx);
            int before = ui.VertexCount;
            bool blurredWidget = ui.BackdropBlur(new Rect(10f, 10f, 60f, 40f), 8f, Color.White.WithAlpha(20));
            Check("BackdropBlur widget draws backdrop", blurredWidget && ui.VertexCount > before);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void OptimizationIdChecks()
    {
        Console.WriteLine("[Optimize/id scopes + nested priority]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        int a, b, after;
        using (ui.IdScope("page"))
        {
            a = ui.Id("card");
            using (ui.IdScope("list"))
                b = ui.Id("card");
        }
        after = ui.Id("card");
        Check("scoped ids are namespaced and stable",
            a != b && a != after && b != WidgetId.Hash("card") && after == WidgetId.Hash("card")
            && a == WidgetId.Mix(WidgetId.Mix(0, WidgetId.Hash("page")), WidgetId.Hash("card")),
            $"{a:X8} {b:X8} {after:X8}");

        ctx.BeginFrame(0.016, 400f, 300f);
        ui = new Ui(ctx);
        ctx.IdCollisionChecks = true;
        var dupRect = new Rect(0f, 0f, 20f, 20f);
        Interaction.Update(ctx, 12345, dupRect, focusable: false);
        Interaction.Update(ctx, 12345, dupRect, focusable: false);
        Interaction.Update(ctx, 54321, dupRect, focusable: false);
        Check("duplicate interaction ids are diagnosed", ctx.Diagnostics.DuplicateIds == 1
            && ctx.LastDuplicateId == 12345 && ctx.TotalDuplicateIds == 1,
            $"dup={ctx.Diagnostics.DuplicateIds} last={ctx.LastDuplicateId}");

        int parentId = 9001, childId = 9002;
        var parentRect = new Rect(0f, 0f, 200f, 80f);
        var childRect = new Rect(20f, 20f, 50f, 30f);

        ctx.BeginFrame(0.032, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 30f;
        ctx.Input.MouseY = 30f;
        ctx.Input.LeftPressed = true;
        ctx.Input.LeftDown = true;
        WidgetState parentSt, childSt = default;
        using (ui.ActionGroup(parentId, parentRect, out parentSt, focusable: false))
            childSt = ui.Action(childId, childRect, focusable: false);
        Check("nested child steals capture from parent", parentSt.Held && childSt.Held
            && ctx.ActiveId == childId,
            $"active={ctx.ActiveId} childHeld={childSt.Held}");

        ctx.BeginFrame(0.048, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 30f;
        ctx.Input.MouseY = 30f;
        ctx.Input.LeftReleased = true;
        using (ui.ActionGroup(parentId, parentRect, out parentSt, focusable: false))
            childSt = ui.Action(childId, childRect, focusable: false);
        Check("nested release clicks child only", childSt.Clicked && !parentSt.Clicked,
            $"parent={parentSt.Clicked} child={childSt.Clicked}");

        ctx.BeginFrame(0.064, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 150f;
        ctx.Input.MouseY = 60f;
        ctx.Input.LeftPressed = true;
        ctx.Input.LeftDown = true;
        using (ui.ActionGroup(parentId, parentRect, out parentSt, focusable: false))
            childSt = ui.Action(childId, childRect, focusable: false);
        ctx.BeginFrame(0.08, 400f, 300f);
        ui = new Ui(ctx);
        ctx.Input.MouseX = 150f;
        ctx.Input.MouseY = 60f;
        ctx.Input.LeftReleased = true;
        using (ui.ActionGroup(parentId, parentRect, out parentSt, focusable: false))
            childSt = ui.Action(childId, childRect, focusable: false);
        Check("nested click outside child reaches parent", parentSt.Clicked && !childSt.Clicked,
            $"parent={parentSt.Clicked} child={childSt.Clicked}");
    }

    private static void OptimizationWheelGestureChecks()
    {
        Console.WriteLine("[Optimize/wheel gesture axis]");
        var input = new InputSnapshot();
        double now = 0;
        float xTotal = 0f, yTotal = 0f;
        for (int i = 0; i < 6; i++)
        {
            now += 1.0 / 60.0;
            input.BeginFrame(now);
            input.AddWheel(0.6f, 0.02f, WheelKind.Trackpad, 10f, now);
            xTotal += input.WheelPixelsX;
            yTotal += input.WheelPixelsY;
        }
        Check("horizontal trackpad gesture keeps x pixels", MathF.Abs(xTotal - 36f) < 0.01f,
            xTotal.ToString("F2"));
        Check("horizontal trackpad gesture drops vertical noise", yTotal == 0f, yTotal.ToString("F2"));

        now += 0.5;
        input.BeginFrame(now);
        input.AddWheel(0.03f, -0.8f, WheelKind.Trackpad, 10f, now);
        Check("new gesture after idle locks to vertical axis",
            MathF.Abs(input.WheelPixelsY + 8f) < 0.01f && input.WheelPixelsX == 0f,
            $"x={input.WheelPixelsX:F2} y={input.WheelPixelsY:F2}");

        var heldInput = new InputSnapshot();
        heldInput.AddWheel(1.5f, 0f, WheelKind.Unknown, 10f, 0.0);
        heldInput.AddWheel(1.5f, 0f, WheelKind.Unknown, 10f, 0.016);
        Check("integer horizontal trackpad gesture resolves to pixels",
            heldInput.WheelPixelsX == 30f && heldInput.WheelPixelsY == 0f && heldInput.WheelNotches == 0f,
            $"x={heldInput.WheelPixelsX:F1} y={heldInput.WheelPixelsY:F1} n={heldInput.WheelNotches:F1}");

        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        UiFrame tall = (ref Ui u) =>
        {
            var r = u.Context.Allocate(180f, 400f);
            u.Fill(r, Color.White);
        };
        var ui = new Ui(ctx);
        double clock = 0;
        float scrollY = 0f;
        float gestureX = 0f;
        for (int i = 0; i < 4; i++)
        {
            clock += 1.0 / 60.0;
            ctx.BeginFrame(clock, 400f, 300f);
            ctx.Input.MouseX = 50f;
            ctx.Input.MouseY = 50f;
            ctx.Input.AddWheel(0.7f, 0.015f, WheelKind.Trackpad, 10f, clock);
            gestureX += ctx.Input.WheelPixelsX;
            ui = new Ui(ctx);
            using (var sv = ui.ScrollView("vertical-under-horizontal", new Rect(0f, 0f, 200f, 100f), tall))
            {
                scrollY = sv.ScrollY;
            }
        }
        Check("horizontal swipe over vertical scroll view keeps vertical offset",
            scrollY == 0f && gestureX > 0f, $"y={scrollY:F2} x={gestureX:F2}");

        clock += 0.5;
        ctx.BeginFrame(clock, 400f, 300f);
        ctx.Input.MouseX = 50f;
        ctx.Input.MouseY = 50f;
        ctx.Input.AddWheel(0.02f, -0.6f, WheelKind.Trackpad, 10f, clock);
        float verticalNoise = ctx.Input.WheelPixelsX;
        float verticalPixels = ctx.Input.WheelPixelsY;
        ui = new Ui(ctx);
        using (var sv = ui.ScrollView("vertical-under-horizontal", new Rect(0f, 0f, 200f, 100f), tall))
        {
            scrollY = sv.ScrollY;
        }
        Check("vertical swipe scrolls page and ignores x noise",
            verticalNoise == 0f && verticalPixels < 0f && scrollY > 0f,
            $"noise={verticalNoise:F2} px={verticalPixels:F2} y={scrollY:F2}");
    }

    private sealed class RecordingBackend : IRenderBackend
    {
        public int SubmittedVertices;
        public int DrawCalls;
        public float MinAlpha = 1f;
        public float MaxAlpha;

        public BackendCaps Caps => BackendCaps.Standard;
        public string Name => "recording";
        public string? LastError => null;
        public bool SupportsStencil => false;
        public bool SupportsShaderBlur => false;

        public TextureHandle CreateTexture(int width, int height, bool renderTarget = false)
            => new(new IntPtr(1));

        public void DestroyTexture(TextureHandle texture) { }

        public void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
            ReadOnlySpan<byte> pixels, int pitch) { }

        public bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
            ReadOnlySpan<int> indices, Rect? clip)
        {
            DrawCalls++;
            SubmittedVertices += vertices.Length;
            for (int i = 0; i < vertices.Length; i++)
            {
                float a = vertices[i].A;
                if (a < MinAlpha) MinAlpha = a;
                if (a > MaxAlpha) MaxAlpha = a;
            }
            return true;
        }

        public void BeginFrame(in Color clear) { }
        public void EndFrame() { }
        public bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height)
        {
            width = 0;
            height = 0;
            return false;
        }

        public bool Capture(string path, int width, int height) => false;
        public void Dispose() { }
    }

    private static void OptimizationClipChecks()
    {
        Console.WriteLine("[Optimize/empty clip spans]");
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        ui.Fill(new Rect(10f, 10f, 40f, 40f), Color.White);
        using (ui.Clip(new Rect(0f, 0f, 100f, 100f)))
        {
            ui.Fill(new Rect(20f, 20f, 20f, 20f), Color.White);
            using (ui.Clip(new Rect(200f, 200f, 50f, 50f)))
                ui.Fill(new Rect(210f, 210f, 20f, 20f), Color.White);
            ui.Fill(new Rect(60f, 60f, 20f, 20f), Color.White);
        }
        ui.Fill(new Rect(120f, 20f, 20f, 20f), Color.White);

        var backend = new RecordingBackend();
        using var renderer = new GeometryRenderer(backend, 512, 1f);
        renderer.Submit(ui);
        Check("empty clip span submits no geometry", backend.SubmittedVertices == 16,
            $"vertices={backend.SubmittedVertices} draws={backend.DrawCalls}");
        Check("empty clip span keeps sibling draws", backend.DrawCalls >= 2, backend.DrawCalls.ToString());

        ctx.BeginFrame(0.016, 400f, 300f);
        ui = new Ui(ctx);
        using (ui.ClipRounded(new Rect(0f, 0f, 100f, 100f), 12f))
        using (ui.Clip(new Rect(200f, 200f, 50f, 50f)))
            ui.Fill(new Rect(210f, 210f, 20f, 20f), Color.White);
        backend.SubmittedVertices = 0;
        renderer.Submit(ui);
        Check("empty nested clip inside rounded clip submits nothing", backend.SubmittedVertices == 0,
            backend.SubmittedVertices.ToString());

        ctx.BeginFrame(0.032, 400f, 300f);
        ui = new Ui(ctx);
        using (ui.ClipRounded(new Rect(10f, 10f, 28f, 28f), 14f))
            ui.Fill(new Rect(0f, 0f, 100f, 100f), Color.White);
        backend.MinAlpha = 1f;
        backend.MaxAlpha = 0f;
        renderer.Submit(ui);
        Check("rounded clip edge emits feather alpha for antialiasing",
            backend.MinAlpha < 0.01f && backend.MaxAlpha > 0.99f,
            $"min={backend.MinAlpha:F2} max={backend.MaxAlpha:F2}");
    }

    private static void OptimizationDiagnosticsChecks()
    {
        Console.WriteLine("[Optimize/frame attribution]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        Check("first measure is a cache miss then hits", ui.MeasureText("abc") > 0
            && ctx.Diagnostics.TextMeasureMisses == 1, ctx.Diagnostics.TextMeasureMisses.ToString());
        ui.MeasureText("abc");
        Check("repeated measure stays cached", ctx.Diagnostics.TextMeasureMisses == 1,
            ctx.Diagnostics.TextMeasureMisses.ToString());
        ui.Text("wrap me", new Rect(0f, 0f, 200f, 30f), new TextStyle { Color = Color.White });
        Check("text wrap miss is attributed", ctx.Diagnostics.TextWrapMisses >= 1,
            ctx.Diagnostics.TextWrapMisses.ToString());
        string attr = ctx.Diagnostics.Attribution;
        Check("attribution string carries counters", attr.Contains("font=+") && attr.Contains("glyph=+")
            && attr.Contains("textMiss=+") && attr.Contains("img=") && attr.Contains("dupId=+"));

        var d = new FrameDiagnostics { FontTablesCreated = 2, GlyphsBaked = 5, ImageDecodes = 1 };
        d.BeginFrame();
        Check("diagnostics BeginFrame resets attribution counters", d.FontTablesCreated == 0
            && d.GlyphsBaked == 0 && d.ImageDecodes == 0 && d.Frame == 1);
    }

    private static void OptimizationTextOverloadChecks()
    {
        Console.WriteLine("[Optimize/text overload consistency]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        int before = ui.VertexCount;
        ui.Toast($"toast {1}", null);
        using (ui.Group($"{2} group"))
            ui.TextLine($"{3} line", 20f);
        bool expanded = true;
        using (ui.Collapsible("col", $"{4} title", ref expanded))
            ui.TextLine("body", 18f);
        Check("handler overloads compile and draw new widgets", ui.VertexCount > before);

        static void Frame(ref Ui u, UiContext c, double t)
        {
            c.BeginFrame(t, 400f, 300f);
            using (u.Column(new Rect(0f, 0f, 300f, 300f), gap: 2f))
            {
                u.TextLine($"{1} line", 20f);
                using (u.Group($"{2} group", 80f))
                    u.Label($"inside {3}");
                bool open = true;
                using (u.Collapsible("col-zero", $"{4} title", ref open)) { }
            }
            u.EndFrame();
        }

        for (int i = 0; i < 200; i++) Frame(ref ui, ctx, i * 0.016);
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        const int frames = 500;
        for (int i = 0; i < frames; i++) Frame(ref ui, ctx, (200 + i) * 0.016);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;
        Check("new text handler APIs allocate nothing", allocated == 0,
            $"{allocated} bytes ({(double)allocated / frames:F2} B/frame)");
    }
}
