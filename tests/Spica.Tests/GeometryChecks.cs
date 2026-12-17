using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Runtime;
using Spica.Widgets;

namespace Spica.Tests;

// 顶点级几何断言：不启动 SDL，直接读顶点缓冲验证字形落点。
// 假字体度量固定（advance=8, w=6, h=10, bx=1, by=10, lineHeight=16, ascent=12），
// 所以每个期望值都能手算出来，失败时能直接指出偏了几个像素。
internal static class GeometryChecks
{
    private static Action<string, bool, string?> _check = null!;

    internal static void Check(string name, bool ok, string? detail = null) => _check(name, ok, detail);

    internal const int LineHeight = 16;
    internal const int Ascent = 12;
    internal const float Advance = 8f;
    internal const int GlyphW = 6;
    internal const int GlyphH = 10;
    internal const float BearingX = 1f;
    internal const float BearingY = 10f;

    internal readonly struct Quad
    {
        public readonly float X, Y, W, H, U0, V0, U1, V1;

        public Quad(in Vertex a, in Vertex c)
        {
            X = a.X; Y = a.Y;
            W = c.X - a.X; H = c.Y - a.Y;
            U0 = a.U; V0 = a.V; U1 = c.U; V1 = c.V;
        }

        public float Right => X + W;
        public float Bottom => Y + H;
        public float CenterX => X + W * 0.5f;
        public float CenterY => Y + H * 0.5f;

        public override string ToString() => $"({X},{Y} {W}x{H})";
    }

    internal static GlyphTable Font()
    {
        // Size 必须等于主题的 FontSize，否则 ResolveFont 会算残余缩放，
        // 所有期望值都要按那个比例偏移。测试要先保证 1:1 再断言绝对坐标。
        float size = Theme.Default.Metrics.FontSize;

        var t = new GlyphTable(0x10000, LineHeight, Ascent, size);
        for (int c = 32; c < 127; c++)
            t.Set(c, new Glyph
            {
                Advance = Advance, Width = GlyphW, Height = GlyphH,
                BearingX = BearingX, BearingY = BearingY,
                Atlas = new AtlasRect(0, 0, GlyphW, GlyphH, 512, 512),
            });

        // 降部字形：BearingY < Height，墨迹落到基线以下
        t.Set('g', new Glyph
        {
            Advance = Advance, Width = GlyphW, Height = GlyphH,
            BearingX = BearingX, BearingY = 7f,
            Atlas = new AtlasRect(16, 0, GlyphW, GlyphH, 512, 512),
        });
        return t;
    }

    internal static GlyphTable FontScaled(float scale)
    {
        float size = Theme.Default.Metrics.FontSize * scale;
        var t = new GlyphTable(0x10000, (int)(LineHeight * scale), (int)(Ascent * scale), size);
        for (int c = 32; c < 127; c++)
            t.Set(c, new Glyph
            {
                Advance = Advance * scale,
                Width = (int)(GlyphW * scale),
                Height = (int)(GlyphH * scale),
                BearingX = BearingX * scale,
                BearingY = BearingY * scale,
                Atlas = new AtlasRect(0, 0, (int)(GlyphW * scale), (int)(GlyphH * scale), 512, 512),
            });
        return t;
    }

    internal static UiContext NewCtx(GlyphTable font)
    {
        var ctx = new UiContext();
        ctx.Glyphs = font;
        ctx.BeginFrame(0, 800f, 600f);
        return ctx;
    }

    internal static List<Quad> Quads(in Ui ui)
    {
        var list = new List<Quad>();
        var v = ui.Vertices;
        for (int i = 0; i + 3 < v.Length; i += 4)
            list.Add(new Quad(v[i], v[i + 2]));
        return list;
    }
    private static bool Near(float a, float b, float eps = 0.01f) => MathF.Abs(a - b) <= eps;

    public static void Run(Action<string, bool, string?> check)
    {
        _check = check;
        GlyphPlacement();
        IntegerSnapping();
        Alignment();
        MultiLine();
        LetterSpacing();
        EdgeCases();
        Baseline();
        MeasureAgreement();
        ScalePath();
        SubpixelPhase();
        DpiSemantics();
        AtlasMapping();
    }

