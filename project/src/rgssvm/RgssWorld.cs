using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UniversalRPG.Rgss;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

/// <summary>Audio requests a game makes; the host decides how to play them.</summary>
public interface IRgssAudio
{
    void Play(string kind, string name, int volume, int pitch, int position);
    void Stop(string kind, int fadeMs = 0);
    void Fade(string kind, int ms);
}

public sealed class NullAudio : IRgssAudio
{
    public readonly List<string> Log = new();
    public void Play(string kind, string name, int volume, int pitch, int position) => Log.Add($"{kind}.play {name} {volume} {pitch} {position}");
    public void Stop(string kind, int fadeMs = 0) => Log.Add($"{kind}.stop");
    public void Fade(string kind, int ms) => Log.Add($"{kind}.fade {ms}");
}

/// <summary>Thrown inside the worker when the game asks to leave (exit, rgss_stop, window close).</summary>
public sealed class RgssQuitException : Exception { public RgssQuitException() : base("The game ended.") { } }

/// <summary>Everything one running RGSS game owns: its objects, screen state, files and input.</summary>
public sealed class RgssWorld
{
    public RgssGen Gen;
    public int Width, Height;
    public IRgssFiles Files;
    public RgssInputState Input;
    public IRgssAudio Audio = new NullAudio();
    public readonly List<Drawable> Drawables = new();
    public int NextId = 1;
    public int FrameCount;
    public int FrameRate;
    public int Brightness = 255;
    public Surface? Frozen;               // set by Graphics.freeze
    public Surface? TransitionMask;
    public int TransitionVague = 40;
    public string Title = "";
    public Interp It = null!;
    public CancellationToken Cancel;
    public int MaxDrawables = 20000;
    public int PresentedFrames;
    public FontData FontDefaults = new();
    /// <summary>Called on the worker thread with each finished frame; may block until the host wants the next one.</summary>
    public Action<Surface>? Present;
    public Surface? LastFrame;
    /// <summary>print/p/msgbox: the real RGSS shows a dialog; the host decides what to do with the text.</summary>
    public Action<string>? OnMessage;
    public readonly List<string> MessageLog = new();
    public void Message(string text)
    {
        lock (MessageLog) { if (MessageLog.Count < 200) MessageLog.Add(text); }
        OnMessage?.Invoke(text);
    }

    public RgssWorld(RgssGen gen, IRgssFiles files, string? inputGeneration = null)
    {
        Gen = gen; Files = files;
        Width = gen == RgssGen.Xp ? 640 : 544; Height = gen == RgssGen.Xp ? 480 : 416;
        FrameRate = gen == RgssGen.Xp ? 40 : 60;
        Input = new RgssInputState(inputGeneration ?? (gen == RgssGen.Xp ? "xp" : gen == RgssGen.Vx ? "vx" : "vx-ace"));
    }

    public T Register<T>(T d) where T : Drawable
    {
        if (Drawables.Count >= MaxDrawables) throw new InvalidOperationException("Too many graphic objects.");
        d.Id = NextId++; Drawables.Add(d); return d;
    }

    public void Remove(Drawable d) { d.Disposed = true; Drawables.Remove(d); }

    /// <summary>Compose the current scene and hand the frame to the host.</summary>
    public void UpdateFrame()
    {
        Cancel.ThrowIfCancellationRequested();
        FrameCount++;
        AdvanceEffects();
        var frame = Frozen != null && TransitionFrames == 0 ? Frozen.Copy() : RgssCompositor.Compose(this);
        if (TransitionFrames > 0 && Frozen != null)
        {
            ApplyTransition(frame);
            if (++TransitionStep >= TransitionFrames) { TransitionFrames = 0; Frozen = null; TransitionMask = null; }
        }
        ApplyBrightness(frame);
        LastFrame = frame; PresentedFrames++;
        Present?.Invoke(frame);
        Cancel.ThrowIfCancellationRequested();
    }

    private void AdvanceEffects()
    {
        foreach (var d in Drawables.ToList())
        {
            switch (d)
            {
                case SpriteData s: if (s.FlashDuration > 0) { s.FlashCount++; if (s.FlashCount >= s.FlashDuration) { s.FlashColor = null; s.FlashDuration = 0; } } s.WavePhase += s.WaveSpeed / 100.0; break;
                case ViewportData v: if (v.FlashDuration > 0) { v.FlashCount++; if (v.FlashCount >= v.FlashDuration) { v.FlashColor = null; v.FlashDuration = 0; } } break;
            }
        }
    }

    public int TransitionFrames, TransitionStep;

