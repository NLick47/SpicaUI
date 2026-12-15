using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Spica.Abstractions;

namespace Spica.Runtime;

public sealed class UiProbe
{
    private static readonly string? DumpPath = Environment.GetEnvironmentVariable("SPICA_HIT_DUMP");

    public static bool Enabled => DumpPath is { Length: > 0 };

    private readonly struct HitEntry
    {
        public readonly int Id;
        public readonly Rect Rect;

        public HitEntry(int id, in Rect rect)
        {
            Id = id;
            Rect = rect;
        }
    }

    private readonly struct ScrollEntry
    {
        public readonly int Key;
        public readonly float Y, Max, Viewport, Content;

        public ScrollEntry(int key, float y, float max, float viewport, float content)
        {
            Key = key;
            Y = y;
            Max = max;
            Viewport = viewport;
            Content = content;
        }
    }

    private readonly struct TextEntry
    {
        public readonly Rect Rect;
        public readonly float Scale;
        public readonly bool Bold;
        public readonly string Text;
        public readonly float[] Widths;

        public TextEntry(in Rect rect, float scale, bool bold, string text, float[] widths)
        {
            Rect = rect;
            Scale = scale;
            Bold = bold;
            Text = text;
            Widths = widths;
        }
    }

    private List<HitEntry>? _hits;
    private List<ScrollEntry>? _scrolls;
    private List<TextEntry>? _texts;
    private bool _frameWarned;

    public void BeginFrame()
    {
        _hits?.Clear();
        _scrolls?.Clear();
        if (_texts is null) return;
        for (int i = 0; i < _texts.Count; i++) _texts[i] = default;
        _texts.Clear();
    }

    public void Hit(int id, in Rect r)
    {
        if (!Enabled) return;
        (_hits ??= new List<HitEntry>(512)).Add(new HitEntry(id, in r));
    }

    public void Scroll(int key, float y, float max, float viewport, float content)
    {
        if (!Enabled) return;
        (_scrolls ??= new List<ScrollEntry>(8)).Add(new ScrollEntry(key, y, max, viewport, content));
    }

    public void Text(ReadOnlySpan<char> text, in Rect r, float scale, bool bold,
        ReadOnlySpan<TextLayout.Line> lines, int lineCount)
    {
        if (!Enabled) return;
        var widths = new float[lineCount];
        for (int i = 0; i < lineCount; i++) widths[i] = lines[i].Width;
        (_texts ??= new List<TextEntry>(256)).Add(new TextEntry(in r, scale, bold, text.ToString(), widths));
    }

    public void Dump()
    {
        if (DumpPath is null) return;
        try
        {
            var sb = new StringBuilder(1 << 16);
            sb.Append("# hits\n");
            if (_hits is not null)
            {
                _hits.Sort(static (a, b) =>
                {
                    int c = a.Id.CompareTo(b.Id);
                    if (c != 0) return c;
                    c = a.Rect.Y.CompareTo(b.Rect.Y);
                    if (c != 0) return c;
                    c = a.Rect.X.CompareTo(b.Rect.X);
                    if (c != 0) return c;
                    c = a.Rect.W.CompareTo(b.Rect.W);
                    return c != 0 ? c : a.Rect.H.CompareTo(b.Rect.H);
                });
                for (int i = 0; i < _hits.Count; i++)
                {
                    var h = _hits[i];
                    sb.Append(h.Id.ToString(CultureInfo.InvariantCulture)).Append(' ')
                        .Append(F(h.Rect.X)).Append(' ').Append(F(h.Rect.Y)).Append(' ')
                        .Append(F(h.Rect.W)).Append(' ').Append(F(h.Rect.H)).Append('\n');
                }
            }

            sb.Append("# scroll\n");
            if (_scrolls is not null)
            {
                _scrolls.Sort(static (a, b) => a.Key.CompareTo(b.Key));
                for (int i = 0; i < _scrolls.Count; i++)
                {
                    var s = _scrolls[i];
                    sb.Append(s.Key.ToString(CultureInfo.InvariantCulture))
                        .Append(" y=").Append(F(s.Y))
                        .Append(" max=").Append(F(s.Max))
                        .Append(" viewport=").Append(F(s.Viewport))
                        .Append(" content=").Append(F(s.Content)).Append('\n');
                }
            }

            sb.Append("# text\n");
            if (_texts is not null)
            {
                _texts.Sort(static (a, b) =>
                {
                    int c = a.Rect.Y.CompareTo(b.Rect.Y);
                    if (c != 0) return c;
                    c = a.Rect.X.CompareTo(b.Rect.X);
                    if (c != 0) return c;
                    c = a.Rect.W.CompareTo(b.Rect.W);
                    if (c != 0) return c;
                    c = a.Scale.CompareTo(b.Scale);
                    if (c != 0) return c;
                    c = a.Bold.CompareTo(b.Bold);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Text, b.Text);
                });
                for (int i = 0; i < _texts.Count; i++)
                {
                    var t = _texts[i];
                    sb.Append(F(t.Rect.X)).Append(' ').Append(F(t.Rect.Y)).Append(' ')
                        .Append(F(t.Rect.W)).Append(' ').Append(F(t.Rect.H))
                        .Append(" scale=").Append(F(t.Scale))
                        .Append(" bold=").Append(t.Bold ? '1' : '0')
                        .Append(" lines=").Append(t.Widths.Length.ToString(CultureInfo.InvariantCulture))
                        .Append(" widths=");
                    for (int k = 0; k < t.Widths.Length; k++)
                    {
                        if (k > 0) sb.Append(',');
                        sb.Append(F(t.Widths[k]));
                    }
                    sb.Append(' ').Append(Escape(t.Text)).Append('\n');
                }
            }

            File.WriteAllText(DumpPath, sb.ToString());
        }
        catch (Exception ex) when (!_frameWarned)
        {
            _frameWarned = true;
            Console.WriteLine($"[probe] 写 dump 失败: {ex.Message}");
        }
    }

    private static string F(float v) => v.ToString("F2", CultureInfo.InvariantCulture);

    private static string Escape(string s)
        => s.Replace("\r", "\\r").Replace("\n", "\\n");
}