    private static void GlyphPlacement()
    {
        Console.WriteLine("[Geometry/glyph placement]");
        var ctx = NewCtx(Font());
        var ui = new Ui(ctx);

        var r = new Rect(100f, 50f, 400f, 100f);
        ui.Text("AB", r, new TextStyle { Color = Color.White });

        var q = Quads(ui);
        Check("one quad per glyph", q.Count == 2, q.Count.ToString());

        // baseline = r.Y + Ascent = 62；字形顶 = baseline - BearingY = 52
        Check("first glyph x = r.X + BearingX", Near(q[0].X, 101f), q[0].ToString());
        Check("first glyph y = baseline - BearingY", Near(q[0].Y, 52f), q[0].ToString());
        Check("first glyph size = atlas cell", Near(q[0].W, GlyphW) && Near(q[0].H, GlyphH), q[0].ToString());

        Check("second glyph advances by Advance", Near(q[1].X - q[0].X, Advance), $"{q[1].X - q[0].X}");

        // 墨迹底边落在基线上（BearingY == Height 时）
        float baseline = r.Y + Ascent;
        Check("ink bottom sits on baseline", Near(q[0].Bottom, baseline), $"{q[0].Bottom} vs {baseline}");
        Check("both glyphs share baseline", Near(q[0].Bottom, q[1].Bottom), $"{q[0].Bottom} vs {q[1].Bottom}");
    }

