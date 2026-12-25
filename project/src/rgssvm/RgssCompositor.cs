using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

/// <summary>Draws every live graphic object into one frame, in RGSS draw order.</summary>
public static class RgssCompositor
{
    private sealed class Item { public int Z; public int Id; public Action<Surface, int, int, RectData> Draw = null!; }

    private static BitmapData? Bmp(object? o) => (o as RObject)?.Data as BitmapData;

    public static Surface Compose(RgssWorld w)
    {
        var screen = new Surface(w.Width, w.Height);
        for (var o = 3; o < screen.P.Length; o += 4) screen.P[o] = 255;   // the screen is opaque black behind everything
        var items = new List<Item>();
        foreach (var d in w.Drawables)
        {
            if (d.Disposed || !d.Visible || d.Viewport != null) continue;
            AddItems(w, d, items);
        }
        DrawItems(screen, 0, 0, new RectData(0, 0, w.Width, w.Height), items);
        return screen;
    }

    private static void DrawItems(Surface target, int offX, int offY, RectData clip, List<Item> items)
    {
        foreach (var it in items.OrderBy(i => i.Z).ThenBy(i => i.Id)) it.Draw(target, offX, offY, clip);
    }

    private static void AddItems(RgssWorld w, Drawable d, List<Item> items)
    {
        switch (d)
        {
            case SpriteData s: items.Add(new Item { Z = s.Z, Id = s.Id, Draw = (t, ox, oy, c) => DrawSprite(w, s, t, ox, oy, c) }); break;
            case PlaneData p: items.Add(new Item { Z = p.Z, Id = p.Id, Draw = (t, ox, oy, c) => DrawPlane(w, p, t, ox, oy, c) }); break;
            case WindowData win: items.Add(new Item { Z = win.Z, Id = win.Id, Draw = (t, ox, oy, c) => DrawWindow(w, win, t, ox, oy, c) }); break;
            case TilemapData tm: AddTilemap(w, tm, items); break;
            case ViewportData v: items.Add(new Item { Z = v.Z, Id = v.Id, Draw = (t, ox, oy, c) => DrawViewport(w, v, t, ox, oy, c) }); break;
        }
    }

    private static void DrawViewport(RgssWorld w, ViewportData v, Surface target, int offX, int offY, RectData clip)
    {
        var r = v.Rect; if (r.W <= 0 || r.H <= 0) return;
        var kids = new List<Item>();
        foreach (var d in w.Drawables) if (!d.Disposed && d.Visible && ReferenceEquals(d.Viewport, v)) AddItems(w, d, kids);
        var tint = !v.Color.IsTransparent || !v.Tone.IsZero || (v.FlashColor != null && v.FlashDuration > 0);
        if (!tint)
        {
            var c2 = Intersect(clip, new RectData(r.X + offX, r.Y + offY, r.W, r.H));
            if (c2.W <= 0 || c2.H <= 0) return;
            // children draw in viewport coordinates: shift by viewport origin and ox/oy
            DrawItems(target, offX + r.X - v.Ox, offY + r.Y - v.Oy, c2, kids);
            return;
        }
        var layer = new Surface(r.W, r.H);
        DrawItems(layer, -v.Ox, -v.Oy, new RectData(0, 0, r.W, r.H), kids);
        ApplyColorTone(layer.P, v.Color, v.Tone, v.FlashColor != null && v.FlashDuration > 0 ? FlashAlpha(v.FlashColor, v.FlashCount, v.FlashDuration) : null);
        BlitClipped(target, layer, 0, 0, r.W, r.H, r.X + offX, r.Y + offY, clip, 255, BlendMode.Normal);
    }

