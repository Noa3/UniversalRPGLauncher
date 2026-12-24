using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniversalRPG.Rm2k.Presentation;
using UniversalRPG.Rm2k.Rendering;

namespace UniversalRPG.Plugins;

/// <summary>
/// Draws the pictures an event showed (Show Picture / Move Picture), which many RPG Maker 2000/2003
/// games use for their own menus, title cards and cut-scenes. Position, magnification and
/// transparency are applied; tint and effects of a picture are not.
/// </summary>
public sealed partial class Rm2kEngineRuntime
{
    private readonly Dictionary<string, (int W, int H, byte[] Rgba)?> _pictureCache = new(StringComparer.OrdinalIgnoreCase);
    private string _pictureSignature = "";

    /// <summary>Scheduler counters for diagnostics.</summary>
    public string SchedulerReport => $"events={_eventScheduler.EventCount} active={_eventScheduler.ActiveInterpreterCount} blocking={_eventScheduler.HasBlockingInterpreter} message={_eventScheduler.IsMessageActive} autostarted={_eventScheduler.AutoStartedCount} [{_eventScheduler.DescribeEvents()}]";

    private string PictureSignatureNow() => string.Join("|", Presentation.Pictures.Values.OrderBy(p => p.Id)
        .Select(p => $"{p.Id}:{p.Name}:{p.X}:{p.Y}:{p.Magnify}:{p.TopTransparency}"));

    private (int W, int H, byte[] Rgba)? LoadPicture(string pName, bool pTransparentColor)
    {
        var key = pName + (pTransparentColor ? "|t" : "|o");
        if (_pictureCache.TryGetValue(key, out var cached)) return cached;
        (int, int, byte[])? result = null;
        var root = ResolveGameDirectory();
        string? dir = null, file = null;
        foreach (var r in root == null ? Array.Empty<string>() : UniversalRPG.Rtp.Rm2kRtp.Roots(root))
        {
            dir = Directory.EnumerateDirectories(r).FirstOrDefault(d => Path.GetFileName(d).Equals("Picture", StringComparison.OrdinalIgnoreCase));
            if (dir == null) continue;
            file = Directory.EnumerateFiles(dir).FirstOrDefault(f =>
                Path.GetFileNameWithoutExtension(f).Equals(pName, StringComparison.OrdinalIgnoreCase)
                && Path.GetExtension(f).ToLowerInvariant() is ".png" or ".bmp");
            if (file != null) break;
        }
        if (dir != null)
        {
            if (file != null)
            {
                try
                {
                    if (Rm2kIndexedImage.TryLoad(file, out var img, out _))
                    {
                        var rgba = new byte[img.Width * img.Height * 4];
                        for (var i = 0; i < img.Indices.Length; i++)
                        {
                            var idx = img.Indices[i];
                            if (idx >= img.Palette.Length) continue;
                            var c = img.Palette[idx];
                            rgba[i * 4] = c[0]; rgba[i * 4 + 1] = c[1]; rgba[i * 4 + 2] = c[2];
                            rgba[i * 4 + 3] = pTransparentColor && idx == Rm2kIndexedImage.TransparentIndex ? (byte)0 : (byte)255;
                        }
                        result = (img.Width, img.Height, rgba);
                    }
                    else
                    {
                        var g = new Godot.Image();
                        if (g.Load(file) == Godot.Error.Ok)
                        {
                            g.Convert(Godot.Image.Format.Rgba8);
                            result = (g.GetWidth(), g.GetHeight(), g.GetData());
                        }
                    }
                }
                catch (Exception) { result = null; }
            }
            if (result == null) Simulation.AddDiagnostic($"RM2K picture '{pName}' could not be read from Picture/.");
        }
        _pictureCache[key] = result;
        return result;
    }

    private void PaintPictures(Rm2kPixelBuffer pFrame)
    {
        foreach (var pic in Presentation.Pictures.Values.OrderBy(p => p.Id))
        {
            if (string.IsNullOrEmpty(pic.Name)) continue;
            var loaded = LoadPicture(pic.Name, pic.UseTransparentColor);
            if (loaded == null) continue;
            var (w, h, rgba) = loaded.Value;
            var scale = Math.Max(1, pic.Magnify) / 100.0;
            var dw = (int)Math.Round(w * scale); var dh = (int)Math.Round(h * scale);
            var left = pic.X - dw / 2; var top = pic.Y - dh / 2;
            var opacity = Math.Clamp(100 - pic.TopTransparency, 0, 100) / 100.0;
            if (opacity <= 0) continue;
            for (var y = 0; y < dh; y++)
            {
                var ty = top + y; if (ty < 0 || ty >= pFrame.Height) continue;
                var sy = Math.Min(h - 1, (int)(y / scale));
                for (var x = 0; x < dw; x++)
                {
                    var tx = left + x; if (tx < 0 || tx >= pFrame.Width) continue;
                    var sx = Math.Min(w - 1, (int)(x / scale));
                    var s = (sy * w + sx) * 4;
                    var a = rgba[s + 3] / 255.0 * opacity;
                    if (a <= 0) continue;
                    var d = (ty * pFrame.Width + tx) * 4;
                    var px = pFrame.Pixels;
                    px[d] = (byte)(rgba[s] * a + px[d] * (1 - a));
                    px[d + 1] = (byte)(rgba[s + 1] * a + px[d + 1] * (1 - a));
                    px[d + 2] = (byte)(rgba[s + 2] * a + px[d + 2] * (1 - a));
                    px[d + 3] = 255;
                }
            }
        }
    }
}
