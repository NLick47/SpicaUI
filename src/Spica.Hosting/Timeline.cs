using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Spica.Runtime;

namespace Spica.Hosting;

// 时间线：一段"按帧排列的输入"，录制带子和手写动作脚本编译出来的都是它。
// 只有一个产物类型，所以回放器只有一份，截图/结束的语义也只有一处。
public sealed class Timeline
{
    // 编译动作脚本时逐帧改状态：InputState 是结构体，必须 ref 才能改到那一帧。
    private delegate void FrameEdit(ref InputState state);

    private readonly List<InputState> _frames;

    private Timeline(string name, List<InputState> frames, string? shotPath, int shotFrame)
    {
        Name = name;
        _frames = frames;
        ShotPath = shotPath;
        ShotFrame = shotFrame;
    }

    public string Name { get; }

    public int Count => _frames.Count;

    // 动作脚本里 shot: 落在第几帧；-1 = 没有（录制带子由回放器落在最后一帧）。
    public int ShotFrame { get; }

    // 播到终点时要截的图；null = 不截。
    public string? ShotPath { get; }

    public InputState StateAt(int index) => _frames[index];

    // ─────────────────────────────────────────────────────────────
    // 来源一：手写的动作脚本（每行/每段一个动作，编译成帧）
    // ─────────────────────────────────────────────────────────────

    // 动作脚本的语义和旧实现逐帧对齐：
    //   wait:N   占 1 + N 帧（执行动作那帧也算一帧空帧）
    //   click    占 2 帧（按下帧、松开帧）
    //   down/up  各 1 帧
    //   其余     各 1 帧
    // 一次性的标志（pressed/released/滚轮/按键/文本/事件）只活一帧，
    // 持久的只有鼠标位置、LeftDown 这类按住状态——和 InputSnapshot.BeginFrame 的清空规则一致。
    public static Timeline CompileActions(string script)
    {
        var frames = new List<InputState>();
        InputState cur = InputState.Empty;
        string? shotPath = null;
        int shotFrame = -1;

        const ulong LeftDownBit = 1UL << InputBits.LeftDown;
        const ulong LeftPressedBit = 1UL << InputBits.LeftPressed;
        const ulong LeftReleasedBit = 1UL << InputBits.LeftReleased;
        const ulong RightDownBit = 1UL << InputBits.RightDown;
        const ulong RightPressedBit = 1UL << InputBits.RightPressed;

        // InputState 是结构体：编辑必须走 ref，否则改的是副本。
        void Emit(FrameEdit? edit = null)
        {
            var frame = cur;
            frame.Events = Array.Empty<InputEvent>();
            edit?.Invoke(ref frame);
            frames.Add(frame);
        }

        string[] steps = script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string step in steps)
        {
            int colon = step.IndexOf(':');
            string name = colon < 0 ? step : step[..colon];
            string arg = colon < 0 ? "" : step[(colon + 1)..];

            switch (name)
            {
                case "wait":
                {
                    int n = int.TryParse(arg, out int count) ? count : 1;
                    for (int i = 0; i <= n; i++) Emit();
                    break;
                }

                case "move":
                case "click":
                {
                    string[] xy = arg.Split(':');
                    if (xy.Length == 2
                        && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                        && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                    {
                        cur.MouseX = x;
                        cur.MouseY = y;
                    }
                    if (name == "click")
                    {
                        cur.Bits |= LeftDownBit;
                        Emit((ref InputState f) => f.Bits |= LeftPressedBit);
                        cur.Bits &= ~LeftDownBit;
                        Emit((ref InputState f) => f.Bits |= LeftReleasedBit);
                    }
                    else
                    {
                        Emit();
                    }
                    break;
                }

                case "down":
                    cur.Bits |= LeftDownBit;
                    Emit((ref InputState f) => f.Bits |= LeftPressedBit);
                    break;

                case "up":
                    cur.Bits &= ~LeftDownBit;
                    Emit((ref InputState f) => f.Bits |= LeftReleasedBit);
                    break;

                case "rdown":
                    cur.Bits |= RightDownBit;
                    Emit((ref InputState f) => f.Bits |= RightPressedBit);
                    break;

                case "rup":
                    cur.Bits &= ~RightDownBit;
                    Emit();
                    break;

                case "rclick":
                {
                    string[] xy = arg.Split(':');
                    if (xy.Length == 2
                        && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float rx)
                        && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float ry))
                    {
                        cur.MouseX = rx;
                        cur.MouseY = ry;
                    }
                    cur.Bits |= RightDownBit;
                    Emit((ref InputState f) => f.Bits |= RightPressedBit);
                    cur.Bits &= ~RightDownBit;
                    Emit();
                    break;
                }

                case "wheel":
                    if (float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float dy))
                        Emit((ref InputState f) => f.WheelNotches = dy);
                    else
                        Emit();
                    break;

