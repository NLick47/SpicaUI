using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Platform;

public interface IUiWindow : IDisposable
{
    [Obsolete("Host should own an IRenderBackend instead of reading NativeRenderer directly.")]
    nint Renderer { get; }
    int LogicalWidth { get; }
    int LogicalHeight { get; }
    int PixelWidth { get; }
    int PixelHeight { get; }
    float DpiScale { get; }

    float RefreshRate => 60f;

    float DisplayScale => DpiScale;
    double Now { get; }
    bool ShouldClose { get; set; }

    IWindowChrome Chrome => NullWindowChrome.Instance;

    void PumpEvents(InputSnapshot input);
    void SyncTextInput(in InputSnapshot input, bool anyFocused);
    void Delay(int ms);
    void SetTitle(string title);
}