    private static RectData Intersect(RectData a, RectData b)
    {
        var x0 = Math.Max(a.X, b.X); var y0 = Math.Max(a.Y, b.Y); var x1 = Math.Min(a.X + a.W, b.X + b.W); var y1 = Math.Min(a.Y + a.H, b.Y + b.H);
        return new RectData(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    private static ColorData FlashAlpha(ColorData c, int count, int duration)
    {
        var f = c.Copy(); f.A = c.A * (duration - count) / Math.Max(1, duration); return f;
    }

    // ----------------------------------------------------------------- colour & tone

    public static void ApplyColorTone(byte[] px, ColorData color, ToneData tone, ColorData? flash)
    {
        var doColor = color.A > 0; var doTone = !tone.IsZero; var doFlash = flash != null && flash.A > 0;
        if (!doColor && !doTone && !doFlash) return;
        for (var o = 0; o < px.Length; o += 4)
        {
            if (px[o + 3] == 0) continue;
            double r = px[o], g = px[o + 1], b = px[o + 2];
            if (doTone)
            {
                if (tone.Gray > 0) { var gr = r * 0.298912 + g * 0.586611 + b * 0.114478; var k = tone.Gray / 255.0; r += (gr - r) * k; g += (gr - g) * k; b += (gr - b) * k; }
                r += tone.R; g += tone.G; b += tone.B;
            }
            if (doColor) { var k = color.A / 255.0; r += (color.R - r) * k; g += (color.G - g) * k; b += (color.B - b) * k; }
            if (doFlash) { var k = flash!.A / 255.0; r += (flash.R - r) * k; g += (flash.G - g) * k; b += (flash.B - b) * k; }
            px[o] = (byte)Math.Clamp((int)Math.Round(r), 0, 255); px[o + 1] = (byte)Math.Clamp((int)Math.Round(g), 0, 255); px[o + 2] = (byte)Math.Clamp((int)Math.Round(b), 0, 255);
        }
    }

    // ----------------------------------------------------------------- generic blit

    private static void BlitClipped(Surface dst, Surface src, int sx, int sy, int sw, int sh, int dx, int dy, RectData clip, int opacity, BlendMode blend)
    {
        var cx0 = Math.Max(0, clip.X); var cy0 = Math.Max(0, clip.Y); var cx1 = Math.Min(dst.W, clip.X + clip.W); var cy1 = Math.Min(dst.H, clip.Y + clip.H);
        for (var y = 0; y < sh; y++)
        {
            var yy = dy + y; if (yy < cy0 || yy >= cy1) continue;
            for (var x = 0; x < sw; x++)
            {
                var xx = dx + x; if (xx < cx0 || xx >= cx1) continue;
                var so = ((sy + y) * src.W + sx + x) * 4; var a = src.P[so + 3]; if (a == 0) continue;
                if (opacity < 255) a = (byte)(a * opacity / 255);
                PutPixel(dst.P, (yy * dst.W + xx) * 4, src.P[so], src.P[so + 1], src.P[so + 2], a, blend);
            }
        }
    }

    private static void PutPixel(byte[] d, int o, byte r, byte g, byte b, int a, BlendMode blend)
    {
        if (a <= 0) return;
        switch (blend)
        {
            case BlendMode.Normal: Surface.BlendPixel(d, o, r, g, b, a); break;
            case BlendMode.Add:
                d[o] = (byte)Math.Min(255, d[o] + r * a / 255); d[o + 1] = (byte)Math.Min(255, d[o + 1] + g * a / 255); d[o + 2] = (byte)Math.Min(255, d[o + 2] + b * a / 255);
                if (d[o + 3] < a) d[o + 3] = (byte)a; break;
            case BlendMode.Sub:
                d[o] = (byte)Math.Max(0, d[o] - r * a / 255); d[o + 1] = (byte)Math.Max(0, d[o + 1] - g * a / 255); d[o + 2] = (byte)Math.Max(0, d[o + 2] - b * a / 255);
                if (d[o + 3] < a) d[o + 3] = (byte)a; break;
        }
    }

    // ----------------------------------------------------------------- sprites

    private static void DrawSprite(RgssWorld w, SpriteData s, Surface target, int offX, int offY, RectData clip)
    {
        var bmp = s.Bitmap?.S; if (bmp == null || s.Opacity <= 0) return;
        var sr = s.SrcRect;
        int sx = Math.Max(0, sr.X), sy = Math.Max(0, sr.Y), sw = Math.Min(sr.W, bmp.W - sx), sh = Math.Min(sr.H, bmp.H - sy);
        if (sr.X < 0) sw += sr.X; if (sr.Y < 0) sh += sr.Y;
        if (sw <= 0 || sh <= 0) return;
        var color = s.Color; var tone = s.Tone;
        var flash = s.FlashColor != null && s.FlashDuration > 0 ? FlashAlpha(s.FlashColor, s.FlashCount, s.FlashDuration) : null;
        var needFx = color.A > 0 || !tone.IsZero || flash != null;
        var identity = Math.Abs(s.ZoomX - 1) < 1e-9 && Math.Abs(s.ZoomY - 1) < 1e-9 && Math.Abs(s.Angle) < 1e-9 && !s.Mirror && s.WaveAmp == 0;
        var bush = s.BushDepth > 0 ? Math.Min(s.BushDepth, sh) : 0;
        // fast path: no transform
        if (identity)
        {
            var dx = s.X - s.Ox + offX; var dy = s.Y - s.Oy + offY;
            Surface src = bmp; int bx = sx, by = sy;
            if (needFx)
            {
                var tmp = new Surface(sw, sh);
                for (var y = 0; y < sh; y++) Array.Copy(bmp.P, ((sy + y) * bmp.W + sx) * 4, tmp.P, y * sw * 4, sw * 4);
                ApplyColorTone(tmp.P, color, tone, flash); src = tmp; bx = 0; by = 0;
            }
            if (bush == 0) BlitClipped(target, src, bx, by, sw, sh, dx, dy, clip, s.Opacity, s.Blend);
            else
            {
                BlitClipped(target, src, bx, by, sw, sh - bush, dx, dy, clip, s.Opacity, s.Blend);
                BlitClipped(target, src, bx, by + sh - bush, sw, bush, dx, dy + sh - bush, clip, s.Opacity * s.BushOpacity / 255, s.Blend);
            }
            return;
        }
        // general transform: inverse mapping with bilinear sampling
        var work = bmp; int cx = sx, cy = sy;
        if (needFx)
        {
            var tmp = new Surface(sw, sh);
            for (var y = 0; y < sh; y++) Array.Copy(bmp.P, ((sy + y) * bmp.W + sx) * 4, tmp.P, y * sw * 4, sw * 4);
            ApplyColorTone(tmp.P, color, tone, flash); work = tmp; cx = 0; cy = 0;
        }
        var rad = s.Angle * Math.PI / 180.0; var cos = Math.Cos(rad); var sin = Math.Sin(rad);
        var zx = s.ZoomX == 0 ? 1e-6 : s.ZoomX; var zy = s.ZoomY == 0 ? 1e-6 : s.ZoomY;
        // bounding box of the transformed rect
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (u, v) in new[] { (0.0, 0.0), (sw, 0.0), (0.0, sh), ((double)sw, (double)sh) })
        {
            var lx = (s.Mirror ? sw - u : u) - (s.Mirror ? sw - s.Ox : s.Ox); var ly = v - s.Oy;
            lx *= zx; ly *= zy;
            var px = lx * cos + ly * sin + s.X + offX; var py = -lx * sin + ly * cos + s.Y + offY;
            minX = Math.Min(minX, px); maxX = Math.Max(maxX, px); minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
        }
        var x0 = Math.Max(Math.Max(0, clip.X), (int)Math.Floor(minX)); var x1 = Math.Min(Math.Min(target.W, clip.X + clip.W), (int)Math.Ceiling(maxX) + 1);
        var y0 = Math.Max(Math.Max(0, clip.Y), (int)Math.Floor(minY)); var y1 = Math.Min(Math.Min(target.H, clip.Y + clip.H), (int)Math.Ceiling(maxY) + 1);
        var smooth = Math.Abs(s.Angle) > 1e-9 || Math.Abs(zx - 1) > 1e-9 || Math.Abs(zy - 1) > 1e-9;
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                var rx = x + 0.5 - s.X - offX; var ry = y + 0.5 - s.Y - offY;
                var lx = rx * cos - ry * sin; var ly = rx * sin + ry * cos;
                lx /= zx; ly /= zy;
                var u = lx + (s.Mirror ? sw - s.Ox : s.Ox); var v = ly + s.Oy;
                if (s.Mirror) u = sw - u;
                if (s.WaveAmp > 0) { u += Math.Sin((v / Math.Max(1, s.WaveLength) + s.WavePhase / 360.0) * Math.PI * 2) * s.WaveAmp; }
                if (u < 0 || v < 0 || u >= sw || v >= sh) continue;
                int r, g, b, a;
                if (smooth) Surface.SampleBilinear(work.P, work.W, work.H, cx + u - 0.5, cy + v - 0.5, cx, cy, sw, sh, out r, out g, out b, out a);
                else { var o = ((cy + (int)v) * work.W + cx + (int)u) * 4; r = work.P[o]; g = work.P[o + 1]; b = work.P[o + 2]; a = work.P[o + 3]; }
                if (a == 0) continue;
                var op = s.Opacity; if (bush > 0 && v >= sh - bush) op = op * s.BushOpacity / 255;
                a = a * op / 255;
                PutPixel(target.P, (y * target.W + x) * 4, (byte)r, (byte)g, (byte)b, a, s.Blend);
            }
    }

