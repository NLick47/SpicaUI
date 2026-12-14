using System;
using System.Globalization;
using System.Text;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Hosting;

// 一帧的完整输入快照：录制、回放、动作脚本编译共用的唯一"帧状态"类型。
// 字段顺序变了旧 tape 就作废，所以只增不改（InputBits 有位序锁定测试）。
public struct InputState
{
    public double Time;
    public ulong Bits;
    public float MouseX;
    public float MouseY;
    public float WheelNotches;
    public float WheelPixelsX;
    public float WheelPixelsY;
    public int Mods;
    public string Text;
    public string Preedit;
    public int PreeditCursor;
    public Rect TextArea;
    public InputEvent[] Events;

    public static InputState Empty => new()
    {
        Text = "",
        Preedit = "",
        Events = Array.Empty<InputEvent>(),
    };

    public static InputState Capture(in InputSnapshot s, double now)
    {
        var state = Empty;
        state.Time = now;
        state.Bits = InputBits.Capture(s);
        state.MouseX = s.MouseX;
        state.MouseY = s.MouseY;
        state.WheelNotches = s.WheelNotches;
        state.WheelPixelsX = s.WheelPixelsX;
        state.WheelPixelsY = s.WheelPixelsY;
        state.Mods = (int)s.Modifiers;
        state.Text = s.TextInput.Length == 0 ? "" : s.TextInput.ToString();
        state.Preedit = s.Preedit.Length == 0 ? "" : s.Preedit.ToString();
        state.PreeditCursor = s.PreeditCursor;
        state.TextArea = s.TextInputArea;
        state.Events = s.Events.Length == 0 ? Array.Empty<InputEvent>() : s.Events.ToArray();
        return state;
    }

    // 覆盖到目标快照上。调用点必须在本帧 InputSnapshot.BeginFrame 之后，
    // 否则 pressed/released 会被清掉。
    public void ApplyTo(InputSnapshot input)
    {
        input.MouseX = MouseX;
        input.MouseY = MouseY;
        input.WheelNotches = WheelNotches;
        input.WheelPixelsX = WheelPixelsX;
        input.WheelPixelsY = WheelPixelsY;
        input.Modifiers = (KeyModifiers)Mods;
        InputBits.Apply(input, Bits);
        input.TextInputArea = TextArea;
        input.RestoreText(Text, Preedit, PreeditCursor);
        for (int i = 0; i < Events.Length; i++) input.Push(Events[i]);
    }

    // 写成一行：只写和上一帧不同的字段。
    public void WriteTo(StringBuilder sb, long frame, in InputState prev, bool hasPrev)
    {
        sb.Clear();
        sb.Append("f=").Append(frame.ToString(CultureInfo.InvariantCulture));

        if (!hasPrev || Time != prev.Time) Append(sb, "t", Time.ToString("R", CultureInfo.InvariantCulture));
        if (!hasPrev || Bits != prev.Bits) Append(sb, "b", "0x" + Bits.ToString("X", CultureInfo.InvariantCulture));
        if (!hasPrev || MouseX != prev.MouseX) Append(sb, "mx", F(MouseX));
        if (!hasPrev || MouseY != prev.MouseY) Append(sb, "my", F(MouseY));
        if (!hasPrev || WheelNotches != prev.WheelNotches) Append(sb, "wn", F(WheelNotches));
        if (!hasPrev || WheelPixelsX != prev.WheelPixelsX) Append(sb, "px", F(WheelPixelsX));
        if (!hasPrev || WheelPixelsY != prev.WheelPixelsY) Append(sb, "py", F(WheelPixelsY));
        if (!hasPrev || Mods != prev.Mods) Append(sb, "mods", Mods.ToString(CultureInfo.InvariantCulture));
        if (!hasPrev || !string.Equals(Text, prev.Text, StringComparison.Ordinal))
            Append(sb, "txt", Escape(Text));
        if (!hasPrev || !string.Equals(Preedit, prev.Preedit, StringComparison.Ordinal))
            Append(sb, "pre", Escape(Preedit));
        if (!hasPrev || PreeditCursor != prev.PreeditCursor)
            Append(sb, "pc", PreeditCursor.ToString(CultureInfo.InvariantCulture));
        if (!hasPrev || !TextArea.Equals(prev.TextArea))
            Append(sb, "ta", $"{F(TextArea.X)},{F(TextArea.Y)},{F(TextArea.W)},{F(TextArea.H)}");

        bool hadEvents = hasPrev && prev.Events.Length > 0;
        if (Events.Length > 0 || hadEvents) Append(sb, "ev", EventsToText(Events));
    }

