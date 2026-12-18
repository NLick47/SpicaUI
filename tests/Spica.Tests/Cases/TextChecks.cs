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

// 测试按主题拆文件：Program.cs 只留入口与断言，具体用例在 Cases/ 下。
internal static partial class Program
{
    private static void FontFaceSelectionChecks()
    {
        Console.WriteLine("[Font faces]");

        string[] noto = ["Noto Sans CJK JP", "Noto Sans CJK KR", "Noto Sans CJK SC", "Noto Sans CJK TC", "Noto Sans CJK HK"];
        Check("zh-CN picks the SC face", Spica.Text.TtcFaces.SelectFace(noto, "zh_CN.UTF-8") == 2);
        Check("zh-TW picks the TC face", Spica.Text.TtcFaces.SelectFace(noto, "zh-TW") == 3);
        Check("zh-HK picks the HK face", Spica.Text.TtcFaces.SelectFace(noto, "zh-HK") == 4);
        Check("ja picks the JP face", Spica.Text.TtcFaces.SelectFace(noto, "ja") == 0);
        Check("ko picks the KR face", Spica.Text.TtcFaces.SelectFace(noto, "ko") == 1);
        Check("other languages keep face 0", Spica.Text.TtcFaces.SelectFace(noto, "en_US.UTF-8") == 0);
        Check("single face stays 0", Spica.Text.TtcFaces.SelectFace(["Only"], "zh-CN") == 0);
        Check("unmarked families keep face 0",
            Spica.Text.TtcFaces.SelectFace(["WenQuanYi Micro Hei", "WenQuanYi Micro Hei Mono"], "zh-CN") == 0);
        Check("markers match whole tokens only",
            Spica.Text.TtcFaces.SelectFace(["Noto Sans Kraken", "Noto Sans CJK KR"], "ko") == 1);

        string heiti = "/System/Library/Fonts/STHeiti Light.ttc";
        if (System.IO.File.Exists(heiti))
        {
            string[] families = Spica.Text.TtcFaces.ReadFamilies(heiti);
            Check("ttc families parsed", families.Length > 1 && families[0].Length > 0,
                string.Join(" | ", families));
            int face = Spica.Text.TtcFaces.SelectFace(families, "zh-CN");
            Check("ttc SC face found", face > 0 && families[face].Contains("SC", StringComparison.Ordinal),
                face.ToString());
        }

        Check("single-face font has no collection", Spica.Text.TtcFaces.ReadFamilies("missing.ttf").Length == 0);
    }

