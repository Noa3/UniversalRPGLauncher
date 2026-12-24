using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

/// <summary>Defines the RGSS classes (Color, Bitmap, Sprite, Window, ...) inside a Ruby interpreter.</summary>
public sealed partial class RgssBinder
{
    private readonly Interp it;
    private readonly RgssWorld w;
    private RClass ColorC = null!, ToneC = null!, RectC = null!, TableC = null!, FontC = null!, BitmapC = null!, ViewportC = null!, SpriteC = null!, PlaneC = null!, WindowC = null!, TilemapC = null!, RgssErrorC = null!;

    private RgssBinder(Interp interp, RgssWorld world) { it = interp; w = world; }

    public static void Install(Interp interp, RgssWorld world)
    {
        world.It = interp;
        var b = new RgssBinder(interp, world);
        b.Run();
    }

    // ------------------------------------------------------------------ helpers
    private T D<T>(object? self) where T : class => (T)((RObject)self!).Data!;
    private T Dd<T>(object? self) where T : Drawable
    {
        var d = (T)((RObject)self!).Data!;
        if (d.Disposed) throw it.MakeError(RgssErrorC, "disposed " + typeof(T).Name.Replace("Data", "").ToLowerInvariant());
        return d;
    }
    private BitmapData Bm(object? self)
    {
        var b = (BitmapData)((RObject)self!).Data!;
        if (b.Disposed) throw it.MakeError(RgssErrorC, "disposed bitmap");
        return b;
    }
    private static object? Num(double d) => d;
    private object? NewColor(ColorData d) => new RObject(ColorC) { Data = d };
    private RObject NewColorObj(double r = 0, double g = 0, double b = 0, double a = 0) => new RObject(ColorC) { Data = new ColorData(r, g, b, a) };
    private RObject NewToneObj() => new RObject(ToneC) { Data = new ToneData() };
    private RObject NewRectObj(int x = 0, int y = 0, int wd = 0, int h = 0) => new RObject(RectC) { Data = new RectData(x, y, wd, h) };
    private ColorData Col(object? o) => o is RObject { Data: ColorData c } ? c : throw it.TypeError($"wrong argument type {it.ClassOf(o).Name} (expected Color)");
    private ToneData Ton(object? o) => o is RObject { Data: ToneData t } ? t : throw it.TypeError($"wrong argument type {it.ClassOf(o).Name} (expected Tone)");
    private RectData Rct(object? o) => o is RObject { Data: RectData r } ? r : throw it.TypeError($"wrong argument type {it.ClassOf(o).Name} (expected Rect)");
    private int I(object? o) => (int)Math.Clamp(it.ToInt(o), int.MinValue / 2, int.MaxValue / 2);
    private double F(object? o) => it.ToDouble(o);
    private static object? B(bool b) => b ? Interp.True : Interp.False;

    private void Attr<T>(RClass c, string name, Func<T, object?> get, Action<T, object?>? set = null) where T : class
    {
        it.Def(c, name, 0, (i, self, a, b) => get((T)((RObject)self!).Data!));
        if (set != null) it.Def(c, name + "=", 1, (i, self, a, b) => { set((T)((RObject)self!).Data!, a[0]); return a[0]; });
    }

    private void AttrD<T>(RClass c, string name, Func<T, object?> get, Action<T, object?>? set = null) where T : Drawable
    {
        it.Def(c, name, 0, (i, self, a, b) => get(Dd<T>(self)));
        if (set != null) it.Def(c, name + "=", 1, (i, self, a, b) => { set(Dd<T>(self), a[0]); return a[0]; });
    }

    private BitmapData? BmpArg(object? o)
    {
        if (o == null) return null;
        var b = (o as RObject)?.Data as BitmapData ?? throw it.TypeError($"wrong argument type {it.ClassOf(o).Name} (expected Bitmap)");
        if (b.Disposed) throw it.MakeError(RgssErrorC, "disposed bitmap");
        return b;
    }

    private static byte[] Doubles(params double[] v) { var b = new byte[v.Length * 8]; for (var k = 0; k < v.Length; k++) BitConverter.GetBytes(v[k]).CopyTo(b, k * 8); return b; }
    private static RString Bin(byte[] b) => RString.FromBytes(b, true);