    internal void ReadField(string key, string value)
    {
        switch (key)
        {
            case "t": Time = double.Parse(value, CultureInfo.InvariantCulture); break;
            case "b": Bits = ulong.Parse(value.StartsWith("0x", StringComparison.Ordinal) ? value.AsSpan(2) : value.AsSpan(),
                NumberStyles.HexNumber, CultureInfo.InvariantCulture); break;
            case "mx": MouseX = float.Parse(value, CultureInfo.InvariantCulture); break;
            case "my": MouseY = float.Parse(value, CultureInfo.InvariantCulture); break;
            case "wn": WheelNotches = float.Parse(value, CultureInfo.InvariantCulture); break;
            case "px": WheelPixelsX = float.Parse(value, CultureInfo.InvariantCulture); break;
            case "py": WheelPixelsY = float.Parse(value, CultureInfo.InvariantCulture); break;
            case "mods": Mods = int.Parse(value, CultureInfo.InvariantCulture); break;
            case "txt": Text = Unescape(value); break;
            case "pre": Preedit = Unescape(value); break;
            case "pc": PreeditCursor = int.Parse(value, CultureInfo.InvariantCulture); break;
            case "ta": TextArea = ParseRect(value); break;
            case "ev": Events = ParseEvents(value); break;
            default: throw new FormatException($"未知字段：{key}");
        }
    }

    private static string EventsToText(InputEvent[] events)
    {
        if (events.Length == 0) return "";
        var sb = new StringBuilder(64);
        for (int i = 0; i < events.Length; i++)
        {
            if (i > 0) sb.Append(';');
            var e = events[i];
            sb.Append((int)e.Kind).Append(',').Append((int)e.Key).Append(',').Append((int)e.Modifiers).Append(',')
                .Append(e.Repeat ? '1' : '0').Append(',').Append((int)e.Button).Append(',').Append(e.Clicks).Append(',')
                .Append(F(e.X)).Append(',').Append(F(e.Y)).Append(',')
                .Append(F(e.WheelX)).Append(',').Append(F(e.WheelY)).Append(',')
                .Append(e.TextStart).Append(',').Append(e.TextLength);
        }
        return sb.ToString();
    }

    private static InputEvent[] ParseEvents(string value)
    {
        if (value.Length == 0) return Array.Empty<InputEvent>();
        string[] items = value.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var events = new InputEvent[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            string[] f = items[i].Split(',');
            if (f.Length != 12) throw new FormatException($"ev 需要 12 个字段：{items[i]}");
            events[i] = Build(
                int.Parse(f[0], CultureInfo.InvariantCulture),
                int.Parse(f[1], CultureInfo.InvariantCulture),
                int.Parse(f[2], CultureInfo.InvariantCulture),
                int.Parse(f[3], CultureInfo.InvariantCulture) != 0,
                int.Parse(f[4], CultureInfo.InvariantCulture),
                int.Parse(f[5], CultureInfo.InvariantCulture),
                float.Parse(f[6], CultureInfo.InvariantCulture),
                float.Parse(f[7], CultureInfo.InvariantCulture),
                float.Parse(f[8], CultureInfo.InvariantCulture),
                float.Parse(f[9], CultureInfo.InvariantCulture),
                int.Parse(f[10], CultureInfo.InvariantCulture),
                int.Parse(f[11], CultureInfo.InvariantCulture));
        }
        return events;
    }

    internal static InputEvent Build(int kind, int key, int mods, bool repeat, int button,
        int clicks, float x, float y, float wx, float wy, int ts, int tl)
        => kind switch
        {
            0 => InputEvent.KeyDown((KeyCode)key, (KeyModifiers)mods, repeat),
            1 => InputEvent.KeyUp((KeyCode)key, (KeyModifiers)mods),
            2 => InputEvent.PointerMove(x, y, (KeyModifiers)mods),
            3 => InputEvent.PointerDown(x, y, (MouseButton)button, clicks, (KeyModifiers)mods),
            4 => InputEvent.PointerUp(x, y, (MouseButton)button, (KeyModifiers)mods),
            5 => InputEvent.Wheel(x, y, wx, wy, (KeyModifiers)mods),
            6 => InputEvent.Text(ts, tl),
            7 => InputEvent.Preedit(ts, tl),
            _ => default,
        };

    private static Rect ParseRect(string value)
    {
        string[] f = value.Split(',');
        if (f.Length != 4) throw new FormatException($"ta 需要 4 个数值：{value}");
        return new Rect(
            float.Parse(f[0], CultureInfo.InvariantCulture),
            float.Parse(f[1], CultureInfo.InvariantCulture),
            float.Parse(f[2], CultureInfo.InvariantCulture),
            float.Parse(f[3], CultureInfo.InvariantCulture));
    }

    private static void Append(StringBuilder sb, string key, string value)
        => sb.Append(' ').Append(key).Append('=').Append(value);

    // 浮点用往返格式：时间差一点点，弹簧/逐字高亮跑几十帧后就能看出来。
    private static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);

    // 文本里可能出现空格、分号、等号（搜索词）：只转义这几种，中文保持原样可读。
    public static string Escape(string s)
    {
        if (s.Length == 0) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            switch (c)
            {
                case '%': sb.Append("%25"); break;
                case ' ': sb.Append("%20"); break;
                case ';': sb.Append("%3B"); break;
                case '=': sb.Append("%3D"); break;
                case '#': sb.Append("%23"); break;
                case '\r': sb.Append("%0D"); break;
                case '\n': sb.Append("%0A"); break;
                case '\t': sb.Append("%09"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    public static string Unescape(string s)
    {
        if (s.IndexOf('%') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '%' && i + 2 < s.Length
                && byte.TryParse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                sb.Append((char)b);
                i += 2;
                continue;
            }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }
}
