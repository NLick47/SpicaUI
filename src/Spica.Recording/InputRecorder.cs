using System;
using System.IO;
using System.Text;
using Spica.Hosting;
using Spica.Runtime;

namespace Spica.Recording;

// 输入录制器：把每帧最终生效的输入写成时间线的文本格式。
//
// 模块边界：序列化格式在 Spica.Hosting（InputState），这里只负责"何时写、写到哪"。
// 只有 Debug 产物引用本工程（见 Spica-Kg.csproj 的按配置引用），发布物里没有录制代码。
public sealed class InputRecorder : IInputSink, IDisposable
{
    private const int FlushEvery = 120;

    private readonly StreamWriter _writer;
    private readonly StringBuilder _line = new(256);
    private InputState _prev = InputState.Empty;
    private bool _hasPrev;
    private int _pending;
    private bool _finished;

    private InputRecorder(string path)
    {
        _writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = false,
        };
        _writer.WriteLine("# spica-tape 1");
        _writer.WriteLine("# 每行一帧，只写变化的字段；回放用 SPICA_PLAY=<本文件>");
    }

    public string Path { get; private init; } = "";

    // SPICA_RECORD=<文件> 时创建；路径的空目录会一并建出来。
    public static InputRecorder? TryCreate(string variable = "SPICA_RECORD")
    {
        string? path = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(path)) return null;

        try
        {
            string full = System.IO.Path.GetFullPath(path);
            string? dir = System.IO.Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var recorder = new InputRecorder(full) { Path = full };
            Console.WriteLine($"[record] 写入 {full}");
            return recorder;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[record] 无法写入 {path}：{ex.Message}");
            return null;
        }
    }

    public void Write(InputSnapshot input, long frame, double now)
    {
        if (_finished) return;
        var state = InputState.Capture(input, now);
        state.WriteTo(_line, frame, in _prev, _hasPrev);
        _writer.WriteLine(_line);
        _prev = state;
        _hasPrev = true;

        if (++_pending >= FlushEvery)
        {
            _writer.Flush();
            _pending = 0;
        }
    }

    public void Finish()
    {
        if (_finished) return;
        _finished = true;
        _writer.Flush();
        _writer.Dispose();
    }

    public void Dispose() => Finish();
}