    // ----------------------------------------------------------------- planes

    private static void DrawPlane(RgssWorld w, PlaneData p, Surface target, int offX, int offY, RectData clip)
    {
        var bmp = p.Bitmap?.S; if (bmp == null || p.Opacity <= 0) return;
        var zx = p.ZoomX <= 0 ? 1 : p.ZoomX; var zy = p.ZoomY <= 0 ? 1 : p.ZoomY;
        var needFx = p.Color.A > 0 || !p.Tone.IsZero;
        var src = bmp;
        if (needFx) { src = bmp.Copy(); ApplyColorTone(src.P, p.Color, p.Tone, null); }
        var x0 = Math.Max(0, clip.X); var x1 = Math.Min(target.W, clip.X + clip.W); var y0 = Math.Max(0, clip.Y); var y1 = Math.Min(target.H, clip.Y + clip.H);
        var simple = zx == 1 && zy == 1;
        for (var y = y0; y < y1; y++)
        {
            var vy = (y - offY) / zy + p.Oy; var sy = Mod((int)Math.Floor(vy), bmp.H);
            for (var x = x0; x < x1; x++)
            {
                var vx = (x - offX) / zx + p.Ox; var sx = Mod((int)Math.Floor(vx), bmp.W);
                var so = (sy * src.W + sx) * 4; var a = src.P[so + 3]; if (a == 0) continue;
                PutPixel(target.P, (y * target.W + x) * 4, src.P[so], src.P[so + 1], src.P[so + 2], a * p.Opacity / 255, p.Blend);
            }
        }
    }