    private static void TextHandlerFormatting()
    {
        Console.WriteLine("[TextHandler]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        ReadOnlySpan<char> captured = default;
        Capture(ref ui, $"HP: {42}/{100}", ref captured);
        Check("interpolated text formatted", captured.SequenceEqual("HP: 42/100".AsSpan()), captured.ToString());

        ReadOnlySpan<char> cap2 = default;
        Capture(ref ui, $"F: {1.5f}", ref cap2);
        Check("float formatting", cap2.SequenceEqual("F: 1.5".AsSpan()), cap2.ToString());
    }

    private static void Capture(ref Ui ui, [InterpolatedStringHandlerArgument("ui")] TextHandler h, ref ReadOnlySpan<char> dst)
        => dst = h.Text;

    private static void TextHandlerGrowth()
    {
        Console.WriteLine("[TextHandler/growth]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        string longText = new string('x', 300);
        ReadOnlySpan<char> captured = default;
        Capture(ref ui, $"prefix {longText} suffix", ref captured);
        Check("long interpolation is not truncated",
            captured.SequenceEqual($"prefix {longText} suffix".AsSpan()), $"len={captured.Length}");

        ReadOnlySpan<char> aligned = default;
        Capture(ref ui, $"{7,4}|{-7,-4}|", ref aligned);
        Check("alignment pads", aligned.SequenceEqual("   7|-7  |".AsSpan()), aligned.ToString());

        ReadOnlySpan<char> big = default;
        Capture(ref ui, $"{1234567890123L}", ref big);
        Check("long number fits", big.SequenceEqual("1234567890123".AsSpan()), big.ToString());

        // 格式化结果远超预留空间的值：必须继续扩容写进去，不能悄悄丢。
        ReadOnlySpan<char> wide = default;
        Capture(ref ui, $"[{new LongValue()}]", ref wide);
        Check("long formattable value is not dropped",
            wide.Length == LongValue.Length + 2 && wide[0] == '[' && wide[1] == 'L', $"len={wide.Length}");
    }

    private static void TextFormatChecks()
    {
        Console.WriteLine("[TextFormat]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);

        Check("time m:ss", TextFormat.Time(ctx, 65f).SequenceEqual("1:05".AsSpan()));
        Check("time pads seconds", TextFormat.Time(ctx, 9f).SequenceEqual("0:09".AsSpan()));
        Check("time with hours", TextFormat.Time(ctx, 3725f).SequenceEqual("1:02:05".AsSpan()));
        Check("time clamps", TextFormat.Time(ctx, -5f).SequenceEqual("0:00".AsSpan()));
        Check("number", TextFormat.Number(ctx, 1234567L).SequenceEqual("1234567".AsSpan()));
        Check("number with format", TextFormat.Number(ctx, 1234.5, "0.0").SequenceEqual("1234.5".AsSpan()));
        Check("percent", TextFormat.Percent(ctx, 0.456f).SequenceEqual("46%".AsSpan()));
        Check("percent clamps", TextFormat.Percent(ctx, 1.7f).SequenceEqual("100%".AsSpan()));
        Check("index is 1-based", TextFormat.Index(ctx, 0).SequenceEqual("1".AsSpan()));

        int before = ui.VertexCount;
        ui.TextTime(65f, new Rect(0f, 0f, 100f, 20f));
        Check("TextTime draws", ui.VertexCount > before);
    }

    private static void TextApiZeroAllocation()
    {
        Console.WriteLine("[Zero allocation/text APIs]");
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();

        for (int i = 0; i < 500; i++) TextApiFrame(ctx, i);

        long before = GC.GetAllocatedBytesForCurrentThread();
        const int frames = 5000;
        for (int i = 0; i < frames; i++) TextApiFrame(ctx, i);
        long after = GC.GetAllocatedBytesForCurrentThread();

        long total = after - before;
        Check("interpolated text APIs allocate 0 bytes", total == 0,
            $"{total} bytes ({(double)total / frames:F2} B/frame)");
    }

    private static string _artist = "Artist";

    private static string _album = "Album";

    private static void TextApiFrame(UiContext ctx, int i)
    {
        ctx.BeginFrame(ctx.Now + 1.0 / 120.0, 800f, 600f);
        var ui = new Ui(ctx);
        var rect = new Rect(0f, 0f, 200f, 24f);

        ui.Text($"{_artist} - {i}", rect);
        ui.TextFit($"{_artist} · {_album}", rect);
        ui.TextFit($"{i} 首", 120f);
        ui.MeasureText($"{_artist} {i}");
        ui.Button("b", $"Play {i}");
        ui.Badge($"{i}", ui.Theme.Palette.Accent);
        ui.IconButton("ib", $"{i}");
        ui.MenuItem("mi", $"Item {i}");
        ui.TooltipFor("tt", $"Tip {i}", rect, true);
        ui.TextTime(i, rect);
        ui.TextNumber(i, rect);
        ui.TextPercent(i / 100f, rect);
        ui.TextIndex(i, rect);
        ui.Toast($"Saved {i}");
        ui.EndFrame();
    }

    // 吃文本的公开 API 必须有 TextHandler 重载：否则调用点写 $"..." 会悄悄走 string / span 路径分配。

    private static void HandlerCoverageChecks()
    {
        Console.WriteLine("[Handler coverage]");

        // Modal 有四个文本参数：只给一部分加 handler 重载会让「有的插值有的不插值」的调用点编译不过。
        var exempt = new HashSet<string> { "Modal" };
        var missing = new List<string>();
        var uiRef = typeof(Ui).MakeByRefType();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
        int scanned = 0;

        foreach (var assembly in new[] { typeof(Ui).Assembly, typeof(BasicWidgets).Assembly })
        {
            foreach (var type in assembly.GetTypes())
            {
                var methods = type.GetMethods(flags);
                foreach (var method in methods)
                {
                    var parameters = method.GetParameters();
                    if (parameters.Length == 0 || parameters[0].ParameterType != uiRef) continue;

                    int textIndex = -1;
                    for (int i = 1; i < parameters.Length; i++)
                    {
                        if (parameters[i].ParameterType != typeof(ReadOnlySpan<char>)) continue;
                        textIndex = i;
                        break;
                    }
                    if (textIndex < 0 || exempt.Contains(method.Name)) continue;
                    scanned++;

                    bool covered = false;
                    foreach (var other in methods)
                    {
                        if (other.Name != method.Name) continue;
                        var otherParameters = other.GetParameters();
                        if (otherParameters.Length != parameters.Length) continue;
                        if (otherParameters[textIndex].ParameterType != typeof(TextHandler)) continue;
                        covered = true;
                        break;
                    }
                    if (!covered) missing.Add($"{method.Name}({parameters[textIndex].Name})");
                }
            }
        }

        // 扫描不到方法说明反射没找对地方，这条门禁就成了空检查。
        Check("text APIs found by reflection", scanned >= 15, scanned.ToString());
        Check("every text API has a handler overload", missing.Count == 0, string.Join(", ", missing));
    }

    private static void TextEditingChecks()
    {
        Console.WriteLine("[TextEditing]");
        var ctx = new UiContext();
        ctx.BeginFrame(0, 400, 300);

        string text = "hello world";
        ctx.CaretPos = 5;
        ctx.SelectionStart = 0;
        Check("selection detected", TextEditing.HasSelection(ctx));
        Check("delete selection", TextEditing.DeleteSelection(ctx, text) == " world", TextEditing.DeleteSelection(ctx, text));

        ctx.CaretPos = 0;
        ctx.SelectionStart = 0;
        Check("insert at caret", TextEditing.InsertAtCaret(ctx, "abc", "XY") == "XYabc", TextEditing.InsertAtCaret(ctx, "abc", "XY"));

        TextEditing.SelectWordAt(ctx, "foo bar baz", 5);
        Check("double-click selects word", ctx.SelectionStart == 4 && ctx.CaretPos == 7,
            $"{ctx.SelectionStart}..{ctx.CaretPos}");

        TextEditing.LineCol("a\nbc", 3, out int line, out int col);
        Check("line/col", line == 1 && col == 1, $"line={line} col={col}");

        // 输入法组字期间每帧只有事件那一帧有 preedit，跨帧清掉会闪
        var snapshot = new InputSnapshot();
        snapshot.SetPreedit("asdas".AsSpan(), 5);
        snapshot.BeginFrame(1.0);
        Check("preedit survives a frame", snapshot.Preedit.SequenceEqual("asdas".AsSpan()),
            snapshot.Preedit.ToString());
        snapshot.ClearPreedit();
        Check("preedit cleared when input stops", snapshot.Preedit.IsEmpty);

        // 撤销/重做历史与统一剪贴板
        var history = new TextEditHistory();
        string editValue = "ab";
        history.Record(editValue, 2, 2);
        editValue = "abc";
        history.Record(editValue, 3, 3);
        editValue = "abcd";
        int caret = 4, anchor = 4;
        Check("undo restores previous snapshot", history.Undo(ref editValue, ref caret, ref anchor)
            && editValue == "abc" && caret == 3, $"{editValue}@{caret}");
        Check("undo again restores first snapshot", history.Undo(ref editValue, ref caret, ref anchor)
            && editValue == "ab" && !history.CanUndo);
        Check("redo restores snapshot", history.Redo(ref editValue, ref caret, ref anchor)
            && editValue == "abc" && history.CanRedo);
        history.Record(editValue, caret, anchor);
        Check("new edit clears redo stack", !history.CanRedo);

        var clipboardCtx = new UiContext();
        clipboardCtx.BeginFrame(0, 400, 300);
        var clipboard = new FakeClipboardPlatform();
        clipboardCtx.Platform = clipboard;
        string clipText = "hello world";
        clipboardCtx.CaretPos = 11;
        clipboardCtx.SelectionStart = 6;
        Check("copy selection uses unified clipboard",
            TextEditing.CopySelection(clipboardCtx, clipText) && clipboard.Text == "world");
        Check("cut selection copies and deletes",
            TextEditing.CutSelection(clipboardCtx, ref clipText) && clipText == "hello " && clipboard.Text == "world",
            clipText);
        clipboard.Text = "X\r\nY";
        clipText = "ab";
        clipboardCtx.CaretPos = 1;
        clipboardCtx.SelectionStart = 1;
        string pasted = TextEditing.Paste(clipboardCtx, clipText);
        Check("paste normalizes newlines", pasted == "aX\nYb", pasted);
        clipboardCtx.CaretPos = 1;
        clipboardCtx.SelectionStart = 1;
        string pastedFlat = TextEditing.Paste(clipboardCtx, clipText, singleLine: true);
        Check("single-line paste flattens newlines", pastedFlat == "aX Yb", pastedFlat);

        var cursorSnapshot = new InputSnapshot { TextInputCursor = 7 };
        var cursorCopy = new InputSnapshot();
        cursorCopy.CopyFrom(cursorSnapshot);
        Check("text input cursor copied with snapshot", cursorCopy.TextInputCursor == 7);
    }

    private sealed class FakeClipboardPlatform : IPlatformServices
    {
        public string Text = string.Empty;

        public bool TryGetClipboardText(out string text)
        {
            text = Text;
            return Text.Length > 0;
        }

        public void SetClipboardText(string text) => Text = text;
        public void SetCursor(CursorShape shape) { }
        public ColorScheme ColorScheme => ColorScheme.Unknown;
        public bool ReduceMotion => false;
    }

    private static void FontFallbackChecks()
    {
        // Missing glyph must not block fallback; blank glyph (space) must.
        var missingPrimary = GeometryChecks.Font();
        missingPrimary.Set('文', new Glyph { Advance = 8f, Width = 0, Height = 0, Missing = true });
        var fallbackForMissing = new GlyphTable(0x10000, GeometryChecks.LineHeight, GeometryChecks.Ascent,
            Theme.Default.Metrics.FontSize);
        fallbackForMissing.Set('文', new Glyph
        {
            Advance = 12f, Width = GeometryChecks.GlyphW, Height = GeometryChecks.GlyphH,
            BearingX = GeometryChecks.BearingX, BearingY = GeometryChecks.BearingY,
            Atlas = new AtlasRect(0, 0, GeometryChecks.GlyphW, GeometryChecks.GlyphH, 512, 512),
        });
        missingPrimary.AddFallback(fallbackForMissing);
        Check("missing glyph falls back for measure", MathF.Abs(missingPrimary.Measure("文".AsSpan()) - 12f) <= 0.01f);

        Console.WriteLine("[Font/fallback]");
        var primary = GeometryChecks.Font();
        var fallback = new GlyphTable(0x10000, GeometryChecks.LineHeight, GeometryChecks.Ascent,
            Theme.Default.Metrics.FontSize);
        fallback.Set('文', new Glyph
        {
            Advance = GeometryChecks.Advance * 2f,
            Width = GeometryChecks.GlyphW,
            Height = GeometryChecks.GlyphH,
            BearingX = GeometryChecks.BearingX,
            BearingY = GeometryChecks.BearingY,
            Atlas = new AtlasRect(0, 0, GeometryChecks.GlyphW, GeometryChecks.GlyphH, 512, 512),
        });
        primary.AddFallback(fallback);

        Check("fallback table is attached", primary.FallbackCount == 1);
        Check("fallback advance used by measure",
            MathF.Abs(primary.Measure("文".AsSpan()) - GeometryChecks.Advance * 2f) <= 0.01f,
            primary.Measure("文".AsSpan()).ToString("F2"));

        var ctx = new UiContext();
        ctx.Glyphs = primary;
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        ui.Text("文", new Rect(100f, 50f, 300f, 100f), new TextStyle { Color = Color.White });
        var quads = GeometryChecks.Quads(ui);
        Check("fallback glyph is drawn", quads.Count == 1, quads.Count.ToString());
        Check("draw pen matches fallback advance",
            quads.Count == 1 && MathF.Abs(quads[0].X - (100f + GeometryChecks.BearingX)) <= 0.01f,
            quads.Count == 1 ? quads[0].ToString() : "no quad");

        // 粗体 -> 常规 -> 脚本回退字体：多层回退也要解析到真正持有字形的表
        const char hangul = '\uC0AC';
        var bold = GeometryChecks.Font();
        var normal = GeometryChecks.Font();
        var script = new GlyphTable(0x10000, GeometryChecks.LineHeight, GeometryChecks.Ascent,
            Theme.Default.Metrics.FontSize);
        script.Set(hangul, new Glyph
        {
            Advance = GeometryChecks.Advance * 1.5f,
            Width = GeometryChecks.GlyphW,
            Height = GeometryChecks.GlyphH,
            BearingX = GeometryChecks.BearingX,
            BearingY = GeometryChecks.BearingY,
            Atlas = new AtlasRect(0, 0, GeometryChecks.GlyphW, GeometryChecks.GlyphH, 512, 512),
        });
        normal.AddFallback(script);
        bold.AddFallback(normal);

        Check("nested fallback resolves owner table", ReferenceEquals(bold.ResolveFor(hangul), script));
        Check("nested fallback advance used by measure",
            MathF.Abs(bold.Measure("\uC0AC".AsSpan()) - GeometryChecks.Advance * 1.5f) <= 0.01f,
            bold.Measure("\uC0AC".AsSpan()).ToString("F2"));

        var nestedCtx = new UiContext();
        nestedCtx.Glyphs = bold;
        nestedCtx.BeginFrame(0, 400f, 300f);
        var nestedUi = new Ui(nestedCtx);
        nestedUi.Text("\uC0AC", new Rect(100f, 50f, 300f, 100f), new TextStyle { Color = Color.White });
        var nestedQuads = GeometryChecks.Quads(nestedUi);
        Check("nested fallback glyph is drawn", nestedQuads.Count == 1, nestedQuads.Count.ToString());
    }

    private static void FontMetricsChecks()
    {
        Console.WriteLine("[Font/metrics separated from atlas]");
        float size = Theme.Default.Metrics.FontSize;
        var table = new GlyphTable(0x10000, 16, 12, size);
        table.MetricResolver = (int cp, out float advance) =>
        {
            if (cp == '伤' || cp == '感')
            {
                advance = 12f;
                return true;
            }
            advance = 0f;
            return false;
        };

        Check("metrics resolve before any bitmap exists",
            MathF.Abs(table.Measure("伤感".AsSpan()) - 24f) < 0.01f,
            table.Measure("伤感".AsSpan()).ToString("F2"));

        table.MarkPending('伤');
        Check("pending bitmap keeps measured width",
            MathF.Abs(table.Measure("伤感".AsSpan()) - 24f) < 0.01f,
            table.Measure("伤感".AsSpan()).ToString("F2"));

        table.ClearBitmap('伤');
        Check("bitmap eviction keeps measured width",
            MathF.Abs(table.Measure("伤感".AsSpan()) - 24f) < 0.01f,
            table.Measure("伤感".AsSpan()).ToString("F2"));

        Check("missing glyph keeps placeholder advance",
            MathF.Abs(table.ResolveAdvance('缺') - size * 0.5f) < 0.01f,
            table.ResolveAdvance('缺').ToString("F2"));

        var primary = new GlyphTable(0x10000, 16, 12, size);
        primary.MetricResolver = (int cp, out float advance) =>
        {
            advance = 0f;
            return false;
        };
        var fallback = new GlyphTable(0x10000, 16, 12, size);
        fallback.MetricResolver = (int cp, out float advance) =>
        {
            if (cp == '文')
            {
                advance = 12f;
                return true;
            }
            advance = 0f;
            return false;
        };
        primary.AddFallback(fallback);

        Check("fallback owns metric before bitmap is baked",
            ReferenceEquals(primary.ResolveFor('文'), fallback));
        Check("fallback width available before bitmap",
            MathF.Abs(primary.Measure("文".AsSpan()) - 12f) < 0.01f,
            primary.Measure("文".AsSpan()).ToString("F2"));

        fallback.MarkPending('文');
        Check("pending fallback still owns metric",
            ReferenceEquals(primary.ResolveFor('文'), fallback)
            && MathF.Abs(primary.Measure("文".AsSpan()) - 12f) < 0.01f,
            primary.Measure("文".AsSpan()).ToString("F2"));

        int bakes = 0;
        fallback.OnDemandBaker = cp =>
        {
            if (cp != '文') return false;
            bakes++;
            fallback.Set(cp, new Glyph
            {
                Advance = 12f, Width = 6, Height = 10, BearingX = 1f, BearingY = 10f,
                Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
            });
            return true;
        };
        Check("pending glyph defers rebake until eviction released",
            !fallback.TryGetBaked('文') && bakes == 0, $"bakes={bakes}");
        fallback.ClearBitmap('文');
        Check("released pending glyph rebakes on demand",
            fallback.TryGetBaked('文') && fallback.Get('文').IsBaked && bakes == 1, $"bakes={bakes}");

        var cachedCtx = new UiContext { Glyphs = table };
        cachedCtx.BeginFrame(0, 400f, 300f);
        var cachedUi = new Ui(cachedCtx);
        float before = cachedUi.MeasureText("伤感".AsSpan());
        table.MarkPending('感');
        float pending = cachedUi.MeasureText("伤感".AsSpan());
        table.ClearBitmap('感');
        float evicted = cachedUi.MeasureText("伤感".AsSpan());
        Check("measure cache stays valid across pending/evict",
            MathF.Abs(before - 24f) < 0.01f && MathF.Abs(pending - before) < 0.01f
            && MathF.Abs(evicted - before) < 0.01f, $"{before}/{pending}/{evicted}");

        var drawFont = new GlyphTable(0x10000, 16, 12, size);
        drawFont.Set('A', new Glyph
        {
            Advance = 10f, Width = 6, Height = 10, BearingX = 1f, BearingY = 10f,
            Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
        });
        drawFont.MetricResolver = (int cp, out float advance) =>
        {
            if (cp == 'B')
            {
                advance = 10f;
                return true;
            }
            advance = 0f;
            return false;
        };
        drawFont.ResolveFor('B');
        drawFont.MarkPending('B');
        var drawCtx = new UiContext { Glyphs = drawFont };
        drawCtx.BeginFrame(0, 400f, 300f);
        var drawUi = new Ui(drawCtx);
        drawUi.Text("AB".AsSpan(), new Rect(100f, 50f, 300f, 100f), new TextStyle { Color = Color.White });
        var quads = GeometryChecks.Quads(drawUi);
        Check("pending glyph advances layout without drawing",
            quads.Count == 1 && MathF.Abs(drawUi.MeasureText("AB".AsSpan()) - 20f) < 0.01f,
            $"quads={quads.Count} width={drawUi.MeasureText("AB".AsSpan()):F2}");
    }

    private static void TextLayerChecks()
    {
        Console.WriteLine("[TextLayer]");
        var layer = new TextLayer();
        layer.Add("hello world", new Rect(10, 10, 200, 20), 0, 11, 20f);
        layer.Add("second line", new Rect(10, 40, 200, 20), 0, 11, 20f);

        Check("hit test finds run", layer.HitTest(50, 15, out int r1, out _) && r1 == 0);
        Check("hit test finds second", layer.HitTest(50, 45, out int r2, out _) && r2 == 1);
        Check("miss outside", !layer.HitTest(500, 500, out _, out _));

        var sel = new TextSelectionState();
        sel.Begin(0, 0);
        sel.Extend(0, 5);
        Check("selection includes 0..5", sel.IsSelected(0, 0) && sel.IsSelected(0, 4));
        Check("selection excludes 5+", !sel.IsSelected(0, 5));
        Check("selection excludes other run", !sel.IsSelected(1, 0));

        // 反向拖选（从后往前）也要正确
        var rev = new TextSelectionState();
        rev.Begin(0, 8);
        rev.Extend(0, 2);
        Check("reverse selection normalizes", rev.IsSelected(0, 2) && rev.IsSelected(0, 7) && !rev.IsSelected(0, 8));

        layer.Clear();
        Check("clear resets", layer.Count == 0);
    }

    private static void KerningAndWrap()
    {
        Console.WriteLine("[Kerning/Wrap]");
        // 容量要覆盖 CJK 码位（中 = 0x4E2D = 20013），否则 Set 会静默丢弃。
        var t = new GlyphTable(0x10000, lineHeight: 20, ascent: 16, size: 16f);
        for (int c = 32; c < 127; c++)
            t.Set(c, new Glyph { Advance = 10f, Width = 8, Height = 12, BearingX = 1, BearingY = 12,
                Atlas = new AtlasRect(0, 0, 8, 12, 512, 512) });

        Check("no kern by default", t.GetKern('A', 'V') == 0);
        Check("measure ignores kern when zero", MathF.Abs(t.Measure("AV".AsSpan()) - 20f) < 0.01f);

        t.AddKern('A', 'V', -3);
        Check("kern stored", t.GetKern('A', 'V') == -3);
        Check("kern affects measure", MathF.Abs(t.Measure("AV".AsSpan()) - 17f) < 0.01f, t.Measure("AV".AsSpan()).ToString());
        Check("kern is directional", t.GetKern('V', 'A') == 0);
        Check("kern count", t.KernPairCount == 1);

        // 换行
        var lines = new TextLayout.Line[16];
        int n = TextLayout.Wrap(t, "aaa bbb ccc ddd".AsSpan(), 40f, 1f, 0f, lines);
        Check("wrap splits into lines", n >= 2, n.ToString());
        Check("first line fits width", lines[0].Width <= 40.5f, lines[0].Width.ToString("F1"));

        // 硬换行
        n = TextLayout.Wrap(t, "ab\ncd".AsSpan(), 1000f, 1f, 0f, lines);
        Check("hard newline respected", n == 2, n.ToString());

        // CJK 任意位置可断（需要先给 CJK 码位设 advance，否则宽度为 0 不会触发换行）
        foreach (char cjk in "中文测试内容")
            t.Set(cjk, new Glyph { Advance = 10f, Width = 10, Height = 12, BearingX = 0, BearingY = 12,
                Atlas = new AtlasRect(0, 0, 10, 12, 512, 512) });

        n = TextLayout.Wrap(t, "中文测试内容".AsSpan(), 25f, 1f, 0f, lines);
        Check("cjk wraps", n >= 2, n.ToString());

        // NoWrap：窄矩形里也不自动折行（溢出交给外层 Clip），显式 \n 仍换行
        var ctx = new UiContext();
        ctx.Glyphs = FakeGlyphs.Create();
        ctx.BeginFrame(0, 400f, 300f);
        var ui = new Ui(ctx);
        var narrow = new Rect(0f, 0f, 20f, 60f);
        ui.Text("abcdefghij".AsSpan(), narrow, new TextStyle { Color = Color.White });
        Bounds(ui.Vertices, out float wrapX0, out float wrapX1, out float wrapY0, out float wrapY1);
        Check("narrow rect wraps by default", wrapY1 - wrapY0 > 20f && wrapX1 - wrapX0 < 20f,
            $"{wrapX1 - wrapX0:F1}x{wrapY1 - wrapY0:F1}");

        var ctx2 = new UiContext();
        ctx2.Glyphs = FakeGlyphs.Create();
        ctx2.BeginFrame(0, 400f, 300f);
        var ui2 = new Ui(ctx2);
        ui2.Text("abcdefghij".AsSpan(), narrow, new TextStyle { Color = Color.White, NoWrap = true });
        Bounds(ui2.Vertices, out float nowrapX0, out float nowrapX1, out float nowrapY0, out float nowrapY1);
        Check("NoWrap keeps text on one line",
            nowrapY1 - nowrapY0 <= 20f && nowrapX1 - nowrapX0 > 60f,
            $"{nowrapX1 - nowrapX0:F1}x{nowrapY1 - nowrapY0:F1}");

        var ctx3 = new UiContext();
        ctx3.Glyphs = FakeGlyphs.Create();
        ctx3.BeginFrame(0, 400f, 300f);
        var ui3 = new Ui(ctx3);
        ui3.Text("ab\ncd".AsSpan(), new Rect(0f, 0f, 200f, 60f),
            new TextStyle { Color = Color.White, NoWrap = true });
        Bounds(ui3.Vertices, out _, out _, out float hardY0, out float hardY1);
        Check("NoWrap still honors explicit newlines", hardY1 - hardY0 > 20f, (hardY1 - hardY0).ToString("F1"));
    }

    private static void Bounds(ReadOnlySpan<Vertex> verts, out float x0, out float x1, out float y0, out float y1)
    {
        x0 = y0 = float.MaxValue;
        x1 = y1 = float.MinValue;
        for (int i = 0; i < verts.Length; i++)
        {
            var v = verts[i];
            if (v.X < x0) x0 = v.X;
            if (v.X > x1) x1 = v.X;
            if (v.Y < y0) y0 = v.Y;
            if (v.Y > y1) y1 = v.Y;
        }
    }

    private static void GlyphRecorderChecks()
    {
        Console.WriteLine("[GlyphRecorder]");

        GlyphRecorder.Reset();
        GlyphRecorder.Record('中');
        Check("disabled recorder ignores codepoints", GlyphRecorder.Charset().Length == 0);

        GlyphRecorder.Enabled = true;
        GlyphRecorder.Record('中');
        GlyphRecorder.Record('中');
        GlyphRecorder.Record('文');
        GlyphRecorder.Record('A');
        Check("recorder dedupes and skips ascii", GlyphRecorder.Count == 2, GlyphRecorder.Count.ToString());
        Check("charset sorted by codepoint", GlyphRecorder.Charset().Replace("\n", "") == "中文");

        string dump = GlyphRecorder.Dump();
        Check("dump ranks by hits", dump.Contains("中 2") && dump.Contains("文 1"), dump.Replace("\n", " "));

        GlyphRecorder.Reset();
        GlyphRecorder.Enabled = true;
        var table = new GlyphTable(0x10000, 16, 12, 14f);
        table.ResolveFor('测');
        table.ResolveAdvance('试');
        string used = GlyphRecorder.Charset().Replace("\n", "");
        Check("resolve paths record codepoints", used == "测试", used);

        GlyphRecorder.Reset();
    }

    private static void FontResolution()
    {
        Console.WriteLine("[FontSet]");

        var t14 = new GlyphTable(128, 19, 15, 14f);
        var t21 = new GlyphTable(128, 29, 23, 21f);
        var set = new FontSet(t14, t21);

        set.Nearest(21f, out float r21);
        Check("exact size has no residual", MathF.Abs(r21 - 1f) < 1e-5f, r21.ToString("F3"));

        var near = set.Nearest(21.2f, out float rNear);
        Check("2% tolerance reuses nearest table", ReferenceEquals(near, t21), near.Size.ToString());
        Check("tolerance keeps residual tiny", rNear < 1.02f, rNear.ToString("F3"));

        // 超出容差且没有工厂：退回最近表 + 比例缩放
        var far = set.Nearest(28f, out float rFar);
        Check("without factory falls back to scaling", ReferenceEquals(far, t21) && rFar > 1.3f, rFar.ToString("F3"));

        // 注入工厂后应按真实字号烘焙，残余缩放归 1
        var t28 = new GlyphTable(128, 38, 30, 28f);
        set.SetFactory(size => MathF.Abs(size - 28f) < 0.5f ? t28 : null);

        var baked = set.Nearest(28f, out float rBaked);
        Check("factory bakes requested size", ReferenceEquals(baked, t28), baked.Size.ToString());
        Check("baked size residual is 1", MathF.Abs(rBaked - 1f) < 1e-5f, rBaked.ToString("F3"));
        Check("factory result registered", set.Count == 3, set.Count.ToString());

        // 工厂返回 null 时不能崩，退回缩放
        var none = set.Nearest(44f, out float rNone);
        Check("factory null falls back", ReferenceEquals(none, t28) && rNone > 1f, rNone.ToString("F3"));

        // 同一字号重复请求不应重复入列
        set.Nearest(28f, out _);
        Check("repeated request does not duplicate", set.Count == 3, set.Count.ToString());

        // 字号升序排列，Get(0) 是最小字号
        Check("tables sorted ascending", set.Get(0).Size <= set.Get(set.Count - 1).Size);
    }

    private static Glyph UnicodeGlyph(int advance)
        => new()
        {
            Advance = advance,
            Width = 6,
            Height = 10,
            BearingX = 1f,
            BearingY = 10f,
            Atlas = new AtlasRect(0, 0, 6, 10, 512, 512),
        };

    private static GlyphTable UnicodeTable()
    {
        var t = new GlyphTable(GlyphTable.UnicodeCapacity, lineHeight: 16, ascent: 12, size: 16f);
        t.Set('A', UnicodeGlyph(8));
        t.Set('B', UnicodeGlyph(8));
        t.Set(0x20BB7, UnicodeGlyph(12));
        t.Set(0x1F600, UnicodeGlyph(14));
        return t;
    }

    private static void UnicodeTextChecks()
    {
        Console.WriteLine("[Text/Unicode]");
        var table = UnicodeTable();
        Check("sparse table stores supplementary codepoint",
            table.Get(0x20BB7).IsBaked && table.Get(0x1F600).IsBaked && table.Capacity == GlyphTable.UnicodeCapacity);

        var used = new List<int>();
        table.CollectBaked(used);
        Check("collect baked includes supplementary codepoints",
            used.Contains(0x20BB7) && used.Contains(0x1F600), used.Count.ToString());

        var fallback = new GlyphTable(GlyphTable.UnicodeCapacity, lineHeight: 16, ascent: 12, size: 16f);
        fallback.Set(0x2A6DF, UnicodeGlyph(9));
        table.AddFallback(fallback);
        Check("fallback resolves supplementary codepoint",
            ReferenceEquals(table.ResolveFor(0x2A6DF), fallback) && MathF.Abs(table.ResolveAdvance(0x2A6DF) - 9f) < 0.01f);

        Check("supplementary text measures as one codepoint",
            MathF.Abs(table.Measure("𠮷".AsSpan()) - 12f) < 0.01f,
            table.Measure("𠮷".AsSpan()).ToString("F2"));

        Span<TextLayout.Line> lines = stackalloc TextLayout.Line[4];
        int lineCount = TextLayout.Wrap(table, "𠮷𠮷".AsSpan(), 10f, 1f, 0f, lines);
        Check("wrap does not split surrogate pair",
            lineCount == 2 && lines[0].Start == 0 && lines[0].Length == 2
            && lines[1].Start == 2 && lines[1].Length == 2,
            lineCount.ToString());

        var ctx = new UiContext { Glyphs = table };
        ctx.BeginFrame(0, 400f, 300f);
        Span<ShapedGlyph> shaped = stackalloc ShapedGlyph[8];
        int shapedCount = ctx.Shaper.Shape("A😀B".AsSpan(), new TextShapeRequest(1f, 0f, false), shaped);
        Check("shaper decodes surrogate pairs into one glyph",
            shapedCount == 3 && shaped[0].SourceIndex == 0 && shaped[0].Codepoint == 'A'
            && shaped[1].SourceIndex == 1 && shaped[1].Codepoint == 0x1F600
            && shaped[2].SourceIndex == 3 && shaped[2].Codepoint == 'B',
            shapedCount.ToString());

        int caret = TextEditing.IndexAtX(table, "A😀".AsSpan(), 9f);
        Check("caret hit keeps surrogate boundary", caret == 1, caret.ToString());
    }
}
