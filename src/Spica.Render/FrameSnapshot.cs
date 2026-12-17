using System;
using System.Runtime.InteropServices;
using Spica.Abstractions;

namespace Spica.Render;

/// <summary>整帧过渡用的旧画面快照：抓取当前帧缓冲并上传为纹理，尺寸不变时复用纹理</summary>
public sealed class FrameSnapshot : IDisposable
{
    private IRenderBackend? _backend;
    private TextureHandle _texture;
    private int _width;
    private int _height;

    public TextureHandle Texture => _texture;

    public int Width => _width;

    public int Height => _height;

    public bool Valid => !_texture.IsNull;

    public bool Capture(IRenderBackend backend, in Rect viewport, int pixelWidth, int pixelHeight)
    {
        if (backend is null || viewport.W <= 0f || viewport.H <= 0f) return false;
        if (pixelWidth <= 0 || pixelHeight <= 0) return false;
        long capacity = (long)pixelWidth * pixelHeight * 4;
        if (capacity > int.MaxValue) return false;

        byte[] buffer = GC.AllocateUninitializedArray<byte>((int)capacity);
        if (!backend.ReadPixels(viewport, buffer, out int w, out int h)) return false;
        long length = (long)w * h * 4;
        if (length <= 0 || length > buffer.Length) return false;
        int bytes = (int)length;
        var span = buffer.AsSpan(0, bytes);

        // 读回来是 BGRA，纹理要 ABGR，32 位整像素循环右移一个字节
        var pixels = MemoryMarshal.Cast<byte, uint>(span);
        for (int i = 0; i < pixels.Length; i++)
        {
            uint v = pixels[i];
            pixels[i] = (v << 8) | (v >> 24);
        }

        if (_texture.IsNull || !ReferenceEquals(_backend, backend) || _width != w || _height != h)
        {
            Release();
            TextureHandle created = backend.CreateTexture(w, h);
            if (created.IsNull)
            {
                _width = 0;
                _height = 0;
                return false;
            }
            _texture = created;
            _width = w;
            _height = h;
        }
        backend.UpdateTexture(_texture, 0, 0, w, h, span, w * 4);
        _backend = backend;
        return true;
    }

    public void Release()
    {
        if (_backend is not null && !_texture.IsNull)
            _backend.DestroyTexture(_texture);
        _texture = TextureHandle.Null;
        _width = 0;
        _height = 0;
    }

    public void Dispose()
    {
        Release();
        _backend = null;
    }
}
