using System;
using System.Collections.Generic;
using Godot;
using UniversalRPG.RgssVm;

namespace UniversalRPG.App.Ui;

/// <summary>
/// RGSS text with real fonts, rasterised through Godot's TextServer into coverage masks.
/// Fonts come from the game's own <c>Fonts</c> folder (file name = font name), otherwise the bundled
/// Noto Sans CJK (SIL OFL 1.1, covers Latin with umlauts and Japanese). A character the chosen font lacks falls
/// back to the bundled font, and one that no font has is drawn as a box.
/// </summary>
public sealed class RgssGodotTextRenderer : IRgssTextRenderer
{
    public const string BundledFontPath = "res://assets/fonts/NotoSansCJKsc-Regular.otf";
    private const int MaxCachedFonts = 16;

    /// <summary>Per game, per thread: reads a file from the game (Fonts/&lt;name&gt;.ttf). Set by the runtime on the script thread.</summary>
    [ThreadStatic] public static Func<string, byte[]?>? GameFile;

    private readonly object _gate = new();
    private readonly Dictionary<string, FontFile?> _fonts = new();
    private FontFile? _bundled;
    private bool _bundledTried;
    public const string LatinFontPath = "res://assets/fonts/LiberationSans-Regular.ttf";
    private FontFile? _latin;
    private bool _latinTried;

    /// <summary>Arial-width Latin face: games lay their text out for Arial, and a wider face overflows their windows.</summary>
    private FontFile? Latin()
    {
        if (_latinTried) return _latin;
        _latinTried = true;
        try
        {
            using var f = Godot.FileAccess.Open(LatinFontPath, Godot.FileAccess.ModeFlags.Read);
            if (f != null) _latin = new FontFile { Data = f.GetBuffer((long)f.GetLength()), Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.None, SubpixelPositioning = TextServer.SubpixelPositioning.Disabled };
        }
        catch (Exception) { _latin = null; }
        return _latin;
    }

    private FontFile? Bundled()
    {
        if (_bundledTried) return _bundled;
        _bundledTried = true;
        try
        {
            using var f = Godot.FileAccess.Open(BundledFontPath, Godot.FileAccess.ModeFlags.Read);
            if (f != null) _bundled = new FontFile { Data = f.GetBuffer((long)f.GetLength()), Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.None, SubpixelPositioning = TextServer.SubpixelPositioning.Disabled };
        }
        catch (Exception) { _bundled = null; }
        return _bundled;
    }

    private FontFile? Pick(string name, bool bold, bool italic)
    {
        var key = name.ToLowerInvariant() + (bold ? "|b" : "") + (italic ? "|i" : "");
        if (_fonts.TryGetValue(key, out var cached)) return cached;
        FontFile? font = null;
        var read = GameFile;
        if (read != null && name.Length > 0 && name.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && !name.Contains(".."))
            foreach (var ext in new[] { ".ttf", ".otf", ".ttc" })
            {
                byte[]? bytes = null;
                try { bytes = read("Fonts/" + name + ext); } catch (Exception) { }
                if (bytes == null || bytes.Length == 0 || bytes.Length > 64 * 1024 * 1024) continue;
                var f = new FontFile { Data = bytes, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.None, SubpixelPositioning = TextServer.SubpixelPositioning.Disabled };
                if (f.GetRids().Count > 0 && TextServerManager.GetPrimaryInterface().FontGetFaceCount(f.GetRids()[0]) >= 0) { font = f; break; }
            }
        font ??= name.Length > 0 ? (Latin() ?? Bundled()) : Bundled();
        if (font != null && (bold || italic))
        {
            // variations share the data; embolden/skew are applied by the text server
            var v = new FontVariation { BaseFont = font };
            if (bold) v.VariationEmbolden = 0.6f;
            if (italic) v.VariationTransform = new Transform2D(new Vector2(1, 0), new Vector2(-0.2f, 1), Vector2.Zero);
            font = null; _variation = v;
        }
        if (_fonts.Count >= MaxCachedFonts) _fonts.Clear();
        _fonts[key] = font;
        if (font == null && _variation != null) { _variations[key] = _variation; _variation = null; }
        return font;
    }

    private FontVariation? _variation;
    private readonly Dictionary<string, FontVariation> _variations = new();

    private Font? PickAny(string name, bool bold, bool italic)
    {
        var f = Pick(name, bold, italic);
        if (f != null) return f;
        var key = name.ToLowerInvariant() + (bold ? "|b" : "") + (italic ? "|i" : "");
        return _variations.TryGetValue(key, out var v) ? v : null;
    }