    private void ApplyTransition(Surface frame)
    {
        var t = (double)(TransitionStep + 1) / TransitionFrames; var old = Frozen!;
        if (old.W != frame.W || old.H != frame.H) return;
        if (TransitionMask == null)
        {
            var keep = (int)Math.Round(t * 255);
            for (var o = 0; o < frame.P.Length; o += 4)
            {   // new frame fades in over the frozen one
                var a = frame.P[o + 3] * keep / 255;
                var oa = old.P[o + 3];
                frame.P[o] = (byte)((frame.P[o] * keep + old.P[o] * (255 - keep)) / 255); frame.P[o + 1] = (byte)((frame.P[o + 1] * keep + old.P[o + 1] * (255 - keep)) / 255); frame.P[o + 2] = (byte)((frame.P[o + 2] * keep + old.P[o + 2] * (255 - keep)) / 255);
                frame.P[o + 3] = 255;
            }
            return;
        }
        var m = TransitionMask; var vague = Math.Max(1, TransitionVague); var thr = t * (255 + vague);
        for (var y = 0; y < frame.H; y++)
            for (var x = 0; x < frame.W; x++)
            {
                var mo = ((y * m.H / frame.H) * m.W + (x * m.W / frame.W)) * 4; var g = (m.P[mo] + m.P[mo + 1] + m.P[mo + 2]) / 3.0;
                var k = Math.Clamp((thr - g) / vague, 0, 1); var o = (y * frame.W + x) * 4;
                for (var c = 0; c < 3; c++) frame.P[o + c] = (byte)Math.Round(frame.P[o + c] * k + old.P[o + c] * (1 - k));
                frame.P[o + 3] = 255;
            }
    }

    private void ApplyBrightness(Surface frame)
    {
        if (Brightness >= 255) return;
        var k = Math.Max(0, Brightness) / 255.0;
        for (var o = 0; o < frame.P.Length; o += 4) { frame.P[o] = (byte)(frame.P[o] * k); frame.P[o + 1] = (byte)(frame.P[o + 1] * k); frame.P[o + 2] = (byte)(frame.P[o + 2] * k); }
    }

    /// <summary>Loads a Graphics/... image by name, trying the usual extensions.</summary>
    public Surface LoadImage(string name)
    {
        foreach (var ext in new[] { "", ".png", ".jpg", ".bmp" })
        {
            var bytes = Files.Read(name + ext);
            if (bytes == null) continue;
            return DecodeImage(bytes, name);
        }
        throw new RubyError(It.MakeException(It.ENOENTClass, "No such file or directory - " + name));
    }

    public static Surface DecodeImage(byte[] bytes, string name)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 'P')
        {
            var png = new RgssPngImage(bytes, CancellationToken.None);
            var s = new Surface(png.Width, png.Height);
            var buf = new UniversalRPG.Rm2k.Rendering.Rm2kPixelBuffer(png.Width, png.Height);
            png.DecodeInto(buf, CancellationToken.None);
            Array.Copy(buf.Pixels, s.P, s.P.Length);
            return s;
        }
        if (bytes.Length > 30 && bytes[0] == 'B' && bytes[1] == 'M') return DecodeBmp(bytes);
        if (bytes.Length > 4 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            // JPEG (not an RGSS format, but games ship title pictures and backgrounds as .jpg)
            var g = new Godot.Image();
            if (g.LoadJpgFromBuffer(bytes) != Godot.Error.Ok) throw new InvalidOperationException("The JPEG could not be decoded: " + name);
            g.Convert(Godot.Image.Format.Rgba8);
            var js = new Surface(g.GetWidth(), g.GetHeight());
            var data = g.GetData();
            Array.Copy(data, js.P, Math.Min(data.Length, js.P.Length));
            return js;
        }
        throw new InvalidOperationException("Unsupported image format: " + name);
    }

    private static Surface DecodeBmp(byte[] b)
    {
        var off = BitConverter.ToInt32(b, 10); var w = BitConverter.ToInt32(b, 18); var h = BitConverter.ToInt32(b, 22); var bpp = BitConverter.ToInt16(b, 28); var comp = BitConverter.ToInt32(b, 30);
        var flip = h > 0; h = Math.Abs(h);
        if (comp != 0 || (bpp != 24 && bpp != 32 && bpp != 8)) throw new InvalidOperationException("Unsupported BMP format.");
        var s = new Surface(w, h);
        var pal = bpp == 8 ? 14 + BitConverter.ToInt32(b, 14) : 0; var stride = ((w * bpp + 31) / 32) * 4;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var row = flip ? h - 1 - y : y; var o = (y * w + x) * 4;
                if (bpp == 8) { var idx = b[off + row * stride + x]; s.P[o] = b[pal + idx * 4 + 2]; s.P[o + 1] = b[pal + idx * 4 + 1]; s.P[o + 2] = b[pal + idx * 4]; s.P[o + 3] = 255; }
                else { var i = off + row * stride + x * (bpp / 8); s.P[o] = b[i + 2]; s.P[o + 1] = b[i + 1]; s.P[o + 2] = b[i]; s.P[o + 3] = bpp == 32 ? b[i + 3] : (byte)255; }
            }
        return s;
    }
}
