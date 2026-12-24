using System;
using System.Collections.Generic;

namespace UniversalRPG.RgssVm;

public enum BlendMode { Normal = 0, Add = 1, Sub = 2 }

/// <summary>Straight-alpha RGBA8 pixels with the drawing operations RGSS bitmaps need.</summary>
public sealed class Surface
{
    public const int MaxDimension = 8192;
    public const long MaxBytes = 128L * 1024 * 1024;
    private static long _liveBytes;
    public static long LiveBytes => System.Threading.Interlocked.Read(ref _liveBytes);

    public readonly int W, H;
    public readonly byte[] P;
    public long Version;

    public Surface(int w, int h)
    {
        if (w <= 0 || h <= 0 || w > MaxDimension || h > MaxDimension) throw new ArgumentException("Bitmap size must be between 1 and " + MaxDimension + ".");
        var bytes = (long)w * h * 4;
        if (bytes > MaxBytes || LiveBytes + bytes > MaxBytes * 4) throw new OutOfMemoryException("The bitmap memory limit was exceeded.");
        W = w; H = h; P = new byte[bytes];
        System.Threading.Interlocked.Add(ref _liveBytes, bytes);
    }
    ~Surface() { System.Threading.Interlocked.Add(ref _liveBytes, -(long)P.Length); }

    public Surface Copy() { var s = new Surface(W, H); Array.Copy(P, s.P, P.Length); return s; }
    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;

    public void Clear() { Array.Clear(P); Version++; }

    public void ClearRect(int x, int y, int w, int h)
    {
        Normalize(ref x, ref y, ref w, ref h);
        for (var yy = Math.Max(0, y); yy < Math.Min(H, y + h); yy++)
        {
            var x0 = Math.Max(0, x); var x1 = Math.Min(W, x + w);
            if (x1 > x0) Array.Clear(P, (yy * W + x0) * 4, (x1 - x0) * 4);
        }
        Version++;
    }

    private static void Normalize(ref int x, ref int y, ref int w, ref int h)
    {
        if (w < 0) { x += w; w = -w; }
        if (h < 0) { y += h; h = -h; }
    }

    /// <summary>fill_rect replaces the pixels (no blending), like RGSS.</summary>
    public void FillRect(int x, int y, int w, int h, ColorData c)
    {
        Normalize(ref x, ref y, ref w, ref h);
        var x0 = Math.Max(0, x); var x1 = Math.Min(W, x + w); var y0 = Math.Max(0, y); var y1 = Math.Min(H, y + h);
        if (x1 <= x0 || y1 <= y0) return;
        byte r = (byte)Math.Round(c.R), g = (byte)Math.Round(c.G), b = (byte)Math.Round(c.B), a = (byte)Math.Round(c.A);
        for (var yy = y0; yy < y1; yy++)
        {
            var o = (yy * W + x0) * 4;
            for (var xx = x0; xx < x1; xx++, o += 4) { P[o] = r; P[o + 1] = g; P[o + 2] = b; P[o + 3] = a; }
        }
        Version++;
    }

    public ColorData GetPixel(int x, int y)
    {
        if (!Inside(x, y)) return new ColorData(0, 0, 0, 0);
        var o = (y * W + x) * 4; return new ColorData(P[o], P[o + 1], P[o + 2], P[o + 3]);
    }

    public void SetPixel(int x, int y, ColorData c)
    {
        if (!Inside(x, y)) return;
        var o = (y * W + x) * 4; P[o] = (byte)Math.Round(c.R); P[o + 1] = (byte)Math.Round(c.G); P[o + 2] = (byte)Math.Round(c.B); P[o + 3] = (byte)Math.Round(c.A);
        Version++;
    }

    /// <summary>Source-over compositing of one pixel into the destination at offset o.</summary>
    public static void BlendPixel(byte[] d, int o, byte sr, byte sg, byte sb, int sa)
    {
        if (sa <= 0) return;
        var da = d[o + 3];
        if (sa >= 255 || da == 0) { d[o] = sr; d[o + 1] = sg; d[o + 2] = sb; d[o + 3] = (byte)sa; return; }
        var outA = sa * 255 + da * (255 - sa);       // scaled by 255
        d[o] = (byte)((sr * sa * 255 + d[o] * da * (255 - sa)) / outA);
        d[o + 1] = (byte)((sg * sa * 255 + d[o + 1] * da * (255 - sa)) / outA);
        d[o + 2] = (byte)((sb * sa * 255 + d[o + 2] * da * (255 - sa)) / outA);
        d[o + 3] = (byte)((outA + 127) / 255);
    }