    private readonly Dictionary<string, Mask> _cache = new();
    private Func<string, byte[]?>? _cacheOwner;

    public Mask Render(string text, string fontName, int size, bool bold, bool italic)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_cacheOwner, GameFile)) { _cache.Clear(); _fonts.Clear(); _variations.Clear(); _cacheOwner = GameFile; }
            var key = fontName + "\u0001" + size + (bold ? "b" : "") + (italic ? "i" : "") + "\u0001" + text;
            if (_cache.TryGetValue(key, out var hit)) return hit;
            var made = RenderUncached(text, fontName, size, bold, italic);
            if (_cache.Count >= 512) _cache.Clear();
            _cache[key] = made;
            return made;
        }
    }

    private Mask RenderUncached(string text, string fontName, int size, bool bold, bool italic)
    {
        {
            // RGSS sizes a font by its cell height (ascent + descent), not by its em: a size of 22 is an em of about 19 pixels.
            size = Math.Max(6, (int)Math.Round(size * 0.84));
            Font? primary; Font? fallback;
            try { primary = PickAny(fontName, bold, italic); fallback = PickAny("", bold, italic); }
            catch (Exception) { primary = null; fallback = null; }
            if (primary == null) return new BuiltinTextRenderer().Render(text, fontName, size, bold, italic);
            var ts = TextServerManager.GetPrimaryInterface();
            var prim = primary.GetRids(); var fall = fallback?.GetRids();
            if (prim.Count == 0) return new BuiltinTextRenderer().Render(text, fontName, size, bold, italic);
            var ascent = (int)Math.Ceiling(ts.FontGetAscent(prim[0], size)); var descent = (int)Math.Ceiling(ts.FontGetDescent(prim[0], size));
            var height = Math.Max(1, ascent + descent);
            var glyphs = new List<(Rid font, long index, double x)>();
            double pen = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                var cp = rune.Value; if (cp == '\t') cp = ' ';
                if (cp < 0x20) continue;
                Rid use = prim[0]; long gi = ts.FontGetGlyphIndex(use, size, cp, 0);
                if (gi == 0 && cp != ' ' && fall != null && fall.Count > 0) { use = fall[0]; gi = ts.FontGetGlyphIndex(use, size, cp, 0); }
                if (gi == 0 && cp != ' ') { pen += size * 0.6; continue; }   // no font has it: leave a gap, never crash
                glyphs.Add((use, gi, pen));
                pen += Math.Round(ts.FontGetGlyphAdvance(use, size, gi).X);
            }
            var width = Math.Max(1, (int)Math.Ceiling(pen) + (italic ? size / 4 : 0));
            var mask = new Mask(width, height);
            var sz = new Vector2I(size, 0);
            foreach (var (font, index, x) in glyphs)
            {
                ts.FontRenderGlyph(font, sz, index);
                var tex = (int)ts.FontGetGlyphTextureIdx(font, sz, index);
                if (tex < 0) continue;
                var img = ts.FontGetTextureImage(font, sz, tex);
                if (img == null || img.IsEmpty()) continue;
                var rect = ts.FontGetGlyphUVRect(font, sz, index); var gsize = ts.FontGetGlyphSize(font, sz, index); var off = ts.FontGetGlyphOffset(font, sz, index);
                var gx = (int)Math.Round(x + off.X); var gy = (int)Math.Round(ascent + off.Y);
                var fmt = img.GetFormat();
                for (var py = 0; py < (int)gsize.Y; py++)
                    for (var px = 0; px < (int)gsize.X; px++)
                    {
                        var dx = gx + px; var dy = gy + py;
                        if (dx < 0 || dy < 0 || dx >= mask.W || dy >= mask.H) continue;
                        var sx = (int)rect.Position.X + px; var sy = (int)rect.Position.Y + py;
                        if (sx >= img.GetWidth() || sy >= img.GetHeight()) continue;
                        var c = img.GetPixel(sx, sy);
                        var a = (byte)Math.Clamp((int)Math.Round((fmt == Image.Format.La8 || fmt == Image.Format.Rgba8 ? c.A : c.R) * 255), 0, 255);
                        if (a > mask.A[dy * mask.W + dx]) mask.A[dy * mask.W + dx] = a;
                    }
            }
            return mask;
        }
    }
}
