using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

/// <summary>Plain value types shared by the Ruby bindings and the compositor.</summary>
public sealed class ColorData
{
    public double R, G, B, A;
    public ColorData(double r = 0, double g = 0, double b = 0, double a = 0) { Set(r, g, b, a); }
    public static double Clamp(double v) => double.IsNaN(v) ? 0 : v < 0 ? 0 : v > 255 ? 255 : v;
    public void Set(double r, double g, double b, double a) { R = Clamp(r); G = Clamp(g); B = Clamp(b); A = Clamp(a); }
    public ColorData Copy() => new(R, G, B, A);
    public bool IsTransparent => A <= 0;
}

public sealed class ToneData
{
    public double R, G, B, Gray;
    public static double Clamp(double v) => double.IsNaN(v) ? 0 : v < -255 ? -255 : v > 255 ? 255 : v;
    public static double ClampGray(double v) => double.IsNaN(v) ? 0 : v < 0 ? 0 : v > 255 ? 255 : v;
    public void Set(double r, double g, double b, double gray) { R = Clamp(r); G = Clamp(g); B = Clamp(b); Gray = ClampGray(gray); }
    public ToneData Copy() { var t = new ToneData(); t.Set(R, G, B, Gray); return t; }
    public bool IsZero => R == 0 && G == 0 && B == 0 && Gray == 0;
}

public sealed class RectData
{
    public int X, Y, W, H;
    public RectData(int x = 0, int y = 0, int w = 0, int h = 0) { X = x; Y = y; W = w; H = h; }
    public RectData Copy() => new(X, Y, W, H);
}

/// <summary>RGSS Table: up to three dimensions of signed 16 bit values.</summary>
public sealed class TableData
{
    public int Dim = 1, XSize, YSize = 1, ZSize = 1;
    public short[] Cells = Array.Empty<short>();
    public const long MaxCells = 4_000_000;
    public void Resize(int dim, int x, int y, int z)
    {
        x = Math.Max(0, x); y = Math.Max(1, y); z = Math.Max(1, z);
        if ((long)x * y * z > MaxCells) throw new ArgumentOutOfRangeException(nameof(x), "Table is too large.");
        var old = Cells; int ox = XSize, oy = YSize, oz = ZSize;
        var n = new short[x * y * z];
        for (var zi = 0; zi < Math.Min(z, oz); zi++)
            for (var yi = 0; yi < Math.Min(y, oy); yi++)
                for (var xi = 0; xi < Math.Min(x, ox); xi++)
                    n[xi + yi * x + zi * x * y] = old[xi + yi * ox + zi * ox * oy];
        Dim = dim; XSize = x; YSize = y; ZSize = z; Cells = n;
    }
    public short Get(int x, int y = 0, int z = 0) => x < 0 || y < 0 || z < 0 || x >= XSize || y >= YSize || z >= ZSize ? (short)0 : Cells[x + y * XSize + z * XSize * YSize];
    public bool InRange(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < XSize && y < YSize && z < ZSize;
    public TableData Copy() => new() { Dim = Dim, XSize = XSize, YSize = YSize, ZSize = ZSize, Cells = (short[])Cells.Clone() };
}

public sealed class FontData
{
    public object? NameObj;                // the Ruby String or Array given by the script
    public string NameText = "Arial";
    public int Size = 24;
    public bool Bold, Italic, Shadow, Outline;
    public ColorData Color = new(255, 255, 255, 255);
    public ColorData OutColor = new(0, 0, 0, 128);
    public RObject? ColorObj, OutColorObj;
    public FontData Copy() => new()
    {
        NameObj = NameObj, NameText = NameText, Size = Size, Bold = Bold, Italic = Italic, Shadow = Shadow, Outline = Outline,
        Color = Color.Copy(), OutColor = OutColor.Copy()
    };
}