    /// <summary>blt: composites the source box over this bitmap (opacity 0..255).</summary>
    public void Blt(int dx, int dy, Surface src, int sx, int sy, int sw, int sh, int opacity = 255)
    {
        if (opacity <= 0) return;
        Normalize(ref sx, ref sy, ref sw, ref sh);
        // clip source
        if (sx < 0) { dx -= sx; sw += sx; sx = 0; }
        if (sy < 0) { dy -= sy; sh += sy; sy = 0; }
        if (sx + sw > src.W) sw = src.W - sx;
        if (sy + sh > src.H) sh = src.H - sy;
        if (dx < 0) { sx -= dx; sw += dx; dx = 0; }
        if (dy < 0) { sy -= dy; sh += dy; dy = 0; }
        if (dx + sw > W) sw = W - dx;
        if (dy + sh > H) sh = H - dy;
        if (sw <= 0 || sh <= 0) return;
        var same = ReferenceEquals(src, this);
        var sp = src.P;
        if (same) { sp = (byte[])P.Clone(); }
        for (var y = 0; y < sh; y++)
        {
            var so = ((sy + y) * src.W + sx) * 4; var o = ((dy + y) * W + dx) * 4;
            for (var x = 0; x < sw; x++, so += 4, o += 4)
            {
                var a = sp[so + 3]; if (a == 0) continue;
                if (opacity < 255) a = (byte)(a * opacity / 255);
                BlendPixel(P, o, sp[so], sp[so + 1], sp[so + 2], a);
            }
        }
        Version++;
    }

    /// <summary>stretch_blt with bilinear sampling.</summary>
    public void StretchBlt(int dx, int dy, int dw, int dh, Surface src, int sx, int sy, int sw, int sh, int opacity = 255)
    {
        if (dw == 0 || dh == 0 || sw == 0 || sh == 0 || opacity <= 0) return;
        var flipX = dw < 0; var flipY = dh < 0; if (flipX) { dx += dw; dw = -dw; } if (flipY) { dy += dh; dh = -dh; }
        Normalize(ref sx, ref sy, ref sw, ref sh);
        var sp = ReferenceEquals(src, this) ? (byte[])P.Clone() : src.P;
        for (var y = Math.Max(0, dy); y < Math.Min(H, dy + dh); y++)
        {
            var fy = sy + ((flipY ? dh - 1 - (y - dy) : (y - dy)) + 0.5) * sh / dh - 0.5;
            for (var x = Math.Max(0, dx); x < Math.Min(W, dx + dw); x++)
            {
                var fx = sx + ((flipX ? dw - 1 - (x - dx) : (x - dx)) + 0.5) * sw / dw - 0.5;
                SampleBilinear(sp, src.W, src.H, fx, fy, sx, sy, sw, sh, out var r, out var g, out var b, out var a);
                if (opacity < 255) a = a * opacity / 255;
                if (a > 0) BlendPixel(P, (y * W + x) * 4, (byte)r, (byte)g, (byte)b, a);
            }
        }
        Version++;
    }

    public static void SampleBilinear(byte[] sp, int w, int h, double fx, double fy, int cx, int cy, int cw, int ch, out int r, out int g, out int b, out int a)
    {
        var x0 = (int)Math.Floor(fx); var y0 = (int)Math.Floor(fy); var tx = fx - x0; var ty = fy - y0;
        double ar = 0, ag = 0, ab = 0, aa = 0;
        for (var j = 0; j < 2; j++)
            for (var i = 0; i < 2; i++)
            {
                var xx = Math.Clamp(x0 + i, cx, cx + cw - 1); var yy = Math.Clamp(y0 + j, cy, cy + ch - 1);
                xx = Math.Clamp(xx, 0, w - 1); yy = Math.Clamp(yy, 0, h - 1);
                var wgt = (i == 0 ? 1 - tx : tx) * (j == 0 ? 1 - ty : ty);
                var o = (yy * w + xx) * 4; var pa = sp[o + 3] * wgt;
                ar += sp[o] * pa; ag += sp[o + 1] * pa; ab += sp[o + 2] * pa; aa += pa;
            }
        if (aa <= 0.0001) { r = g = b = a = 0; return; }
        r = (int)Math.Round(ar / aa); g = (int)Math.Round(ag / aa); b = (int)Math.Round(ab / aa); a = (int)Math.Round(aa);
    }