    private static int Mod(int a, int m) => ((a % m) + m) % m;

    // ----------------------------------------------------------------- windows

    private static void DrawWindow(RgssWorld w, WindowData win, Surface target, int offX, int offY, RectData clip)
    {
        if (win.Width <= 0 || win.Height <= 0) return;
        var skin = win.Skin?.S;
        var ww = win.Width; var wh = win.Height;
        var wx = win.X + offX; var wy = win.Y + offY;
        if (w.Gen != RgssGen.Xp && win.Openness < 255)
        {
            var vis = wh * win.Openness / 255; if (vis <= 0) return;
            wy += (wh - vis) / 2; wh = vis;
        }
        var layer = new Surface(ww, Math.Max(1, wh));
        if (skin != null) DrawWindowFrame(w, win, layer, skin, ww, wh);
        var full = w.Gen == RgssGen.Xp || win.Openness >= 255;
        if (full) DrawWindowContents(w, win, layer, skin, ww, wh);
        BlitClipped(target, layer, 0, 0, ww, wh, wx, wy, clip, 255, BlendMode.Normal);
    }

    private static void DrawWindowFrame(RgssWorld w, WindowData win, Surface dst, Surface skin, int ww, int wh)
    {
        var backOp = win.BackOpacity * win.Opacity / 255;
        if (backOp > 0 && ww > 4 && wh > 4)
        {
            var bg = new Surface(ww - 4, wh - 4);
            if (w.Gen == RgssGen.Xp)
            {
                if (win.Stretch) bg.StretchBlt(0, 0, bg.W, bg.H, skin, 0, 0, Math.Min(128, skin.W), Math.Min(128, skin.H));
                else TileInto(bg, skin, 0, 0, Math.Min(128, skin.W), Math.Min(128, skin.H));
            }
            else
            {
                bg.StretchBlt(0, 0, bg.W, bg.H, skin, 0, 0, 64, 64);
                TileInto(bg, skin, 0, 64, 64, 64);
            }
            if (w.Gen == RgssGen.Ace || w.Gen == RgssGen.Vx) ApplyColorTone(bg.P, new ColorData(), win.Tone, null);
            BlitClipped(dst, bg, 0, 0, bg.W, bg.H, 2, 2, new RectData(0, 0, dst.W, dst.H), backOp, BlendMode.Normal);
        }
        if (win.Opacity <= 0) return;
        FrameBorder(dst, skin, 64, 0, ww, wh, win.Opacity);
    }

    private static void TileInto(Surface dst, Surface src, int sx, int sy, int sw, int sh)
    {
        if (sx + sw > src.W || sy + sh > src.H) return;
        for (var y = 0; y < dst.H; y++)
            for (var x = 0; x < dst.W; x++)
            {
                var so = ((sy + y % sh) * src.W + sx + x % sw) * 4; var a = src.P[so + 3]; if (a == 0) continue;
                Surface.BlendPixel(dst.P, (y * dst.W + x) * 4, src.P[so], src.P[so + 1], src.P[so + 2], a);
            }
    }

    private static void FrameBorder(Surface dst, Surface skin, int fx, int fy, int ww, int wh, int opacity)
    {
        if (skin.W < fx + 64 || skin.H < fy + 64) return;
        void Piece(int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh) { if (dw > 0 && dh > 0) dst.StretchBlt(dx, dy, dw, dh, skin, fx + sx, fy + sy, sw, sh, opacity); }
        Piece(16, 0, 32, 16, 16, 0, ww - 32, 16);               // top
        Piece(16, 48, 32, 16, 16, wh - 16, ww - 32, 16);        // bottom
        Piece(0, 16, 16, 32, 0, 16, 16, wh - 32);               // left
        Piece(48, 16, 16, 32, ww - 16, 16, 16, wh - 32);        // right
        dst.Blt(0, 0, skin, fx, fy, 16, 16, opacity); dst.Blt(ww - 16, 0, skin, fx + 48, fy, 16, 16, opacity);
        dst.Blt(0, wh - 16, skin, fx, fy + 48, 16, 16, opacity); dst.Blt(ww - 16, wh - 16, skin, fx + 48, fy + 48, 16, 16, opacity);
    }