                case "wheelx":
                    if (float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float dx))
                        Emit((ref InputState f) => f.WheelPixelsX = dx);
                    else
                        Emit();
                    break;

                case "wheelpx":
                    if (float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float py))
                        Emit((ref InputState f) => f.WheelPixelsY = py);
                    else
                        Emit();
                    break;

                case "key":
                    // 带主修饰键的字母：cmd+k 之类（只有按键事件里带修饰键，快照里没有）。
                    if (arg.StartsWith("cmd+", StringComparison.Ordinal) && arg.Length == 5 && arg[4] is >= 'a' and <= 'z')
                    {
                        int letter = arg[4] - 'a';
                        Emit((ref InputState f) =>
                        {
                            f.Bits |= 1UL << InputBits.PrimaryDown;
                            f.Events = [InputEvent.KeyDown(KeyCode.A + letter, KeyModifiers.Primary, false)];
                        });
                        break;
                    }
                    Emit((ref InputState f) =>
                    {
                        f.Bits |= arg switch
                        {
                            "left" => 1UL << InputBits.LeftPressedKey,
                            "right" => 1UL << InputBits.RightPressedKey,
                            "up" => 1UL << InputBits.UpPressedKey,
                            "down" => 1UL << InputBits.DownPressedKey,
                            "enter" => 1UL << InputBits.EnterPressed,
                            "space" => 1UL << InputBits.SpacePressed,
                            "tab" => 1UL << InputBits.TabPressed,
                            "backspace" => 1UL << InputBits.BackspacePressed,
                            "escape" => 1UL << InputBits.EscapePressed,
                            _ => 0UL,
                        };
                        f.Bits |= 1UL << InputBits.AnyKeyPressed;
                    });
                    break;

                case "type":
                    Emit((ref InputState f) =>
                    {
                        f.Text = arg;
                        f.Events = [InputEvent.Text(0, arg.Length)];
                    });
                    break;

                case "shot":
                    shotPath = arg;
                    shotFrame = frames.Count;
                    Emit();
                    break;

                default:
                    Emit();
                    break;
            }
        }

        return new Timeline("actions", frames, shotPath, shotFrame);
    }

    // ─────────────────────────────────────────────────────────────
    // 来源二：录制器写的 .tape（每行一帧，只写变化字段）
    // ─────────────────────────────────────────────────────────────

    public static bool TryLoad(string path, out Timeline? timeline, out string? error)
    {
        timeline = null;
        error = null;
        if (!File.Exists(path))
        {
            error = $"找不到 tape 文件：{path}";
            return false;
        }

        var frames = new List<InputState>();
        InputState current = InputState.Empty;

        int lineNo = 0;
        try
        {
            foreach (string raw in File.ReadLines(path))
            {
                lineNo++;
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;

                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!parts[0].StartsWith("f=", StringComparison.Ordinal))
                    throw new FormatException("每行都要以 f=<帧号> 开头");

                // 帧号必须连续从 0 开始：回放按"第几帧"对齐，缺帧会静默错位。
                long frame = long.Parse(parts[0].AsSpan(2), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (frame != frames.Count)
                    throw new FormatException($"帧号不连续：期望 {frames.Count}，实际 {frame}");

                for (int i = 1; i < parts.Length; i++)
                {
                    string token = parts[i];
                    int eq = token.IndexOf('=');
                    if (eq <= 0) throw new FormatException($"看不懂的字段：{token}");
                    current.ReadField(token[..eq], token[(eq + 1)..]);
                }

                frames.Add(current);
            }
        }
        catch (Exception ex)
        {
            error = $"解析 {Path.GetFileName(path)} 第 {lineNo} 行失败：{ex.Message}";
            return false;
        }

        if (frames.Count == 0)
        {
            error = "tape 里没有任何帧";
            return false;
        }

        timeline = new Timeline(Path.GetFileName(path), frames, null, -1);
        return true;
    }
}
