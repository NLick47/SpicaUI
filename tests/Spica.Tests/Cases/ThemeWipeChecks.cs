using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Render;
using Spica.Runtime;

namespace Spica.Tests;

internal static partial class Program
{
    private sealed class WipeBackend : IRenderBackend
    {
        public readonly List<nint> Created = new();
        public readonly List<(nint Handle, byte[] Bytes)> Uploads = new();
        public readonly List<(nint Handle, Vertex[] Vertices, int[] Indices)> Draws = new();
        public bool ProvidePixels = true;
        public int Destroyed;

        public BackendCaps Caps => BackendCaps.Standard;
        public string Name => "wipe";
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

    private static void ThemeWipeChecks()
    {
        Console.WriteLine("[Infra/theme wipe]");

        var ctx = new UiContext();
        ctx.BeginFrame(0, 400f, 300f);
        ctx.AnimationsEnabled = false;
        ctx.RequestThemeWipe(0.4f);
        Check("request ignored when animations disabled", !ctx.TryTakeThemeWipeRequest(out _, out _));

        ctx.AnimationsEnabled = true;
        ctx.RequestThemeWipe(0.4f, ThemeWipeDirection.BottomLeftToTopRight);
        bool taken = ctx.TryTakeThemeWipeRequest(out float seconds, out ThemeWipeDirection direction);
        Check("request captured with duration and direction", taken
            && MathF.Abs(seconds - 0.4f) < 0.0001f
            && direction == ThemeWipeDirection.BottomLeftToTopRight);
        Check("request consumed once", !ctx.TryTakeThemeWipeRequest(out _, out _));

        ctx.RequestThemeWipe();
        ctx.BeginFrame(0.016, 400f, 300f);
        Check("unconsumed request cleared on next frame", !ctx.TryTakeThemeWipeRequest(out _, out _));

        Check("wipe curve reaches middle and holds",
            ThemeWipe.Progress(0f) == 0f && ThemeWipe.Progress(1f) == 1f
            && MathF.Abs(ThemeWipe.Progress(0.34f) - 0.5f) < 0.0001f
            && MathF.Abs(ThemeWipe.Progress(0.4f) - 0.5f) < 0.0001f
            && MathF.Abs(ThemeWipe.Progress(0.47f) - 0.5f) < 0.0001f);
        Check("wipe curve accelerates after hold",
            ThemeWipe.Progress(0.8f) - ThemeWipe.Progress(0.7f)
            > ThemeWipe.Progress(0.55f) - ThemeWipe.Progress(0.48f));

        var backend = new WipeBackend();
        using var renderer = new GeometryRenderer(backend, 512, 1f);
        using var wipe = new ThemeWipe();

        var viewport = new Rect(0f, 0f, 400f, 300f);
        Check("capture succeeds", wipe.Capture(backend, viewport, 2, 2, 10.0, 0.5f));
        Check("capture activates wipe", wipe.Active && Math.Abs(wipe.EndAt - 10.5) < 0.0001);
        nint snapshot = backend.Created[^1];
        byte[]? uploaded = null;
        foreach (var u in backend.Uploads)
            if (u.Handle == snapshot) uploaded = u.Bytes;
        Check("snapshot pixels rotated BGRA to ABGR", uploaded is not null
            && uploaded.Length == 16
            && uploaded[0] == 40 && uploaded[1] == 10 && uploaded[2] == 20 && uploaded[3] == 30
            && uploaded[12] == 160 && uploaded[13] == 130 && uploaded[14] == 140 && uploaded[15] == 150,
            uploaded is null ? "no upload" : Convert.ToHexString(uploaded));

        ctx.BeginFrame(10.0, 400f, 300f);
        var ui = new Ui(ctx);
        renderer.Submit(ui);
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 10.0);
        Check("progress 0 draws snapshot and scanline", backend.Draws.Count == 2);
        if (backend.Draws.Count == 2)
        {
            var (tex, verts, indices) = backend.Draws[0];
            bool full = verts.Length == 4 && indices.Length == 6;
            bool inView = true, uvOk = true;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].X < -0.01f || verts[i].X > 400.01f || verts[i].Y < -0.01f || verts[i].Y > 300.01f)
                    inView = false;
                if (verts[i].U < 0f || verts[i].U > 1f || verts[i].V < 0f || verts[i].V > 1f)
                    uvOk = false;
            }
            Check("old scene covers whole viewport at start", tex == snapshot && full && inView && uvOk);
            Check("scanline uses atlas with four bands", backend.Draws[1].Vertices.Length == 16
                && backend.Draws[1].Indices.Length == 24);
        }

        backend.Draws.Clear();
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 10.25);
        float s = ThemeWipe.Progress(0.5f) * 700f;
        Check("mid wipe still draws", backend.Draws.Count == 2);
        if (backend.Draws.Count == 2)
        {
            var verts = backend.Draws[0].Vertices;
            bool clipped = verts.Length >= 3;
            bool onRightSide = true;
            float min = float.MaxValue;
            foreach (var v in verts)
            {
                float sum = v.X + v.Y;
                if (sum < s - 0.05f) onRightSide = false;
                if (sum < min) min = sum;
            }
            Check("top-left wipe clips old scene to unswept half-plane",
                clipped && onRightSide && MathF.Abs(min - s) < 0.05f,
                $"verts={verts.Length} min={min:F2} s={s:F2}");
        }

        Check("bottom-left start captures", wipe.Capture(backend, viewport, 2, 2, 20.0, 0.5f,
            ThemeWipeDirection.BottomLeftToTopRight) && wipe.Active);
        backend.Draws.Clear();
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 20.25);
        Check("bottom-left wipe keeps top-right unswept",
            backend.Draws.Count == 2 && ClippedTo(backend.Draws[0].Vertices, 1f, -1f, 300f, s));

        Check("bottom-right start captures", wipe.Capture(backend, viewport, 2, 2, 30.0, 0.5f,
            ThemeWipeDirection.BottomRightToTopLeft) && wipe.Active);
        backend.Draws.Clear();
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 30.25);
        Check("bottom-right wipe keeps top-left unswept",
            backend.Draws.Count == 2 && ClippedTo(backend.Draws[0].Vertices, -1f, -1f, 700f, s));

        Check("top-right start captures", wipe.Capture(backend, viewport, 2, 2, 40.0, 0.5f,
            ThemeWipeDirection.TopRightToBottomLeft) && wipe.Active);
        backend.Draws.Clear();
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 40.25);
        Check("top-right wipe keeps bottom-left unswept",
            backend.Draws.Count == 2 && ClippedTo(backend.Draws[0].Vertices, -1f, 1f, 400f, s));

        Check("final capture", wipe.Capture(backend, viewport, 2, 2, 50.0, 0.5f) && wipe.Active);
        backend.Draws.Clear();
        wipe.Draw(renderer, 400f, 300f, new Color(10, 132, 255), 50.6);
        Check("finished wipe deactivates and stops drawing", !wipe.Active && backend.Draws.Count == 0);
        Check("finished wipe releases snapshot texture", backend.Destroyed == 1);

        Check("recapture after finish succeeds", wipe.Capture(backend, viewport, 2, 2, 60.0, 0.5f)
            && backend.Created.Count == 3 && wipe.Active);
        int uploadsBefore = backend.Uploads.Count;
        Check("recapture reuses active snapshot texture", wipe.Capture(backend, viewport, 2, 2, 61.0, 0.5f)
            && backend.Created.Count == 3 && backend.Uploads.Count == uploadsBefore + 1);

        backend.ProvidePixels = false;
        wipe.Dispose();
        Check("dispose releases snapshot texture", backend.Destroyed == 2 && !wipe.Active);
        using var failed = new ThemeWipe();
        Check("failed readback does not activate", !failed.Capture(backend, viewport, 2, 2, 0.0, 0.5f)
            && !failed.Active);
    }

    private static bool ClippedTo(Vertex[] verts, float sx, float sy, float offset, float s)
    {
        if (verts.Length < 3) return false;
        float min = float.MaxValue;
        foreach (var v in verts)
        {
            float d = sx * v.X + sy * v.Y + offset;
            if (d < s - 0.05f) return false;
            if (d < min) min = d;
        }
        return MathF.Abs(min - s) < 0.05f;
    }
}