    public void GradientFillRect(int x, int y, int w, int h, ColorData c1, ColorData c2, bool vertical)
    {
        Normalize(ref x, ref y, ref w, ref h);
        if (w <= 0 || h <= 0) return;
        for (var yy = Math.Max(0, y); yy < Math.Min(H, y + h); yy++)
            for (var xx = Math.Max(0, x); xx < Math.Min(W, x + w); xx++)
            {
                double t = vertical ? (h <= 1 ? 0 : (double)(yy - y) / (h - 1)) : (w <= 1 ? 0 : (double)(xx - x) / (w - 1));
                var o = (yy * W + xx) * 4;
                P[o] = (byte)Math.Round(c1.R + (c2.R - c1.R) * t); P[o + 1] = (byte)Math.Round(c1.G + (c2.G - c1.G) * t);
                P[o + 2] = (byte)Math.Round(c1.B + (c2.B - c1.B) * t); P[o + 3] = (byte)Math.Round(c1.A + (c2.A - c1.A) * t);
            }
        Version++;
    }

    public void HueChange(int hue)
    {
        hue = ((hue % 360) + 360) % 360; if (hue == 0) return;
        for (var o = 0; o < P.Length; o += 4)
        {
            if (P[o + 3] == 0) continue;
            RgbToHsv(P[o], P[o + 1], P[o + 2], out var h, out var s, out var v);
            HsvToRgb((h + hue) % 360, s, v, out P[o], out P[o + 1], out P[o + 2]);
        }
        Version++;
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        var max = Math.Max(rf, Math.Max(gf, bf)); var min = Math.Min(rf, Math.Min(gf, bf)); var d = max - min;
        v = max; s = max <= 0 ? 0 : d / max;
        if (d <= 0) h = 0;
        else if (max == rf) h = 60 * (((gf - bf) / d) % 6);
        else if (max == gf) h = 60 * ((bf - rf) / d + 2);
        else h = 60 * ((rf - gf) / d + 4);
        if (h < 0) h += 360;
    }

    private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
    {
        var c = v * s; var x = c * (1 - Math.Abs(h / 60 % 2 - 1)); var m = v - c;
        double rf, gf, bf;
        if (h < 60) { rf = c; gf = x; bf = 0; } else if (h < 120) { rf = x; gf = c; bf = 0; } else if (h < 180) { rf = 0; gf = c; bf = x; }
        else if (h < 240) { rf = 0; gf = x; bf = c; } else if (h < 300) { rf = x; gf = 0; bf = c; } else { rf = c; gf = 0; bf = x; }
        r = (byte)Math.Round((rf + m) * 255); g = (byte)Math.Round((gf + m) * 255); b = (byte)Math.Round((bf + m) * 255);
    }

    public void Blur()
    {
        var src = (byte[])P.Clone();
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                double ar = 0, ag = 0, ab = 0, aa = 0; var n = 0;
                for (var j = -1; j <= 1; j++) for (var i = -1; i <= 1; i++)
                    {
                        var xx = x + i; var yy = y + j; if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                        var o = (yy * W + xx) * 4; var a = src[o + 3]; ar += src[o] * a; ag += src[o + 1] * a; ab += src[o + 2] * a; aa += a; n++;
                    }
                var d = (y * W + x) * 4;
                if (aa > 0) { P[d] = (byte)(ar / aa); P[d + 1] = (byte)(ag / aa); P[d + 2] = (byte)(ab / aa); }
                P[d + 3] = (byte)(aa / Math.Max(1, n));
            }
        Version++;
    }

    /// <summary>Draws a coverage mask in the given colour (alpha scaled by coverage and colour alpha).</summary>
    public void DrawMask(Mask m, int dx, int dy, ColorData c)
    {
        for (var y = 0; y < m.H; y++)
        {
            var yy = dy + y; if (yy < 0 || yy >= H) continue;
            for (var x = 0; x < m.W; x++)
            {
                var xx = dx + x; if (xx < 0 || xx >= W) continue;
                var cov = m.A[y * m.W + x]; if (cov == 0) continue;
                BlendPixel(P, (yy * W + xx) * 4, (byte)Math.Round(c.R), (byte)Math.Round(c.G), (byte)Math.Round(c.B), (int)Math.Round(cov * c.A / 255.0));
            }
        }
        Version++;
    }
}

/// <summary>8 bit coverage image used for glyph runs.</summary>
public sealed class Mask
{
    public readonly int W, H; public readonly byte[] A;
    public Mask(int w, int h) { W = Math.Max(0, w); H = Math.Max(0, h); A = new byte[W * H]; }
}