    private static void DrawWindowContents(RgssWorld w, WindowData win, Surface dst, Surface? skin, int ww, int wh)
    {
        var padL = w.Gen == RgssGen.Ace ? win.Padding : 16; var padT = padL; var padR = padL; var padB = w.Gen == RgssGen.Ace ? win.PaddingBottom : 16;
        if (w.Gen == RgssGen.Xp) { padL = padT = padR = padB = 16; }
        var area = new RectData(padL, padT, ww - padL - padR, wh - padT - padB);
        var contents = win.Contents?.S;
        // cursor
        var cr = win.CursorRect;
        if (skin != null && cr.W > 0 && cr.H > 0 && skin.W >= 96 && skin.H >= 96)
        {
            win.Counter = (win.Counter + 1) % 40;
            var pulse = win.Active ? (int)(255 - 127.0 * Math.Abs(win.Counter - 20) / 20.0) : 255;
            var cx = cr.X - win.Ox + padL; var cy = cr.Y - win.Oy + padT;
            var cur = new Surface(cr.W, cr.H);
            CursorNineSlice(cur, skin, 64, 64);
            var clipped = Intersect(new RectData(cx, cy, cr.W, cr.H), area);
            if (clipped.W > 0 && clipped.H > 0) BlitClipped(dst, cur, clipped.X - cx, clipped.Y - cy, clipped.W, clipped.H, clipped.X, clipped.Y, area, pulse, BlendMode.Normal);
        }
        if (contents != null && win.ContentsOpacity > 0)
        {
            var sx = win.Ox; var sy = win.Oy;
            var dxs = padL; var dys = padT;
            var vw = Math.Min(area.W, contents.W - sx); var vh = Math.Min(area.H, contents.H - sy);
            if (sx < 0) { dxs -= sx; vw += sx; sx = 0; }
            if (sy < 0) { dys -= sy; vh += sy; sy = 0; }
            if (vw > 0 && vh > 0) BlitClipped(dst, contents, sx, sy, vw, vh, dxs, dys, area, win.ContentsOpacity, BlendMode.Normal);
        }
        if (skin == null || skin.W < 128 || skin.H < 128) return;
        // arrows and pause sign (VX/Ace/XP share the layout of the lower right quarter of the skin)
        if (win.ArrowsVisible && contents != null)
        {
            // The arrows sit in the middle 32x32 of the frame quarter (80,16)-(112,48): up and down centred on top and bottom,
            // left and right centred on the sides (public windowskin descriptions place them in the centre of the border section).
            if (win.Oy > 0) dst.Blt(ww / 2 - 8, 4, skin, 88, 16, 16, 8);
            if (win.Oy + area.H < contents.H) dst.Blt(ww / 2 - 8, wh - 12, skin, 88, 40, 16, 8);
            if (win.Ox > 0) dst.Blt(4, wh / 2 - 8, skin, 80, 24, 8, 16);
            if (win.Ox + area.W < contents.W) dst.Blt(ww - 12, wh / 2 - 8, skin, 104, 24, 8, 16);
        }
        if (win.Pause)
        {
            win.Counter++;
            var f = (win.Counter / 8) % 4; var px = 96 + (f % 2) * 16; var py = 64 + (f / 2) * 16;
            dst.Blt(ww / 2 - 8, wh - 16, skin, px, py, 16, 16);
        }
    }

    private static void CursorNineSlice(Surface dst, Surface skin, int sx, int sy)
    {
        int w = dst.W, h = dst.H; const int c = 2;
        if (w < 2 * c || h < 2 * c) { dst.StretchBlt(0, 0, w, h, skin, sx, sy, 32, 32); return; }
        dst.StretchBlt(c, c, w - 2 * c, h - 2 * c, skin, sx + c, sy + c, 32 - 2 * c, 32 - 2 * c);
        dst.StretchBlt(c, 0, w - 2 * c, c, skin, sx + c, sy, 32 - 2 * c, c); dst.StretchBlt(c, h - c, w - 2 * c, c, skin, sx + c, sy + 32 - c, 32 - 2 * c, c);
        dst.StretchBlt(0, c, c, h - 2 * c, skin, sx, sy + c, c, 32 - 2 * c); dst.StretchBlt(w - c, c, c, h - 2 * c, skin, sx + 32 - c, sy + c, c, 32 - 2 * c);
        dst.Blt(0, 0, skin, sx, sy, c, c); dst.Blt(w - c, 0, skin, sx + 32 - c, sy, c, c); dst.Blt(0, h - c, skin, sx, sy + 32 - c, c, c); dst.Blt(w - c, h - c, skin, sx + 32 - c, sy + 32 - c, c, c);
    }

    // ----------------------------------------------------------------- tilemaps

    private static void AddTilemap(RgssWorld w, TilemapData tm, List<Item> items)
    {
        if (w.Gen == RgssGen.Xp) AddTilemapXp(w, tm, items); else AddTilemapAce(w, tm, items);
    }

