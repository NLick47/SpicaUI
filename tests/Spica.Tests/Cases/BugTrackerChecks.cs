using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Spica.Abstractions;
using Spica.GlyphGen;
using Spica.Hosting;
using Spica.Render;
using Spica.Runtime;
using Spica.Text;
using Spica.Widgets;

namespace Spica.Tests;

internal static partial class Program
{
    private sealed class CountingBackend : IRenderBackend
    {
        public readonly List<int> Calls = new();
        public BackendCaps Caps => BackendCaps.Standard;
        public string Name => "count";
        public string? LastError => null;
        public bool SupportsStencil => false;
        public bool SupportsShaderBlur => false;
        public TextureHandle CreateTexture(int width, int height, bool renderTarget = false) => new(new IntPtr(1));
        public void DestroyTexture(TextureHandle texture) { }
        public void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
            ReadOnlySpan<byte> pixels, int pitch) { }
        public bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
            ReadOnlySpan<int> indices, Rect? clip)
        {
            Calls.Add(vertices.Length);
            return true;
        }
        public void BeginFrame(in Color clear) { }
        public void EndFrame() { }
        public bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height)
        {
            width = Math.Max(1, (int)rect.W);
            height = Math.Max(1, (int)rect.H);
            int need = width * height * 4;
            if (pixels.Length < need) { width = 0; height = 0; return false; }
            pixels[..need].Fill(128);
            return true;
        }
        public bool Capture(string path, int width, int height) => false;
        public void Dispose() { }
    }

    private static GlyphTable TestGlyphs(float advance = 8f, bool includeEmoji = false)
    {
        var t = new GlyphTable(GlyphTable.UnicodeCapacity, lineHeight: 16, ascent: 12, size: 21f);
        for (int c = 32; c < 127; c++)
            t.Set(c, new Glyph
            {
                Advance = advance, Width = 6, Height = 10, BearingX = 1f, BearingY = 10f,
                Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
            });
        t.Set('•', new Glyph
        {
            Advance = advance, Width = 6, Height = 10, BearingX = 1f, BearingY = 10f,
            Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
        });
        if (includeEmoji)
            t.Set(0x1F600, new Glyph
            {
                Advance = 16f, Width = 14, Height = 14, BearingX = 1f, BearingY = 12f,
                Atlas = new AtlasRect(0, 0, 14, 14, 512, 512),
            });
        return t;
    }

    private static void BugRuntimeChecks()
    {
        Console.WriteLine("[Bugs/runtime]");

        // R1
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400, 300);
        int negId = WidgetId.Hash("btn-10");
        if (negId >= 0) negId = -1430824665;
        var values = new ValueAnimator(8);
        values.Set(negId, 0.75f);
        int removed = values.SweepExpired(100, 10);
        Check("R1 value animator sweeps negative ids", removed == 1 && values.Get(negId, -999f) == -999f);
        values.Set(negId, 0.75f);
        for (int k = 1; k <= 70; k++) values.Set(k, 1f);
        Check("R1 value animator keeps negative id through rehash",
            MathF.Abs(values.Get(negId, -999f) - 0.75f) < 1e-4f);

        var colors = new ColorAnimator(8);
        colors.Set(negId, new Color(10, 20, 30, 255));
        int colorRemoved = colors.SweepExpired(100, 10);
        Check("R1 color animator sweeps negative ids", colorRemoved == 1
            && colors.Get(negId, new Color(1, 2, 3, 4)) == new Color(1, 2, 3, 4));
        colors.Set(negId, new Color(10, 20, 30, 255));
        for (int k = 1; k <= 70; k++) colors.Set(k, new Color((byte)k, 0, 0, 255));
        Check("R1 color animator keeps negative id through rehash",
            colors.Get(negId) == new Color(10, 20, 30, 255));

        var inter = new InteractionAnimator(8);
        inter.Advance(ctx, negId, true, false, 0.016f, Motion.Default);
        for (int k = 1; k <= 6; k++) inter.Advance(ctx, k, false, false, 0.016f, Motion.Default);
        inter.Get(negId, out float negHover, out _);
        Check("R1 interaction animator keeps negative id through rehash", negHover > 0.99f);
        ctx.BeginFrame(20, 400, 300);
        int interRemoved = inter.SweepExpired(40, 10);
        inter.Get(negId, out float afterSweep, out _);
        Check("R1 interaction animator sweeps negative ids", interRemoved >= 1 && afterSweep == 0f);

        // R2
        var lctx = new UiContext { Glyphs = FakeGlyphs.Create() };
        lctx.BeginFrame(0, 400, 400);
        var ui = new Ui(lctx);
        Rect second = default, afterColumn = default, afterPad = default;
        using (ui.Column(new Rect(0, 0, 400, 400), gap: 0f))
        {
            using (ui.Column(gap: 0f))
            {
                lctx.Allocate(100, 30);
                second = lctx.Allocate(100, 30);
            }
            afterColumn = lctx.Allocate(100, 30);
            using (ui.Padding(10f))
            {
                lctx.Allocate(100, 30);
                lctx.Allocate(100, 30);
            }
            afterPad = lctx.Allocate(100, 30);
        }
        Check("R2 nested column advances past second child bottom",
            MathF.Abs(afterColumn.Y - second.Bottom) < 0.01f, $"bottom={second.Bottom} after={afterColumn.Y}");
        Check("R2 padding advances full content plus bottom padding",
            afterPad.Y > second.Bottom + 10f, $"afterPad={afterPad.Y} secondBottom={second.Bottom}");

        var rowCtx = new UiContext { Glyphs = FakeGlyphs.Create() };
        rowCtx.BeginFrame(0, 400, 300);
        var rui = new Ui(rowCtx);
        Rect rowSibling = default;
        using (rui.Row(new Rect(0, 0, 400, 40), gap: 0f))
        {
            using (rui.Row(gap: 4f))
            {
                rowCtx.Allocate(30, 20);
                rowCtx.Allocate(20, 20);
            }
            rowSibling = rowCtx.Allocate(10, 10);
        }
        Check("R2 row advances sum of children plus inner gaps",
            MathF.Abs(rowSibling.X - 54f) < 0.01f, rowSibling.X.ToString());

        // R3 + R31
        var tctx = new UiContext { Glyphs = TestGlyphs() };
        tctx.BeginFrame(0, 400, 300);
        var tui = new Ui(tctx);
        tctx.TextSel.Begin(0, 0);
        tctx.TextSel.Extend(0, 5);
        int v0 = tui.VertexCount;
        tui.Text("HelloWorld", new Rect(0, 0, 200, 20));
        int v1 = tui.VertexCount;
        tui.Text("Second", new Rect(0, 30, 200, 20));
        int v2 = tui.VertexCount;
        Check("R3 selection highlights run 0 vertices", v1 - v0 == 60, (v1 - v0).ToString());
        Check("R3 selection does not spill to next run", v2 - v1 == 24, (v2 - v1).ToString());
        var hitCtx = new UiContext { Glyphs = TestGlyphs() };
        hitCtx.BeginFrame(0, 400, 300);
        var hitUi = new Ui(hitCtx);
        hitUi.Text("HelloWorld", new Rect(0, 0, 200, 20));
        bool hit = hitCtx.TextRuns.HitTest(44f, 5f, out int hitRun, out int hitChar);
        Check("R3 hit test returns run and character offset", hit && hitRun == 0 && hitChar == 5,
            $"hit={hit} run={hitRun} ch={hitChar}");
        hitUi.Text("ab\ncd", new Rect(0, 30, 200, 40));
        bool lineHit = hitCtx.TextRuns.HitTest(0f, 50f, out int lineRun, out int lineChar);
        Check("R3 wrapped hit test reports second line offset", lineHit && lineRun == 1 && lineChar == 3,
            $"run={lineRun} ch={lineChar}");

        var mctx = new UiContext { Glyphs = TestGlyphs() };
        mctx.Glyphs!.Set('中', new Glyph { Advance = 14f, Missing = true });
        mctx.BeginFrame(0, 400, 200);
        var mui = new Ui(mctx);
        mui.Text("中", new Rect(0, 0, 100, 30), new TextStyle { Color = new Color(255, 255, 255, 100) });
        float actualAlpha = mui.VertexCount > 0 ? mui.Vertices[0].A : -1f;
        float expectedAlpha = new Color(255, 255, 255, 100).MultiplyAlpha(0.6f).A / 255f;
        Check("R31 missing box alpha scales with text alpha",
            MathF.Abs(actualAlpha - expectedAlpha) < 0.01f, $"actual={actualAlpha} expected={expectedAlpha}");
    }

    private static void BugRenderChecks()
    {
        Console.WriteLine("[Bugs/render]");

        // R4
        var backend = new CountingBackend();
        using (var renderer = new GeometryRenderer(backend, 256))
        {
            var ctx = new UiContext { WhiteU = renderer.WhiteU, WhiteV = renderer.WhiteV };
            var corners = new[]
            {
                new Rect(0, 0, 15, 15), new Rect(85, 0, 15, 15),
                new Rect(0, 85, 15, 15), new Rect(85, 85, 15, 15),
            };
            bool allClipped = true;
            string detail = "";
            for (int i = 0; i < corners.Length; i++)
            {
                ctx.BeginFrame(i * 0.016, 200, 200);
                var ui = new Ui(ctx);
                using (ui.ClipRounded(new Rect(0, 0, 100, 100), 20f))
                    ui.Fill(corners[i], Color.White);
                backend.Calls.Clear();
                renderer.Submit(ui);
                int verts = backend.Calls.Count > 0 ? backend.Calls[0] : 0;
                if (verts <= 4) { allClipped = false; detail = $"corner{i}={verts}"; }
            }
            Check("R4 rounded clip tessellates all four corner arcs", allClipped, detail);
        }

        // R5
        var b5 = new FakeBackend();
        using (var atlas = new Atlas(b5, 64))
        {
            atlas.ReserveStyle(8);
            atlas.ReserveImages(8);
            bool alloc = atlas.TryAllocate(64, 8, out _);
            atlas.MarkGlyphEpoch();
            atlas.TryAllocateGlyph(8, 8, out _);
            bool crashed = false;
            try { atlas.RewindGlyphs(); }
            catch { crashed = true; }
            Check("R5 rewind glyphs clamps full row pin", alloc && !crashed);
        }

        // R6
        var b6 = new FakeBackend();
        using (var renderer = new GeometryRenderer(b6, 256))
        {
            var style = renderer.StyleAtlas;
            var g1 = style.Glow();
            var pixels = renderer.Atlas.Pixels;
            int off1 = ((g1.Y + g1.H / 2) * renderer.Atlas.Size + g1.X + g1.W / 2) * 4;
            bool before = pixels[off1] > 200;
            renderer.DpiScale = 2f;
            var g2 = style.Glow();
            var pixels2 = renderer.Atlas.Pixels;
            int off2 = ((g2.Y + g2.H / 2) * renderer.Atlas.Size + g2.X + g2.W / 2) * 4;
            bool after = pixels2[off2] > 200;
            Check("R6 style atlas rebuilds glow after dpi change", before && after, $"{off1}/{off2}");
        }

        // R7
        var b7 = new CountingBackend();
        using (var atlas = new Atlas(b7, 512))
        {
            atlas.ReserveStyle(32);
            atlas.ReserveImages(32);
            atlas.ReserveIcons(256);
            var blur = new BackdropBlur(atlas, b7);
            var r0 = new Rect(0, 0, 40, 40);
            var r1 = new Rect(50, 0, 40, 40);
            var r2 = new Rect(100, 0, 40, 40);
            var r3 = new Rect(150, 0, 40, 40);
            var r4 = new Rect(200, 0, 40, 40);
            blur.Request(r0); blur.Request(r1); blur.Request(r2); blur.Request(r3);
            blur.Capture(400, 300, 1f);
            blur.Request(r4);
            blur.Capture(400, 300, 1f);
            Check("R7 backdrop eviction keeps surviving slots",
                !blur.TryGet(r0, out _, out _) && blur.TryGet(r1, out _, out _)
                && blur.TryGet(r2, out _, out _) && blur.TryGet(r3, out _, out _)
                && blur.TryGet(r4, out _, out _));
        }

        // R8
        var b8 = new FakeBackend();
        using (var atlas = new Atlas(b8, 128))
        {
            atlas.ReserveImages(64);
            var images = new ImageAtlas(atlas);
            byte[] rgba = new byte[16 * 16 * 4];
            Array.Fill(rgba, (byte)255);
            var png = PngImage.FromRgba(16, 16, rgba);
            byte before = png.Pixel(0, 0).A;
            var loaded = images.LoadRounded("cover", png, 6f);
            byte after = png.Pixel(0, 0).A;
            Check("R8 rounded load keeps caller image untouched", loaded is not null && before == 255 && after == 255,
                $"before={before} after={after}");
        }

        // R9
        string dir9 = Path.Combine(Path.GetTempPath(), "spica-bug9-" + Environment.ProcessId);
        Directory.CreateDirectory(dir9);
        try
        {
            string p9 = Path.Combine(dir9, "s.png");
            WritePng(p9, 4, 4, SolidRgba(4, 4, 100, 150, 200));
            var b9 = new FakeBackend();
            using var atlas = new Atlas(b9, 64);
            atlas.ReserveImages(32);
            using var store = new ImageStore(atlas, budgetBytes: 128, synchronousDecode: true);
            var h1 = store.Request("a", p9, 4, 4);
            var h2 = store.Request("b", p9, 4, 4);
            store.BeginFrame(1);
            store.TryGet(h1, out _);
            store.TryGet(h2, out _);
            store.Pin(h1);
            store.Pin(h2);
            var h4 = store.Request("d", p9, 4, 4);
            store.BeginFrame(2);
            var atPressure = store.State(h4);
            store.Unpin(h1); store.Unpin(h2);
            store.Release(h1); store.Release(h2);
            store.TryGet(h4, out _);
            store.BeginFrame(3);
            var afterFree = store.State(h4);
            Check("R9 transient budget pressure parks image for retry",
                atPressure == ImageState.Evicted && afterFree == ImageState.Ready,
                $"pressure={atPressure} after={afterFree}");
        }
        finally { try { Directory.Delete(dir9, true); } catch { } }

        // R30
        string dir30 = Path.Combine(Path.GetTempPath(), "spica-bug30-" + Environment.ProcessId);
        Directory.CreateDirectory(dir30);
        try
        {
            byte[] badJpg =
            [
                0xFF, 0xD8,
                0xFF, 0xDB, 0x00, 0x43, 0x00,
                1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,
                1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,
                0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0xFF,
                0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00,
                0xFF, 0xD9
            ];
            string jpgPath = Path.Combine(dir30, "bad_tq.jpg");
            File.WriteAllBytes(jpgPath, badJpg);
            var spec = new DecodeSpec(16, 16, ImageFit.Contain, 0f, 0f);
            var token = new DecodeToken();
            string jpgError = "";
            try { JpegDecoder.TryDecode(jpgPath, in spec, token, out _); }
            catch (Exception ex) { jpgError = ex.GetType().Name; }
            Check("R30 jpeg rejects out-of-range quant table id", jpgError == nameof(InvalidDataException), jpgError);

            byte[] rawRow = [0, 255, 0, 0, 255];
            byte[] zlib;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true)) z.Write(rawRow);
                zlib = ms.ToArray();
            }
            using var pngMs = new MemoryStream();
            pngMs.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
            Span<byte> ihdr = stackalloc byte[13];
            ihdr[3] = 1; ihdr[7] = 1; ihdr[8] = 8; ihdr[9] = 6;
            WritePngChunk(pngMs, "IHDR", ihdr);
            WriteBE32(pngMs, 0x7FFFFFFCu);
            pngMs.Write(Encoding.ASCII.GetBytes("tEXt"));
            WritePngChunk(pngMs, "IDAT", zlib);
            WritePngChunk(pngMs, "IEND", ReadOnlySpan<byte>.Empty);
            string pngPath = Path.Combine(dir30, "overflow_skip.png");
            File.WriteAllBytes(pngPath, pngMs.ToArray());
            bool pngDecoded = false;
            try { pngDecoded = PngDecoder.TryDecode(pngPath, in spec, token, out _); }
            catch (InvalidDataException) { }
            Check("R30 png rejects overflowing chunk skip", !pngDecoded);
        }
        finally { try { Directory.Delete(dir30, true); } catch { } }

        // R33
        var b33 = new CountingBackend();
        using (var atlas = new Atlas(b33, 64))
        {
            atlas.ReserveImages(32);
            long capacity = atlas.ImageRegionCapacityBytes;
            int block = atlas.AllocateImageBlock(8, 8, true, out _);
            long used = atlas.ImageRegionUsedBytes;
            if (block >= 0) atlas.FreeImageBlock(block);
            Check("R33 image region used bytes count pixel bytes",
                capacity == 64 * 32 * 4 && used == 9 * 9 * 4 && atlas.ImageRegionUsedBytes == 0,
                $"capacity={capacity} used={used} after={atlas.ImageRegionUsedBytes}");
        }
    }

    private static void BugWidgetChecks()
    {
        Console.WriteLine("[Bugs/widgets-1]");

        // R10
        var ctx10 = new UiContext { Glyphs = FakeGlyphs.Create() };
        ctx10.BeginFrame(0, 400, 300);
        var ui10 = new Ui(ctx10);
        Exception? scrollError = null;
        try
        {
            using (ui10.ScrollView("sv", new Rect(0, 0, 0f, 100f), static (ref Ui u) => { })) { }
        }
        catch (Exception ex) { scrollError = ex; }
        Check("R10 empty scroll viewport disposes safely", scrollError is null, scrollError?.GetType().Name);

        // R11
        string[] opts = ["Zero", "One", "Two"];
        var ctx11 = new UiContext { Glyphs = FakeGlyphs.Create() };
        bool ddOpen = true;
        int ddSel = 1;
        void DrawDD(double t, float mx, float my, bool press, bool release)
        {
            ctx11.BeginFrame(t, 400, 400);
            ctx11.Input.MouseX = mx; ctx11.Input.MouseY = my;
            ctx11.Input.LeftPressed = press; ctx11.Input.LeftDown = press; ctx11.Input.LeftReleased = release;
            var u = new Ui(ctx11);
            using (u.Column(new Rect(0, 0, 400, 400), 0f))
                ddSel = u.Dropdown("dd", opts, ddSel, ref ddOpen, 160f);
            u.EndFrame();
        }
        float ddItemH = ctx11.Theme.Metrics.ControlHeight * 0.9f;
        float ddPad = ctx11.Theme.Metrics.Padding;
        float ddY0 = ctx11.Theme.Metrics.ControlHeight + 4f + ddPad * 0.5f + ddItemH * 0.5f;
        DrawDD(0, 20, ddY0, false, false);
        DrawDD(0.02, 20, ddY0, true, false);
        DrawDD(0.04, 20, ddY0, false, true);
        int ddZero = ddSel;
        ddOpen = true; ddSel = 1;
        float ddY2 = ddY0 + ddItemH * 2;
        DrawDD(0.06, 20, ddY2, false, false);
        DrawDD(0.08, 20, ddY2, true, false);
        DrawDD(0.10, 20, ddY2, false, true);
        int ddTwo = ddSel;
        Check("R11 dropdown item 0 and 2 are clickable", ddZero == 0 && ddTwo == 2, $"{ddZero}/{ddTwo}");

        var ctx11b = new UiContext { Glyphs = FakeGlyphs.Create() };
        string cbVal = "One";
        int cbId = WidgetId.Hash("cb0");
        ctx11b.ComboOpenId = cbId;
        void DrawCB(double t, float mx, float my, bool press, bool release)
        {
            ctx11b.BeginFrame(t, 400, 400);
            ctx11b.Input.MouseX = mx; ctx11b.Input.MouseY = my;
            ctx11b.Input.LeftPressed = press; ctx11b.Input.LeftDown = press; ctx11b.Input.LeftReleased = release;
            var u = new Ui(ctx11b);
            using (u.Column(new Rect(0, 0, 400, 400), 0f))
                u.ComboBox("cb0", ref cbVal, opts, 160f);
            u.EndFrame();
        }
        float cbItemH = ctx11b.Theme.Metrics.ControlHeight * 0.9f;
        float cbPad = ctx11b.Theme.Metrics.Padding;
        float cbY0 = ctx11b.Theme.Metrics.ControlHeight + 2f + cbPad * 0.5f + cbItemH * 0.5f;
        DrawCB(0, 20, cbY0, false, false);
        DrawCB(0.02, 20, cbY0, true, false);
        DrawCB(0.04, 20, cbY0, false, true);
        string cbZero = cbVal;
        ctx11b.ComboOpenId = cbId;
        float cbY2 = cbY0 + cbItemH * 2;
        DrawCB(0.06, 20, cbY2, false, false);
        DrawCB(0.08, 20, cbY2, true, false);
        DrawCB(0.10, 20, cbY2, false, true);
        string cbTwo = cbVal;
        Check("R11 combobox item 0 and 2 are clickable", cbZero == "Zero" && cbTwo == "Two", $"{cbZero}/{cbTwo}");

        var ctx11c = new UiContext { Glyphs = FakeGlyphs.Create() };
        int lbSel = 1;
        void DrawLB(double t, float mx, float my, bool press, bool release)
        {
            ctx11c.BeginFrame(t, 400, 400);
            ctx11c.Input.MouseX = mx; ctx11c.Input.MouseY = my;
            ctx11c.Input.LeftPressed = press; ctx11c.Input.LeftDown = press; ctx11c.Input.LeftReleased = release;
            var u = new Ui(ctx11c);
            using (u.Column(new Rect(0, 0, 400, 400), 0f))
                lbSel = u.ListBox("lb", opts, lbSel, 150f);
            u.EndFrame();
        }
        float lbItemH = ctx11c.Theme.Metrics.ControlHeight * 0.85f;
        DrawLB(0, 20, 2 + lbItemH * 0.5f, false, false);
        DrawLB(0.02, 20, 2 + lbItemH * 0.5f, true, false);
        DrawLB(0.04, 20, 2 + lbItemH * 0.5f, false, true);
        int lbZero = lbSel;
        DrawLB(0.06, 20, 2 + lbItemH * 2.5f, false, false);
        DrawLB(0.08, 20, 2 + lbItemH * 2.5f, true, false);
        DrawLB(0.10, 20, 2 + lbItemH * 2.5f, false, true);
        int lbTwo = lbSel;
        Check("R11 listbox item 0 and 2 are clickable", lbZero == 0 && lbTwo == 2, $"{lbZero}/{lbTwo}");

        // R12
        bool RunModal(bool clickOk)
        {
            var c = new UiContext { Glyphs = FakeGlyphs.Create(), AnimationsEnabled = false };
            bool open = true;
            bool confirmed = false;
            var mm = c.Theme.Metrics;
            float lineH = c.LineHeight();
            float w = MathF.Min(420f, 800f - 80f);
            float h = lineH * 3f + mm.Padding * 4f + mm.ControlHeight;
            float px = (800f - w) * 0.5f, py = (600f - h) * 0.45f;
            float btnY = py + h - mm.Padding - mm.ControlHeight;
            float btnW = 96f;
            float cancelX = px + w - mm.Padding - btnW;
            float okX = cancelX - btnW - mm.Spacing;
            float mx = clickOk ? okX + btnW * 0.5f : 5f;
            float my = clickOk ? btnY + mm.ControlHeight * 0.5f : 5f;
            void Step(double t, bool press, bool release)
            {
                c.BeginFrame(t, 800, 600);
                c.Input.MouseX = mx; c.Input.MouseY = my;
                c.Input.LeftPressed = press; c.Input.LeftDown = press; c.Input.LeftReleased = release;
                var u = new Ui(c);
                bool got = u.Modal("m", "标题", "内容", "确定", "取消", ref open);
                if (got) confirmed = true;
                u.EndFrame();
            }
            Step(0, false, false);
            Step(0.02, true, false);
            Step(0.04, false, true);
            Check($"R12 modal {(clickOk ? "confirm" : "backdrop")} closes", !open && confirmed == clickOk,
                $"open={open} confirmed={confirmed}");
            return confirmed;
        }
        RunModal(true);
        RunModal(false);

        // R13
        var ctx13 = new UiContext { Glyphs = FakeGlyphs.Create() };
        int clicked13 = 0, activated13 = 0;
        var list13 = new VirtualListView
        {
            Count = 5, RowHeight = 30f,
            OnRowClicked = _ => clicked13++,
            OnRowActivated = _ => activated13++,
        };
        void Step13(double t, bool press, bool release)
        {
            ctx13.BeginFrame(t, 400, 300);
            ctx13.Input.MouseX = 50; ctx13.Input.MouseY = 15;
            ctx13.Input.LeftPressed = press; ctx13.Input.LeftDown = press; ctx13.Input.LeftReleased = release;
            var u = new Ui(ctx13);
            u.VirtualList("vl", list13, new Rect(0, 0, 300, 200));
            u.EndFrame();
        }
        Step13(0.00, true, false); Step13(0.05, false, true);
        Step13(0.10, true, false); Step13(0.15, false, true);
        Check("R13 virtual list double click activates row", clicked13 == 1 && activated13 == 1,
            $"clicked={clicked13} activated={activated13}");

        // R14
        var ctx14 = new UiContext { Glyphs = FakeGlyphs.Create() };
        string taVal = "hello";
        int taId = WidgetId.Hash("ta");
        ctx14.FocusedId = taId;
        ctx14.CaretPos = 5; ctx14.SelectionStart = 5;
        ctx14.BeginFrame(0.02, 400, 300);
        ctx14.Input.EnterPressed = true;
        var ui14 = new Ui(ctx14);
        ui14.TextArea("ta", ref taVal, new Rect(0, 0, 300, 120));
        ui14.EndFrame();
        Check("R14 textarea enter inserts newline", taVal == "hello\n" && ctx14.CaretPos == 6, taVal.Replace("\n", "\\n"));

        // R15
        var ctx15 = new UiContext { Glyphs = FakeGlyphs.Create() };
        int cb15Id = WidgetId.Hash("cb15");
        ctx15.ComboOpenId = cb15Id;
        string cb15Val = "One";
        var m15 = ctx15.Theme.Metrics;
        float btnX = 160f + m15.ControlHeight * 0.5f;
        void DrawCB15(double t, float mx, float my, bool press, bool release)
        {
            ctx15.BeginFrame(t, 400, 400);
            ctx15.Input.MouseX = mx; ctx15.Input.MouseY = my;
            ctx15.Input.LeftPressed = press; ctx15.Input.LeftDown = press; ctx15.Input.LeftReleased = release;
            var u = new Ui(ctx15);
            using (u.Column(new Rect(0, 0, 400, 400), 0f))
                u.ComboBox("cb15", ref cb15Val, opts, 160f);
            u.EndFrame();
        }
        DrawCB15(0, btnX, 16, false, false);
        DrawCB15(0.02, btnX, 16, true, false);
        int openAfterPress = ctx15.ComboOpenId;
        DrawCB15(0.04, btnX, 16, false, true);
        int openAfterRelease = ctx15.ComboOpenId;
        Check("R15 combobox button keeps open on press and closes on release",
            openAfterPress == cb15Id && openAfterRelease == 0, $"press={openAfterPress} release={openAfterRelease}");
        ctx15.ComboOpenId = 0;
        DrawCB15(0.06, btnX, 16, false, false);
        DrawCB15(0.08, btnX, 16, true, false);
        DrawCB15(0.10, btnX, 16, false, true);
        Check("R15 combobox button opens from closed", ctx15.ComboOpenId == cb15Id, ctx15.ComboOpenId.ToString());
        ctx15.BeginFrame(0.12, 400, 400);
        ctx15.Input.MouseX = 1; ctx15.Input.MouseY = 300;
        var ui15 = new Ui(ctx15);
        using (ui15.Column(new Rect(0, 0, 400, 400), 0f))
            ui15.ComboBox("cb15", ref cb15Val, opts, 160f);
        float expectedPopupH = m15.ControlHeight * 0.9f * opts.Length + m15.Padding;
        Check("R15 combobox popup height matches row height",
            ctx15.Overlays.Count > 0 && MathF.Abs(ctx15.Overlays.Items[0].Bounds.H - expectedPopupH) < 0.01f,
            ctx15.Overlays.Count > 0 ? ctx15.Overlays.Items[0].Bounds.H.ToString("F2") : "no overlay");

        // R16
        var ctx16 = new UiContext();
        var ui16 = new Ui(ctx16);
        ReadOnlySpan<float> cols16 = [-1f, -1f];
        bool oobThrew = false;
        Rect c2 = default, c3 = default, cSpan = default;
        try { c2 = ui16.ProductGridCell(new Rect(0, 0, 200, 100), cols16, 2, 2, 0, 10f); } catch { oobThrew = true; }
        try { c3 = ui16.ProductGridCell(new Rect(0, 0, 200, 100), cols16, 2, 3, 0, 10f); } catch { oobThrew = true; }
        try { cSpan = ui16.ProductGridCell(new Rect(0, 0, 200, 100), cols16, 1, 1, 0, 10f, colSpan: 2); } catch { oobThrew = true; }
        Check("R16 product grid rejects out of range column", !oobThrew && c2.IsEmpty && c3.IsEmpty);
        Check("R16 product grid clamp span avoids trailing gap",
            MathF.Abs(cSpan.Right - 200f) < 0.01f, cSpan.ToString());

        // R17
        var ctx17 = new UiContext { Glyphs = FakeGlyphs.Create(), AnimationsEnabled = false };
        string bgText = "abc";
        bool open17 = true;
        int inputId = WidgetId.Hash("bg-input");
        ctx17.FocusedId = inputId;
        ctx17.CaretPos = 3; ctx17.SelectionStart = 3;
        int dlg17 = WidgetId.Hash("dlg17");
        void Draw17(double t, bool backspace)
        {
            ctx17.BeginFrame(t, 600, 400);
            ctx17.Input.BackspacePressed = backspace;
            var u = new Ui(ctx17);
            u.Input("bg-input", ref bgText, 200f);
            u.Dialog(dlg17, ref open17, DialogOptions.New, static (ref Ui u2, in Rect _) => { });
            u.EndFrame();
        }
        Draw17(0.0, false);
        Draw17(0.02, true);
        Check("R17 modal dialog clears background focus", bgText == "abc" && ctx17.FocusedId == 0,
            $"text={bgText} focus={ctx17.FocusedId}");
        open17 = false;
        Draw17(0.04, false);
        Check("R17 closing dialog restores saved focus", ctx17.FocusedId == inputId, ctx17.FocusedId.ToString());

        // R18
        var ctx18 = new UiContext { Glyphs = FakeGlyphs.Create() };
        bool outer18 = true, inner18 = true;
        int outerId = WidgetId.Hash("outer18"), innerId = WidgetId.Hash("inner18");
        void Frame18(double t, bool esc)
        {
            ctx18.BeginFrame(t, 800, 600);
            ctx18.Input.EscapePressed = esc;
            var u = new Ui(ctx18);
            u.Dialog(outerId, ref outer18, DialogOptions.New, (ref Ui u2, in Rect _) =>
            {
                u2.Dialog(innerId, ref inner18, DialogOptions.New, static (ref Ui u3, in Rect __) => { });
            });
            u.EndFrame();
        }
        Frame18(0.0, false);
        Frame18(0.10, false);
        Frame18(0.12, true);
        Check("R18 nested dialog escape closes only inner", outer18 && !inner18, $"outer={outer18} inner={inner18}");

        // R19
        var lvl2 = new[] { new MenuEntry("Leaf", () => { }) };
        var lvl1 = new[] { new MenuEntry("Sub2", submenu: lvl2) };
        var root19 = new[] { new MenuEntry("Sub1", submenu: lvl1) };
        var ctx19a = new UiContext { Glyphs = FakeGlyphs.Create() };
        ctx19a.BeginFrame(0.0, 600, 400);
        ctx19a.OverlayHost.OpenMenu(ctx19a, WidgetId.Hash("m19"), 50, 50);
        ctx19a.Menu.SelectedIndex = 0;
        ctx19a.Input.MouseX = 0; ctx19a.Input.MouseY = 0; ctx19a.Input.EnterPressed = true;
        var ui19a = new Ui(ctx19a);
        ui19a.ContextMenu("m19", root19);
        ui19a.EndFrame();
        Check("R19 menu enter expands submenu without closing same frame", ctx19a.Menu.Open[0] == 0,
            ctx19a.Menu.Open[0].ToString());

        var ctx19b = new UiContext { Glyphs = FakeGlyphs.Create() };
        ctx19b.BeginFrame(0.0, 600, 400);
        ctx19b.OverlayHost.OpenMenu(ctx19b, WidgetId.Hash("m19b"), 50, 50);
        ctx19b.Menu.Open[0] = 0;
        ctx19b.Input.MouseX = 60; ctx19b.Input.MouseY = 60;
        var ui19b = new Ui(ctx19b);
        ui19b.ContextMenu("m19b", root19);
        ui19b.EndFrame();
        Rect b0 = ctx19b.Menu.Bounds[0];
        ctx19b.BeginFrame(0.1, 600, 400);
        ctx19b.Menu.Open[0] = 0;
        ctx19b.Menu.Open[1] = 0;
        ctx19b.Input.MouseX = b0.CenterX; ctx19b.Input.MouseY = b0.CenterY;
        ui19b = new Ui(ctx19b);
        ui19b.ContextMenu("m19b", root19);
        ui19b.EndFrame();
        Rect b1 = ctx19b.Menu.Bounds[1];
        ctx19b.BeginFrame(0.2, 600, 400);
        ctx19b.Input.MouseX = b1.CenterX; ctx19b.Input.MouseY = b1.CenterY;
        ui19b = new Ui(ctx19b);
        ui19b.ContextMenu("m19b", root19);
        ui19b.EndFrame();
        Check("R19 pointer into nested submenu keeps menu tree open", ctx19b.Menu.Open[0] == 0,
            ctx19b.Menu.Open[0].ToString());

        // R20
        var ctx20 = new UiContext { Glyphs = FakeGlyphs.Create() };
        string val20 = "abcdefghij";
        int inId20 = WidgetId.Hash("in20");
        ctx20.FocusedId = inId20;
        ctx20.CaretPos = 0; ctx20.SelectionStart = 0;
        ctx20.BeginFrame(0.0, 400, 200);
        var ui20 = new Ui(ctx20);
        ui20.Input("in20", ref val20, 200f);
        int cursor1 = ctx20.Input.TextInputCursor;
        ctx20.BeginFrame(0.02, 400, 200);
        ctx20.Input.EndPressed = true;
        ui20 = new Ui(ctx20);
        ui20.Input("in20", ref val20, 200f);
        Check("R20 input updates IME cursor in same frame",
            ctx20.CaretPos == 10 && ctx20.Input.TextInputCursor == 10 && cursor1 == 0,
            $"caret={ctx20.CaretPos} cursor={ctx20.Input.TextInputCursor} before={cursor1}");

        // R21
        var ctx21 = new UiContext { Glyphs = TestGlyphs(includeEmoji: true) };
        string pw = "😀";
        int pwId = WidgetId.Hash("pw21");
        ctx21.FocusedId = pwId;
        ctx21.BeginFrame(0.0, 400, 200);
        ctx21.Input.MouseX = 20f; ctx21.Input.MouseY = 16f;
        ctx21.Input.LeftPressed = true; ctx21.Input.LeftDown = true;
        var ui21 = new Ui(ctx21);
        ui21.Input("pw21", ref pw, new Rect(0, 0, 200, 32), password: true);
        int pwCaret = ctx21.CaretPos;
        ctx21.BeginFrame(0.02, 400, 200);
        ctx21.Input.BackspacePressed = true;
        ui21 = new Ui(ctx21);
        ui21.Input("pw21", ref pw, new Rect(0, 0, 200, 32), password: true);
        bool loneSurrogate = pw.Length == 1 && (char.IsHighSurrogate(pw[0]) || char.IsLowSurrogate(pw[0]));
        Check("R21 password click does not split surrogate pair",
            pwCaret != 1 && !loneSurrogate && pw.Length == 0, $"caret={pwCaret} valueLen={pw.Length}");

        // R22
        var ctx22 = new UiContext { Glyphs = FakeGlyphs.Create() };
        var opts22 = new ChoiceStripOptions { MaxVisible = 3, ItemWidth = 60f };
        int selected22 = 1;
        ctx22.BeginFrame(0.0, 400, 200);
        var ui22 = new Ui(ctx22);
        Rect slot0 = default;
        ui22.ChoiceStrip(new Rect(0, 0, 300, 40), 3, ref selected22, opts22,
            (ref Ui _, in ChoiceSlot slot) => { if (slot.Index == 0) slot0 = slot.Rect; });
        ctx22.BeginFrame(0.02, 400, 200);
        ctx22.Input.MouseX = slot0.CenterX; ctx22.Input.MouseY = slot0.CenterY;
        ctx22.Input.LeftReleased = true;
        bool slot0Focused = false;
        var res22 = ui22.ChoiceStrip(new Rect(0, 0, 300, 40), 3, ref selected22, opts22,
            (ref Ui _, in ChoiceSlot slot) => { if (slot.Index == 0) slot0Focused = slot.State.Focused; });
        Check("R22 choice strip default id base has no ghost focus or release click",
            !slot0Focused && !res22.Changed && res22.Selected == 1 && ctx22.FocusedId == 0,
            $"focus={slot0Focused} changed={res22.Changed} sel={res22.Selected}");
    }

    private static void BugWidgetChecks2()
    {
        Console.WriteLine("[Bugs/widgets-2]");

        // R23
        var ctx23 = new UiContext { Glyphs = FakeGlyphs.Create() };
        int ordAfterNested = -1;
        void Draw23(double t)
        {
            ctx23.BeginFrame(t, 400, 300);
            var u = new Ui(ctx23);
            using (u.Column(new Rect(0, 0, 400, 300), 0f))
            {
                using (u.Box("outer23", 1, SizeSpec.Fill(), SizeSpec.Fit(), (ref Ui u2) =>
                {
                    using (u2.Box("inner23", 1, SizeSpec.Fixed(100), SizeSpec.Fixed(20),
                        static (ref Ui u3) => u3.Slot(SizeSpec.Fixed(100), SizeSpec.Fixed(20)))) { }
                })) { }
                ordAfterNested = ctx23.LayoutChildOrdinal;
                using (u.Box("sibling23", 1, SizeSpec.Fixed(100), SizeSpec.Fixed(20),
                    static (ref Ui u2) => u2.Slot(SizeSpec.Fixed(100), SizeSpec.Fixed(20)))) { }
            }
        }
        Draw23(0.0);
        int ordMiss = ordAfterNested;
        Draw23(0.016);
        int ordHit = ordAfterNested;
        Check("R23 nested layout box measure keeps sibling ordinal stable",
            ordMiss == ordHit && ctx23.Layout.Misses == 0, $"miss={ordMiss} hit={ordHit} misses={ctx23.Layout.Misses}");

        // R24
        var ctx24 = new UiContext { Glyphs = FakeGlyphs.Create() };
        var chrome24 = new RecordingChrome { SystemButtons = new Rect(14f, 10f, 54f, 16f) };
        ctx24.Chrome = chrome24;
        chrome24.Apply(WindowChromeOptions.Overlay);
        ctx24.BeginFrame(0, 800, 600);
        var ui24 = new Ui(ctx24);
        Rect caption24, left24;
        using (var bar = ui24.TitleBar(new Rect(0, 0, 800, 36)))
        {
            caption24 = bar.CaptionBounds;
            left24 = bar.LeftButton(0);
        }
        Check("R24 title bar reserves full left system button region",
            caption24.X >= 68f && left24.X >= 68f, $"caption={caption24} left={left24}");

        // R25
        var ctx25 = new UiContext { Glyphs = FakeGlyphs.Create() };
        Rect row0 = default;
        var view25 = new TableView
        {
            Columns = [TableColumn.Fixed("Name", 200f)],
            RowCount = 3, RowHeight = 30f, HeaderHeight = 28f, StickyHeader = false,
            RowRenderer = (ref Ui _, TableView _, in TableRowInfo info) => { if (info.Index == 0) row0 = info.Row; },
        };
        ctx25.BeginFrame(0, 400, 300);
        var ui25 = new Ui(ctx25);
        ui25.Table(view25, new Rect(0, 0, 300, 200));
        Check("R25 non-sticky header advances first row", MathF.Abs(row0.Y - 28f) < 0.01f, row0.Y.ToString());

        // R26
        var ctx26 = new UiContext { Glyphs = FakeGlyphs.Create() };
        string[] listA = ["A0", "A1", "A2"];
        string[] listB = ["B0", "B1", "B2"];
        void Step26(double t, float mx, float my, bool press, bool down, bool release)
        {
            ctx26.BeginFrame(t, 600, 400);
            ctx26.Input.MouseX = mx; ctx26.Input.MouseY = my;
            ctx26.Input.LeftPressed = press; ctx26.Input.LeftDown = down; ctx26.Input.LeftReleased = release;
            var u = new Ui(ctx26);
            using (u.Column(new Rect(250, 0, 200, 200), 0f))
                u.ReorderList("listB", ref listB, 0, 120f);
            using (u.Column(new Rect(0, 0, 200, 200), 0f))
                u.ReorderList("listA", ref listA, 0, 120f);
            u.EndFrame();
        }
        Step26(0.00, 50, 15, true, true, false);
        Step26(0.02, 50, 75, false, true, false);
        Step26(0.04, 50, 75, false, false, true);
        Check("R26 reorder list only mutates owning instance",
            listA[0] == "A2" && listB[0] == "B0" && listB[2] == "B2",
            $"A=[{string.Join(',', listA)}] B=[{string.Join(',', listB)}]");

        // R27
        var ctx27 = new UiContext { Glyphs = FakeGlyphs.Create(), IdCollisionChecks = true };
        ctx27.BeginFrame(0, 400, 200);
        var ui27 = new Ui(ctx27);
        using (ui27.Column(new Rect(0, 0, 400, 200), 4f))
        {
            using (ui27.IdScope("row-0")) ui27.Button("play", "Play");
            using (ui27.IdScope("row-1")) ui27.Button("play", "Play");
        }
        Check("R27 id scope applies to standard string id widgets", ctx27.TotalDuplicateIds == 0,
            ctx27.TotalDuplicateIds.ToString());

        // R28
        var early = new TimelinePlayer(Timeline.CompileActions("shot:/tmp/early.bmp"), relative: true);
        var earlyExit = early.Exit(0);
        var noShot = new TimelinePlayer(Timeline.CompileActions("wait:1"), relative: true);
        noShot.Begin(0);
        var snap = new InputSnapshot();
        for (int f = 0; f < 50; f++)
        {
            noShot.Time(f, f / 60.0);
            noShot.Read(snap, f);
            noShot.Exit(f);
        }
        Check("R28 timeline waits for begin and finishes relative scripts",
            earlyExit == TimelineEnd.Continue && noShot.Finished,
            $"early={earlyExit} finished={noShot.Finished}");
    }

    [DllImport("/System/Library/Frameworks/CoreText.framework/CoreText")]
    private static extern nint CTFontCopyPostScriptName(nint font);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern unsafe bool CFStringGetCString(nint str, byte* buffer, long bufferSize, uint encoding);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint value);

    private static unsafe string LoadPostScriptName(nint font)
    {
        nint name = CTFontCopyPostScriptName(font);
        byte* buf = stackalloc byte[256];
        CFStringGetCString(name, buf, 256, 0x08000100);
        string result = Marshal.PtrToStringUTF8((nint)buf) ?? "";
        CFRelease(name);
        return result;
    }

    private static void BugPlatformChecks()
    {
        Console.WriteLine("[Bugs/platform-fonts]");

        // R29
        if (OperatingSystem.IsMacOS())
        {
            var asm = Assembly.Load("Spica.Platform.Fonts");
            var macType = asm.GetType("Spica.Platform.Fonts.MacFontPlatform")!;
            var mac = Activator.CreateInstance(macType)!;
            var roots = (string[])macType.GetMethod("SearchRoots")!.Invoke(mac, null)!;
            var zh = (string[])macType.GetMethod("LanguageCandidates")!.Invoke(mac, ["zh-CN"])!;
            Check("R29 mac font roots use system paths",
                roots.Length > 0 && roots[0] == "/System/Library/Fonts", roots.Length > 0 ? roots[0] : "empty");
            Check("R29 zh candidate first path exists", zh.Length > 0 && File.Exists(zh[0]),
                zh.Length > 0 ? zh[0] : "empty");

            string arial = "/System/Library/Fonts/Supplemental/Arial.ttf";
            if (File.Exists(arial))
            {
                var ft = asm.GetType("Spica.Platform.Fonts.FontRasterizers")!;
                var create = ft.GetMethod("Create", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
                var rtor = asm.GetType("Spica.Platform.Fonts.IFontRasterizer")!;
                using var ct = (IDisposable)create.Invoke(null, [arial, 14f])!;
                var hasM = rtor.GetMethod("HasGlyph")!;
                object?[] hg = [(int)'I', 0];
                bool has = (bool)hasM.Invoke(ct, hg)!;
                int glyph = (int)hg[1]!;
                var raster = rtor.GetMethod("Rasterize")!;
                (byte[] Pixels, float Bx, float By, int H) Raster(int ph)
                {
                    object?[] a = [glyph, null, 0, 0, 0f, 0f, ph];
                    raster.Invoke(ct, a);
                    int w = (int)a[2]!, h = (int)a[3]!;
                    var copy = ((byte[])a[1]!).AsSpan(0, w * h).ToArray();
                    return (copy, (float)a[4]!, (float)a[5]!, h);
                }
                var r0 = Raster(0);
                var r1 = Raster(1);
                var r2 = Raster(2);
                Check("R29 coretext phases rasterize distinct subpixel bitmaps",
                    has && !r0.Pixels.AsSpan().SequenceEqual(r1.Pixels));
                Check("R29 coretext phase bearing sign is reversed",
                    r2.Bx < r0.Bx - 0.1f, $"p0={r0.Bx:F2} p2={r2.Bx:F2}");
                Check("R29 coretext glyph bottom sits on baseline",
                    MathF.Abs(r0.H - r0.By) < 0.01f, $"h={r0.H} by={r0.By:F2}");

                string heiti = "/System/Library/Fonts/STHeiti Light.ttc";
                if (File.Exists(heiti))
                {
                    var faceType = asm.GetType("Spica.Platform.Fonts.CoreTextBaker")!;
                    using var heitiRaster = (IDisposable)create.Invoke(null, [heiti, 14f])!;
                    var fontField = faceType.GetField("_font", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    nint fontPtr = (nint)fontField.GetValue(heitiRaster)!;
                    string post = LoadPostScriptName(fontPtr);
                    Check("R29 coretext honors ttc face selection", post.Contains("SC"), post);
                }
            }
        }

        // N1
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows())
        {
            string? fontPath = null;
            string[] candidates = OperatingSystem.IsMacOS()
                ? ["/System/Library/Fonts/Helvetica.ttc", "/System/Library/Fonts/Supplemental/Arial.ttf"]
                : [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf")];
            foreach (string candidate in candidates)
                if (File.Exists(candidate)) { fontPath = candidate; break; }
            if (fontPath is not null)
            {
                var backend = new FakeBackend();
                using var atlas = new Atlas(backend, 256);
                var baker = new FontBaker(atlas, fontPath, 16f);
                var table = baker.Table;
                bool hadResolver = table.MetricResolver is not null;
                baker.Dispose();
                bool resolved = true;
                bool crashed = false;
                try { resolved = table.ResolveOwnMetric('A'); }
                catch { crashed = true; }
                Check("N1 font baker dispose clears resolver and does not crash",
                    hadResolver && table.OnDemandBaker is null && table.MetricResolver is null
                    && !crashed && !resolved);
                baker.EnableOnDemand();
                Check("N1 disposed font baker stays inert", table.OnDemandBaker is null);
                baker.Dispose();
            }
        }

        // N2
        if (OperatingSystem.IsMacOS())
        {
            var asm = Assembly.Load("Spica.Platform.Fonts");
            var ft = asm.GetType("Spica.Platform.Fonts.FontRasterizers")!;
            var create = ft.GetMethod("Create", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            var raster = (IDisposable)create.Invoke(null, ["/System/Library/Fonts/Helvetica.ttc", 16f])!;
            var bakerType = asm.GetType("Spica.Platform.Fonts.CoreTextBaker")!;
            var fontField = bakerType.GetField("_font", BindingFlags.Instance | BindingFlags.NonPublic)!;
            nint before = (nint)fontField.GetValue(raster)!;
            raster.Dispose();
            nint after = (nint)fontField.GetValue(raster)!;
            bool secondOk = true;
            try { raster.Dispose(); }
            catch { secondOk = false; }
            Check("N2 coretext double dispose is idempotent", before != 0 && after == 0 && secondOk,
                $"before={before} after={after} second={secondOk}");
        }

        // R32
        var weights = new Dictionary<int, long>();
        var chars = new SortedSet<int>();
        const string sample = "第一行甲乙丙\n第二行丁戊己庚\n第三行辛壬癸";
        GlyphTextScanner.ScanText(weights, chars, sample);
        long total = 0;
        foreach (long w in weights.Values) total += w;
        Check("R32 glyph scanner scans all lines", chars.Count == 15 && total == 19
            && chars.Contains('丁') && chars.Contains('辛'),
            $"unique={chars.Count} total={total}");
    }
}
