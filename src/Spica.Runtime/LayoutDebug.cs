using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class LayoutDebug
{
    private static readonly string? Setting = Environment.GetEnvironmentVariable("SPICA_LAYOUT");

    public static bool Enabled => Setting is { Length: > 0 };

    private readonly bool _console = Setting == "1";
    private readonly string? _path = Setting is { Length: > 0 } and not "1" ? Setting : null;
    private readonly List<NodeLine> _nodes = new(1024);
    private readonly StringBuilder _sb = new(1 << 14);
    private readonly HashSet<long> _reported = new();
    private bool _warned;

    private readonly struct NodeLine
    {
        public readonly long Key;
        public readonly float ConstraintW, ConstraintH;
        public readonly float W, H;
        public readonly bool Hit;
        public readonly bool Overflowed;
        public readonly double Ticks;

        public NodeLine(long key, float cw, float ch, float w, float h, bool hit, bool overflowed, double ticks)
        {
            Key = key;
            ConstraintW = cw;
            ConstraintH = ch;
            W = w;
            H = h;
            Hit = hit;
            Overflowed = overflowed;
            Ticks = ticks;
        }
    }

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public int MeasureNodes { get; private set; }
    public double Ticks { get; private set; }

    public bool Verify { get; set; } = Environment.GetEnvironmentVariable("SPICA_LAYOUT_VERIFY") is not null;

    public bool VerifyAll { get; set; }

    public int VerifyMismatches { get; private set; }

    public long TotalHits { get; private set; }
    public long TotalMisses { get; private set; }
    public long TotalMeasures { get; private set; }

    public bool ShouldVerify(long key, int frame)
    {
        if (VerifyAll) return true;
        if (!Verify) return false;
        ulong x = (ulong)key ^ (ulong)frame * 0x9E3779B97F4A7C15UL;
        x ^= x >> 33;
        x *= 0xff51afd7ed558ccdUL;
        x ^= x >> 33;
        return x % 100 == 0;
    }

    public void Mismatch(long key, float stored, float measured)
    {
        VerifyMismatches++;
        // 同一个节点不一致只报一次，总量照旧累计
        if (_reported.Count >= 256 || !_reported.Add(key)) return;
        Console.WriteLine($"[layout] 尺寸不一致 key={key:X16} cached={stored:F2} measured={measured:F2}（版本号漏写）");
    }

    public void BeginFrame()
    {
        TotalHits += Hits;
        TotalMisses += Misses;
        TotalMeasures += MeasureNodes;
        Hits = 0;
        Misses = 0;
        MeasureNodes = 0;
        Ticks = 0;
        _nodes.Clear();
    }

    public void Hit() => Hits++;

    public void Miss() => Misses++;

    public void Measure(double ticks)
    {
        MeasureNodes++;
        Ticks += ticks;
    }

    public void Node(long key, float constraintW, float constraintH, float w, float h,
        bool hit, bool overflowed, double ticks)
    {
        if (!Enabled) return;
        _nodes.Add(new NodeLine(key, constraintW, constraintH, w, h, hit, overflowed, ticks));
    }

    public void EndFrame()
    {
        if (!Enabled) return;
        var d = _nodes;
        if (_console)
        {
            Console.WriteLine($"[layout] frame H={Hits} M={Misses} measure={MeasureNodes} ticks={Ticks:F3} nodes={d.Count}");
            return;
        }
        if (_path is null) return;

        _sb.Clear();
        _sb.Append("# layout\n");
        for (int i = 0; i < d.Count; i++)
        {
            var n = d[i];
            _sb.Append(n.Key.ToString("X16", CultureInfo.InvariantCulture))
                .Append(n.Overflowed ? " ! " : "  ")
                .Append(F(n.ConstraintW)).Append('x').Append(F(n.ConstraintH))
                .Append(" -> ").Append(F(n.W)).Append('x').Append(F(n.H))
                .Append(n.Hit ? " hit" : " miss")
                .Append(' ').Append(n.Ticks.ToString("F3", CultureInfo.InvariantCulture)).Append("ms\n");
        }
        try
        {
            File.WriteAllText(_path, _sb.ToString());
        }
        catch (Exception ex) when (!_warned)
        {
            _warned = true;
            Console.WriteLine($"[layout] 写 dump 失败: {ex.Message}");
        }
    }

    public void DumpSummary()
    {
        if (!Enabled) return;
        long lookups = TotalHits + TotalMisses;
        double rate = lookups == 0 ? 1.0 : (double)TotalHits / lookups;
        Console.WriteLine($"[layout] total hit={TotalHits} miss={TotalMisses} measure={TotalMeasures} " +
                          $"hitRate={rate:P1} overflow={OverflowCount()}");
    }

    private int OverflowCount()
    {
        int n = 0;
        for (int i = 0; i < _nodes.Count; i++) if (_nodes[i].Overflowed) n++;
        return n;
    }

    private static string F(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
}