    private static readonly int[][][] XpAutotiles =
    {
        new[] { new[]{27,28,33,34}, new[]{5,28,33,34}, new[]{27,6,33,34}, new[]{5,6,33,34}, new[]{27,28,33,12}, new[]{5,28,33,12}, new[]{27,6,33,12}, new[]{5,6,33,12} },
        new[] { new[]{27,28,11,34}, new[]{5,28,11,34}, new[]{27,6,11,34}, new[]{5,6,11,34}, new[]{27,28,11,12}, new[]{5,28,11,12}, new[]{27,6,11,12}, new[]{5,6,11,12} },
        new[] { new[]{25,26,31,32}, new[]{25,6,31,32}, new[]{25,26,31,12}, new[]{25,6,31,12}, new[]{15,16,21,22}, new[]{15,16,21,12}, new[]{15,16,11,22}, new[]{15,16,11,12} },
        new[] { new[]{29,30,35,36}, new[]{29,30,11,36}, new[]{5,30,35,36}, new[]{5,30,11,36}, new[]{39,40,45,46}, new[]{5,40,45,46}, new[]{39,6,45,46}, new[]{5,6,45,46} },
        new[] { new[]{25,30,31,36}, new[]{15,16,45,46}, new[]{13,14,19,20}, new[]{13,14,19,12}, new[]{17,18,23,24}, new[]{17,18,11,24}, new[]{41,42,47,48}, new[]{5,42,47,48} },
        new[] { new[]{37,38,43,44}, new[]{37,6,43,44}, new[]{13,18,19,24}, new[]{13,14,43,44}, new[]{37,42,43,48}, new[]{17,18,47,48}, new[]{13,18,43,48}, new[]{1,2,7,8} },
    };

