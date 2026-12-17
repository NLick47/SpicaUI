using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Render;

namespace Spica.Tests;

internal static partial class Program
{
    private sealed class OverlayBackend : IRenderBackend
    {
        public readonly List<nint> Created = new();
        public readonly List<(nint Handle, byte[] Bytes)> Uploads = new();
        public readonly List<(nint Handle, Vertex[] Vertices, int[] Indices)> Draws = new();
        public bool ProvidePixels = true;
        public int Destroyed;

        public BackendCaps Caps => BackendCaps.Standard;
        public string Name => "overlay";
        public string? LastError => null;
        public bool SupportsStencil => false;
        public bool SupportsShaderBlur => false;

        public TextureHandle CreateTexture(int width, int height, bool renderTarget = false)
        {
            nint handle = Created.Count + 1;
            Created.Add(handle);
            return new TextureHandle(handle);
        }

        public void DestroyTexture(TextureHandle texture) => Destroyed++;

        public void UpdateTexture(TextureHandle texture, int x, int y, int width, int height,
            ReadOnlySpan<byte> pixels, int pitch)
        {
            if (x != 0 || y != 0 || width != height) return;
            var copy = new byte[width * height * 4];
            for (int row = 0; row < height; row++)
                pixels.Slice(row * pitch, width * 4).CopyTo(copy.AsSpan(row * width * 4));
            Uploads.Add((texture.Value, copy));
        }

        public bool DrawGeometry(TextureHandle texture, ReadOnlySpan<Vertex> vertices,
            ReadOnlySpan<int> indices, Rect? clip)
        {
            Draws.Add((texture.Value, vertices.ToArray(), indices.ToArray()));
            return true;
        }

        public void BeginFrame(in Color clear) { }
        public void EndFrame() { }

        public bool ReadPixels(in Rect rect, Span<byte> pixels, out int width, out int height)
        {
            if (!ProvidePixels || pixels.Length < 16)
            {
                width = 0;
                height = 0;
                return false;
            }
            ReadOnlySpan<byte> bgra =
            [
                10, 20, 30, 40, 50, 60, 70, 80,
                90, 100, 110, 120, 130, 140, 150, 160,
            ];
            bgra.CopyTo(pixels);
            width = 2;
            height = 2;
            return true;
        }

        public bool Capture(string path, int width, int height) => false;
        public void Dispose() { }
    }

    private static void FrameSnapshotChecks()
    {
        Console.WriteLine("[Infra/frame snapshot]");

        var backend = new OverlayBackend();
        var viewport = new Rect(0f, 0f, 400f, 300f);
        using var snapshot = new FrameSnapshot();
        Check("capture succeeds", snapshot.Capture(backend, viewport, 2, 2));
        Check("capture exposes texture and size",
            snapshot.Valid && snapshot.Width == 2 && snapshot.Height == 2 && !snapshot.Texture.IsNull);

        byte[]? uploaded = null;
        foreach (var u in backend.Uploads)
            if (u.Handle == snapshot.Texture.Value) uploaded = u.Bytes;
        Check("snapshot pixels rotated BGRA to ABGR", uploaded is not null
            && uploaded.Length == 16
            && uploaded[0] == 40 && uploaded[1] == 10 && uploaded[2] == 20 && uploaded[3] == 30
            && uploaded[12] == 160 && uploaded[13] == 130 && uploaded[14] == 140 && uploaded[15] == 150,
            uploaded is null ? "no upload" : Convert.ToHexString(uploaded));

        nint firstTexture = snapshot.Texture.Value;
        int uploadsBefore = backend.Uploads.Count;
        Check("recapture reuses texture",
            snapshot.Capture(backend, viewport, 2, 2)
            && snapshot.Texture.Value == firstTexture && backend.Uploads.Count == uploadsBefore + 1);

        snapshot.Release();
        Check("release destroys texture and invalidates",
            !snapshot.Valid && snapshot.Width == 0 && backend.Destroyed == 1);
        Check("recapture after release creates new texture",
            snapshot.Capture(backend, viewport, 2, 2)
            && snapshot.Valid && snapshot.Texture.Value != firstTexture && backend.Created.Count == 2);

        using var bad = new FrameSnapshot();
        Check("rejects empty viewport or pixel sizes",
            !bad.Capture(backend, new Rect(0f, 0f, 0f, 300f), 2, 2)
            && !bad.Capture(backend, viewport, 0, 2)
            && !bad.Capture(backend, viewport, 2, 0)
            && !bad.Valid);

        backend.ProvidePixels = false;
        using var failed = new FrameSnapshot();
        Check("failed readback does not activate",
            !failed.Capture(backend, viewport, 2, 2) && !failed.Valid);
        backend.ProvidePixels = true;

        using var renderer = new GeometryRenderer(backend, 512, 1f);
        Vertex[] verts =
        [
            new Vertex { X = 0f, Y = 0f, R = 1f, G = 1f, B = 1f, A = 1f, U = 0f, V = 0f },
            new Vertex { X = 10f, Y = 0f, R = 1f, G = 1f, B = 1f, A = 1f, U = 1f, V = 0f },
            new Vertex { X = 10f, Y = 10f, R = 1f, G = 1f, B = 1f, A = 1f, U = 1f, V = 1f },
            new Vertex { X = 0f, Y = 10f, R = 1f, G = 1f, B = 1f, A = 1f, U = 0f, V = 1f },
        ];
        int[] indices = { 0, 1, 2, 0, 2, 3 };
        int drawsBefore = backend.Draws.Count;
        bool ok = renderer.SubmitOverlay(renderer.Atlas.Texture, verts, indices);
        Check("renderer submits overlay geometry",
            ok && backend.Draws.Count == drawsBefore + 1
            && backend.Draws[^1].Vertices.Length == 4
            && backend.Draws[^1].Indices.Length == 6
            && renderer.DrawCallsThisFrame == 1);

        int drawsAfter = backend.Draws.Count;
        Check("empty overlay does nothing",
            renderer.SubmitOverlay(renderer.Atlas.Texture, ReadOnlySpan<Vertex>.Empty, ReadOnlySpan<int>.Empty)
            && backend.Draws.Count == drawsAfter);
    }
}
