using System.Runtime.InteropServices;

namespace Spica.Abstractions;

// SDL_Vertex 布局 32B，写错会采样错位
[StructLayout(LayoutKind.Sequential)]
public struct Vertex
{
    public float X;
    public float Y;
    public float R;
    public float G;
    public float B;
    public float A;
    public float U;
    public float V;
}