    private static void AddTilemapXp(RgssWorld w, TilemapData tm, List<Item> items)
    {
        var map = tm.MapData; var tileset = Bmp(tm.TilesetObj ?? null)?.S ?? tm.Tileset?.S;
        if (map == null) return;
        var vp = tm.Viewport; var vw = vp?.Rect.W ?? w.Width; var vh = vp?.Rect.H ?? w.Height;
        var tx0 = FloorDiv(tm.Ox, 32); var ty0 = FloorDiv(tm.Oy, 32); var tx1 = FloorDiv(tm.Ox + vw - 1, 32); var ty1 = FloorDiv(tm.Oy + vh - 1, 32);
        // one item per (row, priority); priority 0 is shared and drawn at z 0
        var prio = tm.Priorities;
        int PriorityOf(int id) => id < 384 ? 0 : (prio != null && id < prio.XSize ? Math.Max(0, (int)prio.Get(id)) : 0);
        var rows = new Dictionary<(int row, int p), List<(int x, int y, int id, int layer)>>();
        for (var ty = ty0; ty <= ty1; ty++)
            for (var tx = tx0; tx <= tx1; tx++)
            {
                var mx = map.XSize == 0 ? 0 : Mod(tx, map.XSize); var my = Mod(ty, Math.Max(1, map.YSize));
                if (map.XSize == 0 || tx < 0 || ty < 0 || tx >= map.XSize || ty >= map.YSize) continue;
                for (var layer = 0; layer < Math.Max(1, map.ZSize); layer++)
                {
                    int id = map.Get(mx, my, layer); if (id == 0) continue;
                    var p = id < 48 ? 0 : (id < 384 ? (prio != null && id < prio.XSize ? Math.Max(0, (int)prio.Get(id)) : 0) : PriorityOf(id));
                    var key = (p == 0 ? -1 : ty, p);
                    if (!rows.TryGetValue(key, out var l)) rows[key] = l = new();
                    l.Add((tx, ty, id, layer));
                }
            }
        foreach (var (key, tiles) in rows)
        {
            var z = key.p == 0 ? 0 : (key.row * 32 + 32 - tm.Oy) + key.p * 32;
            var captured = tiles.OrderBy(t => t.layer).ToList();
            items.Add(new Item { Z = z, Id = tm.Id, Draw = (t, ox, oy, c) => { foreach (var (x, y, id, layer) in captured) DrawXpTile(w, tm, tileset, t, ox + x * 32 - tm.Ox, oy + y * 32 - tm.Oy, id, c); } });
        }
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor((double)a / b);

    private static void DrawXpTile(RgssWorld w, TilemapData tm, Surface? tileset, Surface target, int dx, int dy, int id, RectData clip)
    {
        if (id >= 384)
        {
            if (tileset == null) return; var n = id - 384; BlitClipped(target, tileset, (n % 8) * 32, (n / 8) * 32, 32, 32, dx, dy, clip, 255, BlendMode.Normal); return;
        }
        if (id < 48) return;
        var auto = (id - 48) / 48; var pattern = (id - 48) % 48;
        var bmp = Bmp(tm.AutotilesArr.L.Count > auto ? tm.AutotilesArr.L[auto] : null)?.S; if (bmp == null || bmp.H < 128) return;
        var frames = Math.Max(1, bmp.W / 96); var fx = (w.FrameCount / 16 % frames) * 96;
        var quarters = XpAutotiles[pattern / 8][pattern % 8];
        for (var i = 0; i < 4; i++)
        {
            var q = quarters[i] - 1; var sx = fx + (q % 6) * 16; var sy = (q / 6) * 16;
            BlitClipped(target, bmp, sx, sy, 16, 16, dx + (i % 2) * 16, dy + (i / 2) * 16, clip, 255, BlendMode.Normal);
        }
    }

    // VX / VX Ace tilemap ---------------------------------------------------

    private static readonly int[][] FloorTable =
    {
        new[]{2,4,1,4,2,3,1,3}, new[]{2,0,1,4,2,3,1,3}, new[]{2,4,3,0,2,3,1,3}, new[]{2,0,3,0,2,3,1,3}, new[]{2,4,1,4,2,3,3,1}, new[]{2,0,1,4,2,3,3,1}, new[]{2,4,3,0,2,3,3,1}, new[]{2,0,3,0,2,3,3,1},
        new[]{2,4,1,4,2,1,1,3}, new[]{2,0,1,4,2,1,1,3}, new[]{2,4,3,0,2,1,1,3}, new[]{2,0,3,0,2,1,1,3}, new[]{2,4,1,4,2,1,3,1}, new[]{2,0,1,4,2,1,3,1}, new[]{2,4,3,0,2,1,3,1}, new[]{2,0,3,0,2,1,3,1},
        new[]{0,4,1,4,0,3,1,3}, new[]{0,4,3,0,0,3,1,3}, new[]{0,4,1,4,0,3,3,1}, new[]{0,4,3,0,0,3,3,1}, new[]{2,2,1,2,2,3,1,3}, new[]{2,2,1,2,2,3,3,1}, new[]{2,2,1,2,2,1,1,3}, new[]{2,2,1,2,2,1,3,1},
        new[]{2,4,3,4,2,3,3,3}, new[]{2,4,3,4,2,1,3,3}, new[]{2,0,3,4,2,3,3,3}, new[]{2,0,3,4,2,1,3,3}, new[]{2,4,1,4,2,5,1,5}, new[]{2,0,1,4,2,5,1,5}, new[]{2,4,3,0,2,5,1,5}, new[]{2,0,3,0,2,5,1,5},
        new[]{0,4,3,4,0,3,3,3}, new[]{2,2,1,2,2,5,1,5}, new[]{0,2,1,2,0,3,1,3}, new[]{0,2,1,2,0,3,3,1}, new[]{2,2,3,2,2,3,3,3}, new[]{2,2,3,2,2,1,3,3}, new[]{2,4,3,4,2,5,3,5}, new[]{2,0,3,4,2,5,3,5},
        new[]{0,4,1,4,0,5,1,5}, new[]{0,4,3,0,0,5,1,5}, new[]{0,2,3,2,0,3,3,3}, new[]{0,2,1,2,0,5,1,5}, new[]{0,0,1,0,0,1,1,1},
    };
    private static readonly int[][] WallTable =
    {
        new[]{2,2,1,2,2,1,1,1}, new[]{0,2,1,2,0,1,1,1}, new[]{2,0,1,0,2,1,1,1}, new[]{0,0,1,0,0,1,1,1}, new[]{2,2,3,2,2,1,3,1}, new[]{0,2,3,2,0,1,3,1}, new[]{2,0,3,0,2,1,3,1}, new[]{0,0,3,0,0,1,3,1},
        new[]{2,2,1,2,2,3,1,3}, new[]{0,2,1,2,0,3,1,3}, new[]{2,0,1,0,2,3,1,3}, new[]{0,0,1,0,0,3,1,3}, new[]{2,2,3,2,2,3,3,3}, new[]{0,2,3,2,0,3,3,3}, new[]{2,0,3,0,2,3,3,3}, new[]{0,0,3,0,0,3,3,3},
    };
    private static readonly int[][] WaterfallTable =
    {
        new[]{2,0,1,0,2,1,1,1}, new[]{0,0,1,0,0,1,1,1}, new[]{2,0,3,0,2,1,3,1}, new[]{0,0,3,0,0,1,3,1},
    };

    private static void AddTilemapAce(RgssWorld w, TilemapData tm, List<Item> items)
    {
        var map = tm.MapData; if (map == null || map.XSize == 0) return;
        var vp = tm.Viewport; var vw = vp?.Rect.W ?? w.Width; var vh = vp?.Rect.H ?? w.Height;
        var tx0 = FloorDiv(tm.Ox, 32); var ty0 = FloorDiv(tm.Oy, 32); var tx1 = FloorDiv(tm.Ox + vw - 1, 32); var ty1 = FloorDiv(tm.Oy + vh - 1, 32);
        var flags = tm.Flags;
        var lower = new List<(int x, int y, int id)>(); var upper = new List<(int x, int y, int id)>(); var shadows = new List<(int x, int y, int bits)>();
        for (var ty = ty0; ty <= ty1; ty++)
            for (var tx = tx0; tx <= tx1; tx++)
            {
                if (tx < 0 || ty < 0 || tx >= map.XSize || ty >= map.YSize) continue;
                for (var layer = 0; layer < 2 && layer < Math.Max(1, map.ZSize); layer++)
                {
                    int id = map.Get(tx, ty, layer); if (id == 0) continue;
                    var star = flags != null && id < flags.XSize && (flags.Get(id) & 0x10) != 0;
                    (star ? upper : lower).Add((tx, ty, id));
                }
                if (map.ZSize > 3) { /* region layer: not drawn */ }
                if (map.ZSize > 2) { var sh = map.Get(tx, ty, 2) & 0x0F; if (sh != 0) shadows.Add((tx, ty, sh)); }
            }
        if (lower.Count > 0 || shadows.Count > 0)
            items.Add(new Item { Z = 0, Id = tm.Id, Draw = (t, ox, oy, c) =>
            {
                foreach (var (x, y, id) in lower) DrawAceTile(w, tm, t, ox + x * 32 - tm.Ox, oy + y * 32 - tm.Oy, id, c);
                foreach (var (x, y, bits) in shadows) DrawShadow(t, ox + x * 32 - tm.Ox, oy + y * 32 - tm.Oy, bits, c);
            } });
        if (upper.Count > 0)
            items.Add(new Item { Z = 200, Id = tm.Id, Draw = (t, ox, oy, c) => { foreach (var (x, y, id) in upper) DrawAceTile(w, tm, t, ox + x * 32 - tm.Ox, oy + y * 32 - tm.Oy, id, c); } });
    }

    private static void DrawShadow(Surface t, int dx, int dy, int bits, RectData clip)
    {
        // bit 0..3: top-left, top-right, bottom-left, bottom-right 16x16 quarters
        for (var i = 0; i < 4; i++)
        {
            if ((bits & (1 << i)) == 0) continue;
            var qx = dx + (i % 2) * 16; var qy = dy + (i / 2) * 16;
            for (var y = 0; y < 16; y++) for (var x = 0; x < 16; x++)
                {
                    var px = qx + x; var py = qy + y;
                    if (px < Math.Max(0, clip.X) || py < Math.Max(0, clip.Y) || px >= Math.Min(t.W, clip.X + clip.W) || py >= Math.Min(t.H, clip.Y + clip.H)) continue;
                    Surface.BlendPixel(t.P, (py * t.W + px) * 4, 0, 0, 0, 128);
                }
        }
    }

    private static void DrawAceTile(RgssWorld w, TilemapData tm, Surface target, int dx, int dy, int id, RectData clip)
    {
        Surface? B(int i) => Bmp(i < tm.BitmapsArr.L.Count ? tm.BitmapsArr.L[i] : null)?.S;
        if (id < 1024)
        {
            // B..E : 256 tiles each, 8 per row
            var set = 5 + id / 256; var n = id % 256; var bmp = B(set); if (bmp == null) return;
            BlitClipped(target, bmp, (n % 8) * 32 + (n / 128) * 256, ((n % 128) / 8) * 32, 32, 32, dx, dy, clip, 255, BlendMode.Normal); return;
        }
        if (id >= 1536 && id < 1664)
        {
            var n = id - 1536; var bmp = B(4); if (bmp == null) return;
            BlitClipped(target, bmp, (n % 8) * 32, (n / 8) * 32, 32, 32, dx, dy, clip, 255, BlendMode.Normal); return;
        }
        if (id < 2048) return;
        var kind = (id - 2048) / 48; var shape = (id - 2048) % 48;
        int setNo, bx, by; int[][] table = FloorTable; var frame = w.FrameCount / 30;
        if (id < 2816)
        {   // A1: water
            setNo = 0; var surface = new[] { 0, 1, 2, 1 }[frame % 4];
            var tx = kind % 8; var ty = kind / 8;
            if (kind == 0) { bx = surface * 2; by = 0; }
            else if (kind == 1) { bx = surface * 2; by = 3; }
            else if (kind == 2) { bx = 6; by = 0; }
            else if (kind == 3) { bx = 6; by = 3; }
            else
            {
                bx = (tx / 4) * 8; by = ty * 6 + (tx / 2) % 2 * 3;
                if (kind % 2 == 0) bx += surface * 2; else { bx += 6; table = WaterfallTable; by += frame % 3; }
            }
        }
        else if (id < 4352) { setNo = 1; bx = (kind % 8) * 2; by = (kind / 8 - 2) * 3; }
        else if (id < 5888) { setNo = 2; table = WallTable; bx = (kind % 8) * 2; by = (kind / 8 - 6) * 2; }
        else
        {
            setNo = 3; var ty = kind / 8; bx = (kind % 8) * 2; by = (int)Math.Floor((ty - 10) * 2.5 + (ty % 2 == 1 ? 0.5 : 0));
            if (ty % 2 == 1) table = WallTable;
        }
        var src = B(setNo); if (src == null) return;
        var q = table[Math.Min(shape, table.Length - 1)];
        for (var i = 0; i < 4; i++)
        {
            var sx = (bx * 2 + q[i * 2]) * 16; var sy = (by * 2 + q[i * 2 + 1]) * 16;
            if (sx < 0 || sy < 0 || sx + 16 > src.W || sy + 16 > src.H) continue;
            BlitClipped(target, src, sx, sy, 16, 16, dx + (i % 2) * 16, dy + (i / 2) * 16, clip, 255, BlendMode.Normal);
        }
    }
}