    private void Run()
    {
        RgssErrorC = it.DefineClass("RGSSError", it.StandardErrorClass);
        if (w.Gen != RgssGen.Xp) it.DefineClass("RGSSReset", it.ExceptionClass); else it.DefineClass("Hangup", it.ExceptionClass);
        DefineColorToneRect();
        DefineTable();
        DefineFont();
        DefineBitmap();
        DefineViewportSprite();
        DefinePlaneWindow();
        DefineTilemap();
        DefineGraphicsInputAudio();
        DefineKernel();
        RgssFileBindings.Install(it, w);
    }

    // ------------------------------------------------------------------ Color / Tone / Rect
    private void DefineColorToneRect()
    {
        ColorC = it.DefineClass("Color", it.ObjectClass); ColorC.Allocator = c => new RObject(c) { Data = new ColorData() };
        it.Def(ColorC, "initialize", -1, (i, self, a, b) => { var d = D<ColorData>(self); if (a.Length >= 3) d.Set(F(a[0]), F(a[1]), F(a[2]), a.Length > 3 ? F(a[3]) : 255); else if (a.Length != 0) throw i.ArgError($"wrong number of arguments (given {a.Length}, expected 3..4)"); else d.Set(0, 0, 0, 0); return null; });
        it.Def(ColorC, "set", -1, (i, self, a, b) => { var d = D<ColorData>(self); if (a.Length == 1) { var s = Col(a[0]); d.Set(s.R, s.G, s.B, s.A); } else d.Set(F(a[0]), F(a[1]), F(a[2]), a.Length > 3 ? F(a[3]) : 255); return self; });
        Attr<ColorData>(ColorC, "red", d => d.R, (d, v) => d.R = ColorData.Clamp(F(v))); Attr<ColorData>(ColorC, "green", d => d.G, (d, v) => d.G = ColorData.Clamp(F(v)));
        Attr<ColorData>(ColorC, "blue", d => d.B, (d, v) => d.B = ColorData.Clamp(F(v))); Attr<ColorData>(ColorC, "alpha", d => d.A, (d, v) => d.A = ColorData.Clamp(F(v)));
        it.Def(ColorC, "==", 1, (i, self, a, b) => B(a[0] is RObject { Data: ColorData o } && o.R == D<ColorData>(self).R && o.G == D<ColorData>(self).G && o.B == D<ColorData>(self).B && o.A == D<ColorData>(self).A));
        it.Alias(ColorC, "eql?", "==");
        it.Def(ColorC, "to_s", 0, (i, self, a, b) => { var d = D<ColorData>(self); return new RString($"({Interp.FloatToS(d.R)}, {Interp.FloatToS(d.G)}, {Interp.FloatToS(d.B)}, {Interp.FloatToS(d.A)})"); });
        it.Alias(ColorC, "inspect", "to_s");
        it.Def(ColorC, "_dump", -1, (i, self, a, b) => { var d = D<ColorData>(self); return Bin(Doubles(d.R, d.G, d.B, d.A)); });
        it.DefS(ColorC, "_load", 1, (i, self, a, b) => { var by = it.RStr(a[0]).ToBytes(); var o = new RObject((RClass)self!) { Data = new ColorData(BitConverter.ToDouble(by, 0), BitConverter.ToDouble(by, 8), BitConverter.ToDouble(by, 16), BitConverter.ToDouble(by, 24)) }; return o; });

        ToneC = it.DefineClass("Tone", it.ObjectClass); ToneC.Allocator = c => new RObject(c) { Data = new ToneData() };
        it.Def(ToneC, "initialize", -1, (i, self, a, b) => { var d = D<ToneData>(self); if (a.Length >= 3) d.Set(F(a[0]), F(a[1]), F(a[2]), a.Length > 3 ? F(a[3]) : 0); return null; });
        it.Def(ToneC, "set", -1, (i, self, a, b) => { var d = D<ToneData>(self); if (a.Length == 1) { var s = Ton(a[0]); d.Set(s.R, s.G, s.B, s.Gray); } else d.Set(F(a[0]), F(a[1]), F(a[2]), a.Length > 3 ? F(a[3]) : 0); return self; });
        Attr<ToneData>(ToneC, "red", d => d.R, (d, v) => d.R = ToneData.Clamp(F(v))); Attr<ToneData>(ToneC, "green", d => d.G, (d, v) => d.G = ToneData.Clamp(F(v)));
        Attr<ToneData>(ToneC, "blue", d => d.B, (d, v) => d.B = ToneData.Clamp(F(v))); Attr<ToneData>(ToneC, "gray", d => d.Gray, (d, v) => d.Gray = ToneData.ClampGray(F(v)));
        it.Def(ToneC, "==", 1, (i, self, a, b) => B(a[0] is RObject { Data: ToneData o } && o.R == D<ToneData>(self).R && o.G == D<ToneData>(self).G && o.B == D<ToneData>(self).B && o.Gray == D<ToneData>(self).Gray));
        it.Def(ToneC, "to_s", 0, (i, self, a, b) => { var d = D<ToneData>(self); return new RString($"({Interp.FloatToS(d.R)}, {Interp.FloatToS(d.G)}, {Interp.FloatToS(d.B)}, {Interp.FloatToS(d.Gray)})"); });
        it.Alias(ToneC, "inspect", "to_s");
        it.Def(ToneC, "_dump", -1, (i, self, a, b) => { var d = D<ToneData>(self); return Bin(Doubles(d.R, d.G, d.B, d.Gray)); });
        it.DefS(ToneC, "_load", 1, (i, self, a, b) => { var by = it.RStr(a[0]).ToBytes(); var t = new ToneData(); t.Set(BitConverter.ToDouble(by, 0), BitConverter.ToDouble(by, 8), BitConverter.ToDouble(by, 16), BitConverter.ToDouble(by, 24)); return new RObject((RClass)self!) { Data = t }; });

        RectC = it.DefineClass("Rect", it.ObjectClass); RectC.Allocator = c => new RObject(c) { Data = new RectData() };
        it.Def(RectC, "initialize", -1, (i, self, a, b) => { var d = D<RectData>(self); if (a.Length == 4) { d.X = I(a[0]); d.Y = I(a[1]); d.W = I(a[2]); d.H = I(a[3]); } else if (a.Length != 0) throw i.ArgError($"wrong number of arguments (given {a.Length}, expected 4)"); return null; });
        it.Def(RectC, "set", -1, (i, self, a, b) => { var d = D<RectData>(self); if (a.Length == 1) { var s = Rct(a[0]); d.X = s.X; d.Y = s.Y; d.W = s.W; d.H = s.H; } else { d.X = I(a[0]); d.Y = I(a[1]); d.W = I(a[2]); d.H = I(a[3]); } return self; });
        Attr<RectData>(RectC, "x", d => (long)d.X, (d, v) => d.X = I(v)); Attr<RectData>(RectC, "y", d => (long)d.Y, (d, v) => d.Y = I(v));
        Attr<RectData>(RectC, "width", d => (long)d.W, (d, v) => d.W = I(v)); Attr<RectData>(RectC, "height", d => (long)d.H, (d, v) => d.H = I(v));
        it.Def(RectC, "empty", 0, (i, self, a, b) => { var d = D<RectData>(self); d.X = d.Y = d.W = d.H = 0; return self; });
        it.Def(RectC, "==", 1, (i, self, a, b) => B(a[0] is RObject { Data: RectData o } && o.X == D<RectData>(self).X && o.Y == D<RectData>(self).Y && o.W == D<RectData>(self).W && o.H == D<RectData>(self).H));
        it.Def(RectC, "to_s", 0, (i, self, a, b) => { var d = D<RectData>(self); return new RString($"({d.X}, {d.Y}, {d.W}, {d.H})"); });
        it.Alias(RectC, "inspect", "to_s");
        it.Def(RectC, "_dump", -1, (i, self, a, b) => { var d = D<RectData>(self); var by = new byte[16]; BitConverter.GetBytes(d.X).CopyTo(by, 0); BitConverter.GetBytes(d.Y).CopyTo(by, 4); BitConverter.GetBytes(d.W).CopyTo(by, 8); BitConverter.GetBytes(d.H).CopyTo(by, 12); return Bin(by); });
        it.DefS(RectC, "_load", 1, (i, self, a, b) => { var by = it.RStr(a[0]).ToBytes(); return new RObject((RClass)self!) { Data = new RectData(BitConverter.ToInt32(by, 0), BitConverter.ToInt32(by, 4), BitConverter.ToInt32(by, 8), BitConverter.ToInt32(by, 12)) }; });
    }