    private static void IntegerSnapping()
    {
        Console.WriteLine("[Geometry/integer snapping]");

        // 位图必须落在整像素：小数坐标会让纹理采样偏移半像素、笔画发灰
        foreach (float offset in new[] { 0.4f, 0.5f, 0.9f })
        {
            var ctx = NewCtx(Font());
            var ui = new Ui(ctx);
            ui.Text("A", new Rect(100f + offset, 50f, 400f, 100f), new TextStyle { Color = Color.White });

            var q = Quads(ui);
            bool whole = Near(q[0].X, MathF.Round(q[0].X)) && Near(q[0].Y, MathF.Round(q[0].Y));
            Check($"origin +{offset} snaps to whole pixels", whole, q[0].ToString());
        }

        // 落点取整不应累积成漂移：长串的末端仍等于 advance 累加
        var c2 = NewCtx(Font());
        var u2 = new Ui(c2);
        u2.Text("AAAAAAAAAA", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q2 = Quads(u2);
        Check("10 glyphs emit 10 quads", q2.Count == 10, q2.Count.ToString());
        Check("last glyph within 1px of ideal", MathF.Abs(q2[9].X - (101f + 9f * Advance)) <= 1f,
            $"{q2[9].X} vs {101f + 9f * Advance}");
    }

    private static void Alignment()
    {
        Console.WriteLine("[Geometry/alignment]");
        var font = Font();
        var r = new Rect(100f, 50f, 400f, 100f);

        var ctxL = NewCtx(font);
        var uiL = new Ui(ctxL);
        uiL.Text("AB", r, new TextStyle { Color = Color.White, AlignX = 0f });
        Check("AlignX 0 starts at left", Near(Quads(uiL)[0].X, r.X + BearingX), Quads(uiL)[0].ToString());

        var ctxC = NewCtx(font);
        var uiC = new Ui(ctxC);
        uiC.Text("AB", r, new TextStyle { Color = Color.White, AlignX = 0.5f });
        var qc = Quads(uiC);
        float inkCenter = (qc[0].X + qc[1].Right) * 0.5f;
        Check("AlignX 0.5 centers ink block", Near(inkCenter, r.CenterX, 1f), $"{inkCenter} vs {r.CenterX}");

        var ctxR = NewCtx(font);
        var uiR = new Ui(ctxR);
        uiR.Text("AB", r, new TextStyle { Color = Color.White, AlignX = 1f });
        var qr = Quads(uiR);
        // 末字形 pen 结束位置应正好贴到右边界
        float penEnd = qr[1].X - BearingX + Advance;
        Check("AlignX 1 ends at right edge", Near(penEnd, r.Right, 1f), $"{penEnd} vs {r.Right}");

        var ctxV = NewCtx(font);
        var uiV = new Ui(ctxV);
        uiV.Text("AB", r, new TextStyle { Color = Color.White, AlignY = 0.5f });
        var qv = Quads(uiV);
        // 垂直居中按字面中心：基线落在中心下方 0.35em（按行框居中会把字压低）
        float em = Theme.Default.Metrics.FontSize;
        Check("AlignY 0.5 centers ink", Near(qv[0].Bottom, r.CenterY + em * 0.35f, 1f),
            $"{qv[0].Bottom} vs {r.CenterY + em * 0.35f}");

        var ctxB = NewCtx(font);
        var uiB = new Ui(ctxB);
        uiB.Text("AB", r, new TextStyle { Color = Color.White, AlignY = 1f });
        var qb = Quads(uiB);
        float bottomTop = r.Y + (r.H - LineHeight) * 1f;
        Check("AlignY 1 sits at bottom", Near(qb[0].Bottom, bottomTop + Ascent, 1f),
            $"{qb[0].Bottom} vs {bottomTop + Ascent}");
    }

    private static void MultiLine()
    {
        Console.WriteLine("[Geometry/multi-line]");
        var font = Font();

        var ctx = NewCtx(font);
        var ui = new Ui(ctx);
        ui.Text("A\nB", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q = Quads(ui);
        Check("hard newline emits two quads", q.Count == 2, q.Count.ToString());
        Check("second line drops by LineHeight", Near(q[1].Y - q[0].Y, LineHeight), $"{q[1].Y - q[0].Y}");
        Check("second line restarts at left", Near(q[1].X, q[0].X), $"{q[1].X} vs {q[0].X}");

        // 软换行：宽度只够 2 个字，4 个字必须折成 2 行
        var ctx2 = NewCtx(font);
        var ui2 = new Ui(ctx2);
        ui2.Text("ABCD", new Rect(100f, 50f, 16f, 100f), new TextStyle { Color = Color.White });
        var q2 = Quads(ui2);
        Check("soft wrap splits to 2 lines", q2.Count == 4 && Near(q2[2].Y - q2[0].Y, LineHeight),
            $"count={q2.Count}");

        // 多行时 AlignY 居中的是整块
        var ctx3 = NewCtx(font);
        var ui3 = new Ui(ctx3);
        var r3 = new Rect(100f, 50f, 400f, 100f);
        ui3.Text("A\nB", r3, new TextStyle { Color = Color.White, AlignY = 0.5f });
        var q3 = Quads(ui3);
        float em = Theme.Default.Metrics.FontSize;
        float blockH = LineHeight + em;
        Check("AlignY 0.5 centers 2-line block", Near(q3[0].Bottom, r3.Y + (r3.H - blockH) * 0.5f + em * 0.85f, 1f),
            $"{q3[0].Bottom} vs {r3.Y + (r3.H - blockH) * 0.5f + em * 0.85f}");

        // LineSpacing 只影响行距，不影响单行内的字形
        var ctx4 = NewCtx(font);
        var ui4 = new Ui(ctx4);
        ui4.Text("A\nB", new Rect(100f, 50f, 400f, 100f),
            new TextStyle { Color = Color.White, LineSpacing = 2f });
        var q4 = Quads(ui4);
        Check("LineSpacing 2 doubles line step", Near(q4[1].Y - q4[0].Y, LineHeight * 2f),
            $"{q4[1].Y - q4[0].Y}");

        // 0 或负值按 1 处理，不能塌成一行
        var ctx5 = NewCtx(font);
        var ui5 = new Ui(ctx5);
        ui5.Text("A\nB", new Rect(100f, 50f, 400f, 100f),
            new TextStyle { Color = Color.White, LineSpacing = 0f });
        var q5 = Quads(ui5);
        Check("LineSpacing 0 falls back to 1", Near(q5[1].Y - q5[0].Y, LineHeight), $"{q5[1].Y - q5[0].Y}");
    }

    private static void LetterSpacing()
    {
        Console.WriteLine("[Geometry/letter spacing]");
        var font = Font();
        var r = new Rect(100f, 50f, 400f, 100f);

        var ctx = NewCtx(font);
        var ui = new Ui(ctx);
        ui.Text("AB", r, new TextStyle { Color = Color.White, LetterSpacing = 5f });
        var q = Quads(ui);
        Check("LetterSpacing adds to glyph gap", Near(q[1].X - q[0].X, Advance + 5f), $"{q[1].X - q[0].X}");

        // 测量必须同步，否则居中和换行都会错
        var ctx2 = NewCtx(font);
        var ui2 = new Ui(ctx2);
        ui2.Text("AB", r, new TextStyle { Color = Color.White, AlignX = 0.5f, LetterSpacing = 5f });
        var q2 = Quads(ui2);
        float inkCenter = (q2[0].X + q2[1].Right) * 0.5f;
        // 字距把墨迹块拉宽 5px，居中基准也要跟着走
        Check("LetterSpacing keeps centered block centered", MathF.Abs(inkCenter - r.CenterX) <= 1.5f,
            $"{inkCenter} vs {r.CenterX}");

        // MeasureText 必须把字距算进去，且只算 n-1 个间隙
        var ctx3 = NewCtx(font);
        var ui3 = new Ui(ctx3);
        float m0 = ui3.MeasureText("ABC".AsSpan(), 1f, 0f);
        float m5 = ui3.MeasureText("ABC".AsSpan(), 1f, 5f);
        Check("MeasureText applies letter spacing", Near(m5 - m0, 10f), $"{m0} -> {m5}");
        Check("MeasureText counts n-1 gaps", Near(m5, 3f * Advance + 2f * 5f), m5.ToString("F2"));

        // 单字符没有间隙，加字距不应改变测量
        Check("single glyph ignores letter spacing", Near(ui3.MeasureText("A".AsSpan(), 1f, 5f), Advance),
            ui3.MeasureText("A".AsSpan(), 1f, 5f).ToString("F2"));
    }

    private static void EdgeCases()
    {
        Console.WriteLine("[Geometry/edge cases]");

        // 空串不应产生顶点
        var ctx = NewCtx(Font());
        var ui = new Ui(ctx);
        ui.Text(ReadOnlySpan<char>.Empty, new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        Check("empty text emits nothing", Quads(ui).Count == 0, Quads(ui).Count.ToString());

        // 未烘焙字形：跳过绘制但推进 pen，后续字形位置不能塌
        var sparse = Font();
        // 假字体要给未烘焙码位一个 advance，否则推进量是 0，测不出"是否推进"
        sparse.Set('\u4E2D', new Glyph { Advance = Advance, Width = 0, Height = 0 });
        var ctx2 = NewCtx(sparse);
        var ui2 = new Ui(ctx2);
        ui2.Text("A\u4E2DB", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q2 = Quads(ui2);
        Check("unbaked glyph still advances pen", q2.Count == 2 && Near(q2[1].X - q2[0].X, Advance * 2f),
            $"count={q2.Count} gap={(q2.Count == 2 ? q2[1].X - q2[0].X : 0f)}");

        // 空白字形：TryGetBaked 返回 true，但 Width=0，仍必须推进 pen（否则英文空格消失）
        var spaced = Font();
        spaced.Set(' ', new Glyph { Advance = Advance, Width = 0, Height = 0 });
        spaced.OnDemandBaker = _ => true;
        var ctx5 = NewCtx(spaced);
        var ui5 = new Ui(ctx5);
        ui5.Text("A A", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q5 = Quads(ui5);
        Check("blank glyph still advances pen",
            q5.Count == 2 && Near(q5[1].X - q5[0].X, Advance * 2f),
            $"count={q5.Count} gap={(q5.Count == 2 ? q5[1].X - q5[0].X : 0f)}");

        // 极窄容器：单字放不下也不能无限循环，至少要出 1 行
        var ctx3 = NewCtx(Font());
        var ui3 = new Ui(ctx3);
        ui3.Text("ABCD", new Rect(100f, 50f, 1f, 100f), new TextStyle { Color = Color.White });
        Check("narrow container still emits glyphs", Quads(ui3).Count == 4, Quads(ui3).Count.ToString());

        // \r\n 不应产生额外空行
        var ctx4 = NewCtx(Font());
        var ui4 = new Ui(ctx4);
        ui4.Text("A\r\nB", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q4 = Quads(ui4);
        Check("CRLF emits 2 glyphs on 2 lines",
            q4.Count == 2 && Near(q4[1].Y - q4[0].Y, LineHeight), $"count={q4.Count}");
    }

    private static void Baseline()
    {
        Console.WriteLine("[Geometry/baseline]");
        var ctx = NewCtx(Font());
        var ui = new Ui(ctx);
        ui.Text("Ag", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q = Quads(ui);

        float baseline = 50f + Ascent;
        Check("cap glyph bottom on baseline", Near(q[0].Bottom, baseline), q[0].ToString());
        // 'g' 的 BearingY=7 < Height=10，墨迹应下探 3px
        Check("descender drops below baseline", Near(q[1].Bottom, baseline + 3f), $"{q[1].Bottom} vs {baseline + 3f}");
        Check("descender shares same baseline origin", Near(q[1].Y, baseline - 7f), q[1].ToString());
    }

    private static void MeasureAgreement()
    {
        Console.WriteLine("[Geometry/measure agreement]");
        var ctx = NewCtx(Font());
        var ui = new Ui(ctx);
        float measured = ui.MeasureText("ABCD".AsSpan());
        Check("MeasureText = n * advance", Near(measured, 4f * Advance), measured.ToString("F2"));

        var r = new Rect(100f, 50f, 400f, 100f);
        ui.Text("ABCD", r, new TextStyle { Color = Color.White });
        var q = Quads(ui);
        float penEnd = q[3].X - BearingX + Advance;
        Check("rendered pen end matches measure", Near(penEnd - r.X, measured, 1f), $"{penEnd - r.X} vs {measured}");

        // kerning 必须同时影响测量和落点
        var kerned = Font();
        kerned.AddKern('A', 'B', -3);
        var ck = NewCtx(kerned);
        var uk = new Ui(ck);
        float km = uk.MeasureText("AB".AsSpan());
        Check("kern reduces measure", Near(km, 2f * Advance - 3f), km.ToString("F2"));

        uk.Text("AB", r, new TextStyle { Color = Color.White });
        var qk = Quads(uk);
        Check("kern shifts second glyph", Near(qk[1].X - qk[0].X, Advance - 3f), $"{qk[1].X - qk[0].X}");
    }

    private static void ScalePath()
    {
        Console.WriteLine("[Geometry/scale]");
        var font = Font();

        // 单表（无 FontSet）时 Scale 必须仍按比例生效：度量取自表自身的烘焙字号
        var ctx = NewCtx(font);
        var ui = new Ui(ctx);
        ui.Text("A", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White, Scale = 2f });
        var q = Quads(ui);
        Check("Scale 2 doubles glyph size", Near(q[0].W, GlyphW * 2f), q[0].ToString());

        var ctx2 = NewCtx(font);
        var ui2 = new Ui(ctx2);
        ui2.Text("AB", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White, Scale = 2f });
        var q2 = Quads(ui2);
        Check("Scale 2 doubles glyph spacing", Near(q2[1].X - q2[0].X, Advance * 2f), $"{q2[1].X - q2[0].X}");

        // FontSet 命中同字号时残余缩放为 1，尺寸不应翻倍
        var ctx3 = NewCtx(font);
        ctx3.Fonts = new FontSet(font);
        var ui3 = new Ui(ctx3);
        ui3.Text("A", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White, Scale = 1f });
        var q3 = Quads(ui3);
        Check("FontSet hit keeps 1:1 size", Near(q3[0].W, GlyphW), q3[0].ToString());
    }

    private static void DpiSemantics()
    {
        Console.WriteLine("[Geometry/DPI]");
        var r = new Rect(10.4f, 20.4f, 30.2f, 40.6f);

        // Scaled: 四边 round-half-up
        var s = r.Scaled(2f);
        Check("Scaled rounds half-up", Near(s.X, 21f) && Near(s.Y, 41f), s.ToString());
        Check("Scaled computes right/bottom", Near(s.Right, 81f) && Near(s.Bottom, 122f), s.ToString());

        // ScaledOut: 左/上 floor，右/下 ceil（容纳语义）
        var o = r.ScaledOut(1.5f);
        Check("ScaledOut floors left/top", Near(o.X, 15f) && Near(o.Y, 30f), o.ToString());
        Check("ScaledOut ceils right/bottom", Near(o.Right, 61f) && Near(o.Bottom, 92f), o.ToString());
        Check("ScaledOut contains Scaled", o.X <= s.X && o.Y <= s.Y, $"{o} vs {s}");

        // ResolveFont：按物理像素烘焙，按逻辑像素绘制。
        // dpi=2 时请求 21pt 应选 42pt 表，但绘制缩放是 0.5（布局坐标仍是逻辑的）。
        var font42 = FontScaled(2f);
        var ctx = NewCtx(font42);
        ctx.Fonts = new FontSet(font42);
        ctx.DpiScale = 2f;
        var g2 = ctx.ResolveFont(Theme.Default.Metrics.FontSize, out float residual2);
        Check("DPI 2 selects 42pt table", ReferenceEquals(g2, font42), g2?.Size.ToString() ?? "null");
        Check("DPI 2 draws at half scale", Near(residual2, 0.5f), residual2.ToString("F3"));
        Check("DPI 2 logical line height stays 16", Near(ctx.LineHeight(), 16f), ctx.LineHeight().ToString("F2"));

        // 工厂必须收到物理字号（42），而不是逻辑字号（21）。
        var ctxFactory = NewCtx(Font());
        ctxFactory.Fonts = new FontSet(Font());
        float asked = 0f;
        ctxFactory.Fonts.SetFactory(size => { asked = size; return null; });
        ctxFactory.DpiScale = 2f;
        ctxFactory.ResolveFont(Theme.Default.Metrics.FontSize, out _);
        Check("DPI 2 requests 42pt bake", Near(asked, 42f), asked.ToString("F2"));
    }

    private static void SubpixelPhase()
    {
        Console.WriteLine("[Geometry/subpixel phase]");
        Check("PhaseOf 0.00 = 0", GlyphTable.PhaseOf(10.00f) == 0);
        Check("PhaseOf 0.25 = 1", GlyphTable.PhaseOf(10.25f) == 1);
        Check("PhaseOf 0.50 = 2", GlyphTable.PhaseOf(10.50f) == 2);
        Check("PhaseOf 0.75 = 3", GlyphTable.PhaseOf(10.75f) == 3);
        Check("PhaseOf wraps at integer", GlyphTable.PhaseOf(11.00f) == 0);

        // 假字体烘 4 相位，每相位字形左移 phase/4（用不同 X 模拟 atlas 位置）
        var font = Font();
        for (int p = 0; p < GlyphTable.PhaseCount; p++)
        {
            var gl = new Glyph
            {
                Advance = Advance, Width = GlyphW, Height = GlyphH,
                BearingX = BearingX - p * 0.25f, BearingY = BearingY,
                Atlas = new AtlasRect(p * 8, 0, GlyphW, GlyphH, 512, 512),
            };
            font.SetPhase('A', p, gl);
        }
        Check("phase 0 baked", font.IsPhaseBaked('A', 0));
        Check("phase 3 baked", font.IsPhaseBaked('A', 3));
        Check("PhaseOf selects right glyph", font.GetPhase('A', 2).Atlas.X == 16,
            font.GetPhase('A', 2).Atlas.X.ToString());

        // 绘制时按 pen 小数选相位：penX=100.25 → phase 1 → BearingX 偏移 0.25
        var ctx = NewCtx(font);
        var ui = new Ui(ctx);
        ui.Text("A", new Rect(100.25f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q = Quads(ui);
        // phase 1 bearingX = 1 - 0.25 = 0.75，gx = Round(100.25 + 0.75) = 101
        Check("pen fraction selects phase glyph", Near(q[0].X, 101f), q[0].ToString());
    }

    private static void AtlasMapping()
    {
        Console.WriteLine("[Geometry/atlas mapping]");
        var ctx = NewCtx(Font());
        var ui = new Ui(ctx);
        ui.Text("Ag", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q = Quads(ui);

        // U 顺序由 BackendCaps.FlipU 决定（SDL 后端差异）。
        // 测试默认 FlipU=false，顶点 UV 应等于 atlas 的 U0/U1。
        var a = new AtlasRect(0, 0, GlyphW, GlyphH, 512, 512);
        var g = new AtlasRect(16, 0, GlyphW, GlyphH, 512, 512);
        Check("glyph A maps to atlas rect",
            Near(q[0].U0, a.U0) && Near(q[0].V0, a.V0) && Near(q[0].U1, a.U1) && Near(q[0].V1, a.V1),
            $"{q[0].U0},{q[0].V0},{q[0].U1},{q[0].V1}");
        Check("glyph g maps to a different rect", !Near(q[0].U0, g.U0), $"{q[1].U0} vs {q[0].U0}");

        // FlipU=true 时只交换 U：Metal 路径水平反转纹理采样，字形位图本身是 top-down。
        var ctx2 = NewCtx(Font());
        ctx2.Caps = BackendCaps.Standard.WithFlipU(true);
        var ui2 = new Ui(ctx2);
        ui2.Text("A", new Rect(100f, 50f, 400f, 100f), new TextStyle { Color = Color.White });
        var q2 = Quads(ui2);
        Check("BackendCaps.FlipU swaps U only",
            Near(q2[0].U0, a.U1) && Near(q2[0].U1, a.U0) &&
            Near(q2[0].V0, a.V0) && Near(q2[0].V1, a.V1),
            $"U0={q2[0].U0} V0={q2[0].V0} U1={q2[0].U1} V1={q2[0].V1}");
    }
}
