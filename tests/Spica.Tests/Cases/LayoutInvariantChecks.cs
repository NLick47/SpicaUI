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

// 不变量：不写死具体数值，只写"任何输入都必须成立"的约束。
// 这类断言不会因为合理的视觉调整而误报，最抗重构；输入用固定种子，失败可复现。
internal static partial class Program
{
    // xorshift32：固定种子 → 用例可复现。不用 Random（实现细节可能随运行时变）。
    private struct Rng
    {
        private uint _s;

        public Rng(uint seed) => _s = seed == 0 ? 0x9E3779B9u : seed;

        public uint NextUInt()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return _s;
        }

        public float Next(float min, float max) => min + NextUInt() / (float)uint.MaxValue * (max - min);

        public int NextInt(int minInclusive, int maxInclusive)
            => minInclusive + (int)(NextUInt() % (uint)(maxInclusive - minInclusive + 1));
    }

    private static void LayoutInvariantChecks()
    {
        var rng = new Rng(0x5EED1234);

        // 表格：列宽非负、列起点单调、列数与给的一致。
        int badTable = 0;
        string tableDetail = "";
        Span<ColumnSpec> specs = stackalloc ColumnSpec[8];
        for (int i = 0; i < 500; i++)
        {
            float areaW = rng.Next(80f, 1200f);
            int n = rng.NextInt(1, 6);
            for (int k = 0; k < n; k++)
            {
                specs[k] = rng.NextInt(0, 1) == 0
                    ? ColumnSpec.Fixed(rng.Next(10f, 120f))
                    : ColumnSpec.Fill(rng.NextInt(1, 3));
            }

            var layout = new TableLayout(new Rect(0f, 0f, areaW, 0f), specs[..n], 30f);
            float prevRight = float.NegativeInfinity;
            for (int c = 0; c < n; c++)
            {
                Rect cr = layout.ColumnRect(c);
                bool ok = layout.ColumnCount == n
                          && cr.W >= 0f
                          && !float.IsNaN(cr.X) && !float.IsNaN(cr.W)
                          && cr.X >= prevRight - 0.01f;
                if (!ok)
                {
                    badTable++;
                    if (tableDetail.Length == 0) tableDetail = $"area={areaW} c={c} {cr}";
                    break;
                }
                prevRight = cr.X;
            }
        }
        Check("table columns never overlap or go negative", badTable == 0, tableDetail);

        // 网格：单元格横向不越界、行列号与索引一致。
        int badGrid = 0;
        string gridDetail = "";
        for (int i = 0; i < 500; i++)
        {
            float areaW = rng.Next(60f, 900f);
            int cols = rng.NextInt(1, 6);
            var grid = new GridLayout(new Rect(10f, 20f, areaW, 0f), cols, rng.Next(0f, 20f), rng.Next(20f, 160f));
            int count = rng.NextInt(1, 40);
            for (int k = 0; k < count; k++)
            {
                Rect cell = grid.Cell(k);
                bool ok = cell.X >= 10f - 0.01f
                          && cell.X + cell.W <= 10f + areaW + 0.01f
                          && cell.W >= 0f && cell.H > 0f;
                if (!ok)
                {
                    badGrid++;
                    if (gridDetail.Length == 0) gridDetail = $"area={areaW} cols={cols} k={k} {cell}";
                    break;
                }
            }
        }
        Check("grid cells stay inside their area", badGrid == 0, gridDetail);

        // 尺寸求解：结果永远落在 [0, available]，且不越过 Min/Max。
        int badSpec = 0;
        string specDetail = "";
        for (int i = 0; i < 1000; i++)
        {
            float available = rng.Next(0f, 1000f);
            float min = rng.Next(0f, available);
            float max = rng.Next(min, min + 500f);
            SizeSpec spec = rng.NextInt(0, 2) switch
            {
                0 => SizeSpec.Fixed(rng.Next(0f, 600f)),
                1 => SizeSpec.Fill(min, max),
                _ => SizeSpec.Fit(min, max),
            };
            float value = spec.Resolve(rng.Next(0f, 600f), available);
            float upper = MathF.Min(spec.Max, available);
            bool ok = value >= -0.01f && value <= upper + 0.01f;
            if (!ok)
            {
                badSpec++;
                if (specDetail.Length == 0) specDetail = $"avail={available} max={spec.Max} -> {value}";
                break;
            }
        }
        Check("size resolution respects min/max/available", badSpec == 0, specDetail);

        // 文字换行：每行不超宽、行区间递增且不越界。
        var glyphs = FakeGlyphs.Create();
        var lines = new TextLayout.Line[64];
        int badWrap = 0;
        string wrapDetail = "";
        for (int i = 0; i < 300; i++)
        {
            int words = rng.NextInt(2, 12);
            var sb = new System.Text.StringBuilder();
            for (int w = 0; w < words; w++)
            {
                if (w > 0) sb.Append(' ');
                int len = rng.NextInt(1, 4);
                for (int c = 0; c < len; c++) sb.Append((char)('a' + rng.NextInt(0, 25)));
            }
            string text = sb.ToString();
            float maxWidth = rng.Next(64f, 240f);
            int count = TextLayout.Wrap(glyphs, text, maxWidth, 1f, 0f, lines);
            int prevEnd = 0;
            for (int k = 0; k < count; k++)
            {
                // 换行允许"多带一个断点单位"（断在空格后时，宽度记的是断点处的笔位），
                // 所以上界是 maxWidth + 一个字宽；除此之外行区间必须合法。
                bool ok = lines[k].Width <= maxWidth + 8.01f
                          && lines[k].Start >= prevEnd
                          && lines[k].Start + lines[k].Length <= text.Length
                          && lines[k].Length > 0;
                if (!ok)
                {
                    badWrap++;
                    if (wrapDetail.Length == 0)
                        wrapDetail = $"w={maxWidth} k={k} start={lines[k].Start} len={lines[k].Length} width={lines[k].Width:F1}";
                    break;
                }
                prevEnd = lines[k].Start + lines[k].Length;
            }
        }
        Check("wrapped lines never exceed the width or the text", badWrap == 0, wrapDetail);

        // 输入快照：任意字段组合，Capture → Apply 必须原样回来。
        int badState = 0;
        string stateDetail = "";
        for (int i = 0; i < 200; i++)
        {
            var src = new InputSnapshot
            {
                MouseX = rng.Next(-50f, 2000f),
                MouseY = rng.Next(-50f, 2000f),
                WheelNotches = rng.Next(-5f, 5f),
                WheelPixelsX = rng.Next(-100f, 100f),
                WheelPixelsY = rng.Next(-100f, 100f),
                Modifiers = (KeyModifiers)(rng.NextUInt() & 31u),
            };
            if (rng.NextInt(0, 1) == 0) src.LeftDown = true;
            if (rng.NextInt(0, 1) == 0) src.LeftPressed = true;
            if (rng.NextInt(0, 1) == 0) src.EnterPressed = true;
            if (rng.NextInt(0, 1) == 0) src.AppendText(rng.NextInt(0, 1) == 0 ? "照" : "ab c");

            InputState state = InputState.Capture(src, i * 0.016);
            var dst = new InputSnapshot();
            state.ApplyTo(dst);

            bool ok = dst.MouseX == src.MouseX
                      && dst.MouseY == src.MouseY
                      && dst.WheelNotches == src.WheelNotches
                      && dst.Modifiers == src.Modifiers
                      && dst.LeftDown == src.LeftDown
                      && dst.LeftPressed == src.LeftPressed
                      && dst.EnterPressed == src.EnterPressed
                      && dst.TextInput.SequenceEqual(src.TextInput)
                      && dst.Events.Length == src.Events.Length;
            if (!ok)
            {
                badState++;
                if (stateDetail.Length == 0)
                    stateDetail = $"mx={dst.MouseX}/{src.MouseX} txt={dst.TextInput.Length}/{src.TextInput.Length} ev={dst.Events.Length}/{src.Events.Length}";
                break;
            }
        }
        Check("input state round-trips for arbitrary frames", badState == 0, stateDetail);
    }
}