    // ------------------------------------------------------------------ Table
    private void DefineTable()
    {
        TableC = it.DefineClass("Table", it.ObjectClass); TableC.Allocator = c => new RObject(c) { Data = new TableData() };
        void Init(TableData t, object?[] a)
        {
            var dim = a.Length; if (dim < 1 || dim > 3) throw it.ArgError("wrong number of arguments (given " + a.Length + ", expected 1..3)");
            try { t.Resize(dim, I(a[0]), dim > 1 ? I(a[1]) : 1, dim > 2 ? I(a[2]) : 1); }
            catch (ArgumentOutOfRangeException) { throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory"); }
        }
        it.Def(TableC, "initialize", -1, (i, self, a, b) => { Init(D<TableData>(self), a); return null; });
        it.Def(TableC, "resize", -1, (i, self, a, b) => { Init(D<TableData>(self), a); return self; });
        Attr<TableData>(TableC, "xsize", d => (long)d.XSize); Attr<TableData>(TableC, "ysize", d => (long)d.YSize); Attr<TableData>(TableC, "zsize", d => (long)d.ZSize);
        it.Def(TableC, "[]", -1, (i, self, a, b) =>
        {
            var t = D<TableData>(self);
            int x = I(a[0]), y = a.Length > 1 ? I(a[1]) : 0, z = a.Length > 2 ? I(a[2]) : 0;
            return t.InRange(x, y, z) ? (long)t.Cells[x + y * t.XSize + z * t.XSize * t.YSize] : null;
        });
        it.Def(TableC, "[]=", -1, (i, self, a, b) =>
        {
            var t = D<TableData>(self); var n = a.Length - 1;
            int x = I(a[0]), y = n > 1 ? I(a[1]) : 0, z = n > 2 ? I(a[2]) : 0;
            if (t.InRange(x, y, z)) t.Cells[x + y * t.XSize + z * t.XSize * t.YSize] = unchecked((short)I(a[n]));
            return a[n];
        });
        it.Def(TableC, "_dump", -1, (i, self, a, b) =>
        {
            var t = D<TableData>(self); var by = new byte[20 + t.Cells.Length * 2];
            BitConverter.GetBytes(t.Dim).CopyTo(by, 0); BitConverter.GetBytes(t.XSize).CopyTo(by, 4); BitConverter.GetBytes(t.YSize).CopyTo(by, 8); BitConverter.GetBytes(t.ZSize).CopyTo(by, 12); BitConverter.GetBytes(t.Cells.Length).CopyTo(by, 16);
            Buffer.BlockCopy(t.Cells, 0, by, 20, t.Cells.Length * 2);
            return Bin(by);
        });
        it.DefS(TableC, "_load", 1, (i, self, a, b) =>
        {
            var by = it.RStr(a[0]).ToBytes(); var t = new TableData();
            if (by.Length < 20) throw it.ArgError("marshal data too short");
            int dim = BitConverter.ToInt32(by, 0), x = BitConverter.ToInt32(by, 4), y = BitConverter.ToInt32(by, 8), z = BitConverter.ToInt32(by, 12), n = BitConverter.ToInt32(by, 16);
            if (x < 0 || y < 0 || z < 0 || (long)x * y * z != n || n < 0 || 20 + (long)n * 2 > by.Length) throw it.ArgError("corrupt table data");
            if (n > TableData.MaxCells) throw it.MakeError(it.NoMemoryErrorClass, "failed to allocate memory");
            t.Dim = dim; t.XSize = x; t.YSize = y; t.ZSize = z; t.Cells = new short[n]; Buffer.BlockCopy(by, 20, t.Cells, 0, n * 2);
            return new RObject((RClass)self!) { Data = t };
        });
    }

    // ------------------------------------------------------------------ Font
    private object? FontColorObj(FontData f) => new RObject(ColorC) { Data = f.Color };
    private void DefineFont()
    {
        FontC = it.DefineClass("Font", it.ObjectClass); FontC.Allocator = c => new RObject(c) { Data = w.FontDefaults.Copy() };
        it.Def(FontC, "initialize", -1, (i, self, a, b) =>
        {
            var f = D<FontData>(self);
            if (a.Length > 0 && a[0] != null) SetFontName(f, a[0]);
            if (a.Length > 1 && a[1] != null) f.Size = Math.Clamp(I(a[1]), 6, 96);
            return null;
        });
        Attr<FontData>(FontC, "name", f => f.NameObj ?? new RString(f.NameText), (f, v) => SetFontName(f, v));
        Attr<FontData>(FontC, "size", f => (long)f.Size, (f, v) => f.Size = Math.Clamp(I(v), 6, 96));
        Attr<FontData>(FontC, "bold", f => B(f.Bold), (f, v) => f.Bold = Interp.Truthy(v)); Attr<FontData>(FontC, "italic", f => B(f.Italic), (f, v) => f.Italic = Interp.Truthy(v));
        Attr<FontData>(FontC, "shadow", f => B(f.Shadow), (f, v) => f.Shadow = Interp.Truthy(v)); Attr<FontData>(FontC, "outline", f => B(f.Outline), (f, v) => f.Outline = Interp.Truthy(v));
        Attr<FontData>(FontC, "color", f => FontColorObj(f), (f, v) => { var c = Col(v); f.Color.Set(c.R, c.G, c.B, c.A); });
        Attr<FontData>(FontC, "out_color", f => new RObject(ColorC) { Data = f.OutColor }, (f, v) => { var c = Col(v); f.OutColor.Set(c.R, c.G, c.B, c.A); });
        it.DefS(FontC, "exist?", 1, (i, self, a, b) => Interp.True);
        var d = w.FontDefaults;
        it.DefS(FontC, "default_name", 0, (i, self, a, b) => d.NameObj ?? new RString(d.NameText)); it.DefS(FontC, "default_name=", 1, (i, self, a, b) => { SetFontName(d, a[0]); return a[0]; });
        it.DefS(FontC, "default_size", 0, (i, self, a, b) => (long)d.Size); it.DefS(FontC, "default_size=", 1, (i, self, a, b) => { d.Size = Math.Clamp(I(a[0]), 6, 96); return a[0]; });
        it.DefS(FontC, "default_bold", 0, (i, self, a, b) => B(d.Bold)); it.DefS(FontC, "default_bold=", 1, (i, self, a, b) => { d.Bold = Interp.Truthy(a[0]); return a[0]; });
        it.DefS(FontC, "default_italic", 0, (i, self, a, b) => B(d.Italic)); it.DefS(FontC, "default_italic=", 1, (i, self, a, b) => { d.Italic = Interp.Truthy(a[0]); return a[0]; });
        it.DefS(FontC, "default_shadow", 0, (i, self, a, b) => B(d.Shadow)); it.DefS(FontC, "default_shadow=", 1, (i, self, a, b) => { d.Shadow = Interp.Truthy(a[0]); return a[0]; });
        it.DefS(FontC, "default_outline", 0, (i, self, a, b) => B(d.Outline)); it.DefS(FontC, "default_outline=", 1, (i, self, a, b) => { d.Outline = Interp.Truthy(a[0]); return a[0]; });
        it.DefS(FontC, "default_color", 0, (i, self, a, b) => new RObject(ColorC) { Data = d.Color }); it.DefS(FontC, "default_color=", 1, (i, self, a, b) => { var c = Col(a[0]); d.Color.Set(c.R, c.G, c.B, c.A); return a[0]; });
        it.DefS(FontC, "default_out_color", 0, (i, self, a, b) => new RObject(ColorC) { Data = d.OutColor }); it.DefS(FontC, "default_out_color=", 1, (i, self, a, b) => { var c = Col(a[0]); d.OutColor.Set(c.R, c.G, c.B, c.A); return a[0]; });
    }

    private void SetFontName(FontData f, object? v)
    {
        f.NameObj = v;
        f.NameText = v switch { RString s => s.Value, RArray { L.Count: > 0 } ar when ar.L[0] is RString s0 => s0.Value, _ => f.NameText };
    }
}
