using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

public sealed partial class RgssBinder
{
    // ------------------------------------------------------------------ Bitmap
    private object? NewBitmapObj(Surface s)
    {
        var o = new RObject(BitmapC) { Data = new BitmapData { S = s, Font = w.FontDefaults.Copy() } };
        return o;
    }

    private void DefineBitmap()
    {
        BitmapC = it.DefineClass("Bitmap", it.ObjectClass); BitmapC.Allocator = c => new RObject(c) { Data = new BitmapData() };
        it.Def(BitmapC, "initialize", -1, (i, self, a, b) =>
        {
            var bd = D<BitmapData>(self); bd.Font = w.FontDefaults.Copy();
            try
            {
                if (a.Length == 1) bd.S = w.LoadImage(it.RStr(a[0]).Value);
                else if (a.Length == 2) bd.S = new Surface(Math.Max(1, I(a[0])), Math.Max(1, I(a[1])));
                else throw i.ArgError($"wrong number of arguments (given {a.Length}, expected 1..2)");
            }
            catch (ArgumentException e) { throw i.MakeError(RgssErrorC, e.Message); }
            catch (OutOfMemoryException) { throw i.MakeError(i.NoMemoryErrorClass, "failed to allocate memory"); }
            catch (InvalidOperationException e) { throw i.MakeError(RgssErrorC, e.Message); }
            return null;
        });
        it.Def(BitmapC, "width", 0, (i, self, a, b) => (long)Bm(self).Width); it.Def(BitmapC, "height", 0, (i, self, a, b) => (long)Bm(self).Height);
        it.Def(BitmapC, "rect", 0, (i, self, a, b) => NewRectObj(0, 0, Bm(self).Width, Bm(self).Height));
        it.Def(BitmapC, "dispose", 0, (i, self, a, b) => { D<BitmapData>(self).S = null; return null; });
        it.Def(BitmapC, "disposed?", 0, (i, self, a, b) => B(D<BitmapData>(self).Disposed));
        it.Def(BitmapC, "clear", 0, (i, self, a, b) => { Bm(self).S!.Clear(); return null; });
        it.Def(BitmapC, "clone", 0, (i, self, a, b) => { var bd = Bm(self); var n = (RObject)NewBitmapObj(bd.S!.Copy())!; ((BitmapData)n.Data!).Font = bd.Font.Copy(); return n; });
        it.Alias(BitmapC, "dup", "clone");
        it.Def(BitmapC, "blt", -1, (i, self, a, b) =>
        {
            var d = Bm(self); var src = BmpArg(a[2])!; var r = Rct(a[3]);
            d.S!.Blt(I(a[0]), I(a[1]), src.S!, r.X, r.Y, r.W, r.H, a.Length > 4 ? Math.Clamp(I(a[4]), 0, 255) : 255); return null;
        });
        it.Def(BitmapC, "stretch_blt", -1, (i, self, a, b) =>
        {
            var d = Bm(self); var dr = Rct(a[0]); var src = BmpArg(a[1])!; var r = Rct(a[2]);
            d.S!.StretchBlt(dr.X, dr.Y, dr.W, dr.H, src.S!, r.X, r.Y, r.W, r.H, a.Length > 3 ? Math.Clamp(I(a[3]), 0, 255) : 255); return null;
        });
        it.Def(BitmapC, "fill_rect", -1, (i, self, a, b) =>
        {
            var d = Bm(self);
            if (a.Length == 2) { var r = Rct(a[0]); d.S!.FillRect(r.X, r.Y, r.W, r.H, Col(a[1])); } else d.S!.FillRect(I(a[0]), I(a[1]), I(a[2]), I(a[3]), Col(a[4]));
            return null;
        });
        it.Def(BitmapC, "clear_rect", -1, (i, self, a, b) =>
        {
            var d = Bm(self);
            if (a.Length == 1) { var r = Rct(a[0]); d.S!.ClearRect(r.X, r.Y, r.W, r.H); } else d.S!.ClearRect(I(a[0]), I(a[1]), I(a[2]), I(a[3]));
            return null;
        });
        it.Def(BitmapC, "get_pixel", 2, (i, self, a, b) => NewColor(Bm(self).S!.GetPixel(I(a[0]), I(a[1]))));
        it.Def(BitmapC, "set_pixel", 3, (i, self, a, b) => { Bm(self).S!.SetPixel(I(a[0]), I(a[1]), Col(a[2])); return null; });
        it.Def(BitmapC, "hue_change", 1, (i, self, a, b) => { Bm(self).S!.HueChange(I(a[0])); return null; });
        it.Def(BitmapC, "gradient_fill_rect", -1, (i, self, a, b) =>
        {
            var d = Bm(self);
            if (a.Length >= 3 && a[0] is RObject { Data: RectData r }) d.S!.GradientFillRect(r.X, r.Y, r.W, r.H, Col(a[1]), Col(a[2]), a.Length > 3 && Interp.Truthy(a[3]));
            else d.S!.GradientFillRect(I(a[0]), I(a[1]), I(a[2]), I(a[3]), Col(a[4]), Col(a[5]), a.Length > 6 && Interp.Truthy(a[6]));
            return null;
        });
        it.Def(BitmapC, "blur", 0, (i, self, a, b) => { Bm(self).S!.Blur(); return null; });
        it.Def(BitmapC, "radial_blur", 2, (i, self, a, b) => { Bm(self).S!.Blur(); return null; });
        it.Def(BitmapC, "font", 0, (i, self, a, b) => { var bd = Bm(self); return bd.FontObj ??= new RObject(FontC) { Data = bd.Font }; });
        it.Def(BitmapC, "font=", 1, (i, self, a, b) =>
        {
            var bd = Bm(self); var f = D<FontData>(a[0]); var c = f.Copy(); bd.Font.NameObj = c.NameObj; bd.Font.NameText = c.NameText; bd.Font.Size = c.Size; bd.Font.Bold = c.Bold; bd.Font.Italic = c.Italic; bd.Font.Shadow = c.Shadow; bd.Font.Outline = c.Outline;
            bd.Font.Color.Set(c.Color.R, c.Color.G, c.Color.B, c.Color.A); bd.Font.OutColor.Set(c.OutColor.R, c.OutColor.G, c.OutColor.B, c.OutColor.A); return a[0];
        });
        it.Def(BitmapC, "draw_text", -1, (i, self, a, b) =>
        {
            var d = Bm(self); int x, y, wd, h, align = 0; string text;
            if (a[0] is RObject { Data: RectData r }) { x = r.X; y = r.Y; wd = r.W; h = r.H; text = it.ToStr(a[1]); if (a.Length > 2) align = I(a[2]); }
            else { x = I(a[0]); y = I(a[1]); wd = I(a[2]); h = I(a[3]); text = it.ToStr(a[4]); if (a.Length > 5) align = I(a[5]); }
            RgssText.Draw(d.S!, x, y, wd, h, text, align, d.Font, d.Font.Outline && w.Gen == RgssGen.Ace, d.Font.Shadow);
            return null;
        });
        it.Def(BitmapC, "text_size", 1, (i, self, a, b) => { var d = Bm(self); var r = RgssText.Measure(it.ToStr(a[0]), d.Font); return NewRectObj(0, 0, r.W, r.H); });
    }

    // ------------------------------------------------------------------ Viewport / Sprite
    private ViewportData? VpArg(object? o) => o == null ? null : ((o as RObject)?.Data as ViewportData ?? throw it.TypeError($"wrong argument type {it.ClassOf(o).Name} (expected Viewport)"));

    private void DefineViewportSprite()
    {
        ViewportC = it.DefineClass("Viewport", it.ObjectClass); ViewportC.Allocator = c => new RObject(c) { Data = new ViewportData() };
        it.Def(ViewportC, "initialize", -1, (i, self, a, b) =>
        {
            var v = D<ViewportData>(self); v.Self = (RObject)self!;
            v.ColorObj = NewColorObj(); v.ToneObj = NewToneObj();
            v.RectObj = a.Length >= 4 ? NewRectObj(I(a[0]), I(a[1]), I(a[2]), I(a[3])) : a.Length == 1 && a[0] is RObject { Data: RectData r0 } ? NewRectObj(r0.X, r0.Y, r0.W, r0.H) : NewRectObj(0, 0, w.Width, w.Height);
            w.Register(v); return null;
        });
        AttrD<ViewportData>(ViewportC, "rect", v => v.RectObj, (v, o) => { var r = Rct(o); v.Rect.X = r.X; v.Rect.Y = r.Y; v.Rect.W = r.W; v.Rect.H = r.H; });
        AttrD<ViewportData>(ViewportC, "visible", v => B(v.Visible), (v, o) => v.Visible = Interp.Truthy(o));
        AttrD<ViewportData>(ViewportC, "z", v => (long)v.Z, (v, o) => v.Z = I(o));
        AttrD<ViewportData>(ViewportC, "ox", v => (long)v.Ox, (v, o) => v.Ox = I(o)); AttrD<ViewportData>(ViewportC, "oy", v => (long)v.Oy, (v, o) => v.Oy = I(o));
        AttrD<ViewportData>(ViewportC, "color", v => v.ColorObj, (v, o) => { var c = Col(o); v.Color.Set(c.R, c.G, c.B, c.A); });
        AttrD<ViewportData>(ViewportC, "tone", v => v.ToneObj, (v, o) => { var t = Ton(o); v.Tone.Set(t.R, t.G, t.B, t.Gray); });
        it.Def(ViewportC, "flash", 2, (i, self, a, b) => { var v = Dd<ViewportData>(self); v.FlashColor = a[0] == null ? null : Col(a[0]).Copy(); v.FlashDuration = I(a[1]); v.FlashCount = 0; return null; });
        it.Def(ViewportC, "update", 0, (i, self, a, b) => null);
        it.Def(ViewportC, "dispose", 0, (i, self, a, b) => { var v = D<ViewportData>(self); if (!v.Disposed) { foreach (var d in w.Drawables.Where(x => ReferenceEquals(x.Viewport, v)).ToList()) { } w.Remove(v); } return null; });
        it.Def(ViewportC, "disposed?", 0, (i, self, a, b) => B(D<ViewportData>(self).Disposed));

        SpriteC = it.DefineClass("Sprite", it.ObjectClass); SpriteC.Allocator = c => new RObject(c) { Data = new SpriteData() };
        it.Def(SpriteC, "initialize", -1, (i, self, a, b) =>
        {
            var s = D<SpriteData>(self); s.Self = (RObject)self!;
            s.SrcRectObj = NewRectObj(); s.ColorObj = NewColorObj(); s.ToneObj = NewToneObj();
            if (a.Length > 0) s.Viewport = VpArg(a[0]);
            w.Register(s); return null;
        });
        AttrD<SpriteData>(SpriteC, "bitmap", s => s.BitmapObj, (s, o) =>
        {
            s.BitmapObj = o as RObject; s.Bitmap = BmpArg(o);
            if (s.Bitmap != null) { var r = s.SrcRect; r.X = 0; r.Y = 0; r.W = s.Bitmap.Width; r.H = s.Bitmap.Height; }
        });
        AttrD<SpriteData>(SpriteC, "src_rect", s => s.SrcRectObj, (s, o) => { var r = Rct(o); s.SrcRect.X = r.X; s.SrcRect.Y = r.Y; s.SrcRect.W = r.W; s.SrcRect.H = r.H; });
        AttrD<SpriteData>(SpriteC, "viewport", s => s.Viewport?.Self, (s, o) => s.Viewport = VpArg(o));
        AttrD<SpriteData>(SpriteC, "visible", s => B(s.Visible), (s, o) => s.Visible = Interp.Truthy(o));
        AttrD<SpriteData>(SpriteC, "x", s => (long)s.X, (s, o) => s.X = I(o)); AttrD<SpriteData>(SpriteC, "y", s => (long)s.Y, (s, o) => s.Y = I(o)); AttrD<SpriteData>(SpriteC, "z", s => (long)s.Z, (s, o) => s.Z = I(o));
        AttrD<SpriteData>(SpriteC, "ox", s => (long)s.Ox, (s, o) => s.Ox = I(o)); AttrD<SpriteData>(SpriteC, "oy", s => (long)s.Oy, (s, o) => s.Oy = I(o));
        AttrD<SpriteData>(SpriteC, "zoom_x", s => s.ZoomX, (s, o) => s.ZoomX = F(o)); AttrD<SpriteData>(SpriteC, "zoom_y", s => s.ZoomY, (s, o) => s.ZoomY = F(o));
        AttrD<SpriteData>(SpriteC, "angle", s => s.Angle, (s, o) => s.Angle = F(o));
        AttrD<SpriteData>(SpriteC, "mirror", s => B(s.Mirror), (s, o) => s.Mirror = Interp.Truthy(o));
        AttrD<SpriteData>(SpriteC, "bush_depth", s => (long)s.BushDepth, (s, o) => s.BushDepth = I(o));
        AttrD<SpriteData>(SpriteC, "bush_opacity", s => (long)s.BushOpacity, (s, o) => s.BushOpacity = Math.Clamp(I(o), 0, 255));
        AttrD<SpriteData>(SpriteC, "opacity", s => (long)s.Opacity, (s, o) => s.Opacity = Math.Clamp(I(o), 0, 255));
        AttrD<SpriteData>(SpriteC, "blend_type", s => (long)(int)s.Blend, (s, o) => s.Blend = (BlendMode)Math.Clamp(I(o), 0, 2));
        AttrD<SpriteData>(SpriteC, "color", s => s.ColorObj, (s, o) => { var c = Col(o); s.Color.Set(c.R, c.G, c.B, c.A); });
        AttrD<SpriteData>(SpriteC, "tone", s => s.ToneObj, (s, o) => { var t = Ton(o); s.Tone.Set(t.R, t.G, t.B, t.Gray); });
        AttrD<SpriteData>(SpriteC, "wave_amp", s => (long)s.WaveAmp, (s, o) => s.WaveAmp = I(o)); AttrD<SpriteData>(SpriteC, "wave_length", s => (long)s.WaveLength, (s, o) => s.WaveLength = I(o));
        AttrD<SpriteData>(SpriteC, "wave_speed", s => (long)s.WaveSpeed, (s, o) => s.WaveSpeed = I(o)); AttrD<SpriteData>(SpriteC, "wave_phase", s => s.WavePhase, (s, o) => s.WavePhase = F(o));
        it.Def(SpriteC, "width", 0, (i, self, a, b) => (long)Dd<SpriteData>(self).SrcRect.W); it.Def(SpriteC, "height", 0, (i, self, a, b) => (long)Dd<SpriteData>(self).SrcRect.H);
        it.Def(SpriteC, "flash", 2, (i, self, a, b) => { var s = Dd<SpriteData>(self); s.FlashColor = a[0] == null ? null : Col(a[0]).Copy(); s.FlashDuration = I(a[1]); s.FlashCount = 0; return null; });
        it.Def(SpriteC, "update", 0, (i, self, a, b) => { Dd<SpriteData>(self); return null; });
        it.Def(SpriteC, "dispose", 0, (i, self, a, b) => { var s = D<SpriteData>(self); if (!s.Disposed) w.Remove(s); return null; });
        it.Def(SpriteC, "disposed?", 0, (i, self, a, b) => B(D<SpriteData>(self).Disposed));
    }

    // ------------------------------------------------------------------ Plane / Window
    private void DefinePlaneWindow()
    {
        PlaneC = it.DefineClass("Plane", it.ObjectClass); PlaneC.Allocator = c => new RObject(c) { Data = new PlaneData() };
        it.Def(PlaneC, "initialize", -1, (i, self, a, b) => { var p = D<PlaneData>(self); p.Self = (RObject)self!; p.ColorObj = NewColorObj(); p.ToneObj = NewToneObj(); if (a.Length > 0) p.Viewport = VpArg(a[0]); w.Register(p); return null; });
        AttrD<PlaneData>(PlaneC, "bitmap", p => p.BitmapObj, (p, o) => { p.BitmapObj = o as RObject; p.Bitmap = BmpArg(o); });
        AttrD<PlaneData>(PlaneC, "viewport", p => p.Viewport?.Self, (p, o) => p.Viewport = VpArg(o));
        AttrD<PlaneData>(PlaneC, "visible", p => B(p.Visible), (p, o) => p.Visible = Interp.Truthy(o));
        AttrD<PlaneData>(PlaneC, "z", p => (long)p.Z, (p, o) => p.Z = I(o));
        AttrD<PlaneData>(PlaneC, "ox", p => (long)p.Ox, (p, o) => p.Ox = I(o)); AttrD<PlaneData>(PlaneC, "oy", p => (long)p.Oy, (p, o) => p.Oy = I(o));
        AttrD<PlaneData>(PlaneC, "zoom_x", p => p.ZoomX, (p, o) => p.ZoomX = F(o)); AttrD<PlaneData>(PlaneC, "zoom_y", p => p.ZoomY, (p, o) => p.ZoomY = F(o));
        AttrD<PlaneData>(PlaneC, "opacity", p => (long)p.Opacity, (p, o) => p.Opacity = Math.Clamp(I(o), 0, 255));
        AttrD<PlaneData>(PlaneC, "blend_type", p => (long)(int)p.Blend, (p, o) => p.Blend = (BlendMode)Math.Clamp(I(o), 0, 2));
        AttrD<PlaneData>(PlaneC, "color", p => p.ColorObj, (p, o) => { var c = Col(o); p.Color.Set(c.R, c.G, c.B, c.A); });
        AttrD<PlaneData>(PlaneC, "tone", p => p.ToneObj, (p, o) => { var t = Ton(o); p.Tone.Set(t.R, t.G, t.B, t.Gray); });
        it.Def(PlaneC, "dispose", 0, (i, self, a, b) => { var p = D<PlaneData>(self); if (!p.Disposed) w.Remove(p); return null; });
        it.Def(PlaneC, "disposed?", 0, (i, self, a, b) => B(D<PlaneData>(self).Disposed));

        WindowC = it.DefineClass("Window", it.ObjectClass); WindowC.Allocator = c => new RObject(c) { Data = new WindowData() };
        it.Def(WindowC, "initialize", -1, (i, self, a, b) =>
        {
            var wd = D<WindowData>(self); wd.Self = (RObject)self!; wd.CursorRectObj = NewRectObj(); wd.ToneObj = NewToneObj();
            if (a.Length == 1 || (a.Length > 0 && a[0] is RObject { Data: ViewportData })) wd.Viewport = VpArg(a[0]);
            else if (a.Length >= 4) { wd.X = I(a[0]); wd.Y = I(a[1]); wd.Width = I(a[2]); wd.Height = I(a[3]); }
            wd.Padding = 12; wd.PaddingBottom = 12; wd.Z = w.Gen == RgssGen.Xp ? 0 : 100;
            if (w.Gen != RgssGen.Xp)
            {
                wd.Opacity = 255;
                // VX and Ace start a window with an empty contents bitmap (XP with none).
                var bmp = (RObject)NewBitmapObj(new Surface(Math.Max(1, wd.Width - 2 * wd.Padding), Math.Max(1, wd.Height - 2 * wd.PaddingBottom)))!;
                wd.ContentsObj = bmp; wd.Contents = BmpArg(bmp);
            }
            w.Register(wd); return null;
        });
        AttrD<WindowData>(WindowC, "windowskin", x => x.SkinObj, (x, o) => { x.SkinObj = o as RObject; x.Skin = BmpArg(o); });
        AttrD<WindowData>(WindowC, "contents", x => x.ContentsObj, (x, o) => { x.ContentsObj = o as RObject; x.Contents = BmpArg(o); });
        AttrD<WindowData>(WindowC, "cursor_rect", x => x.CursorRectObj, (x, o) => { var r = Rct(o); x.CursorRect.X = r.X; x.CursorRect.Y = r.Y; x.CursorRect.W = r.W; x.CursorRect.H = r.H; });
        AttrD<WindowData>(WindowC, "viewport", x => x.Viewport?.Self, (x, o) => x.Viewport = VpArg(o));
        AttrD<WindowData>(WindowC, "active", x => B(x.Active), (x, o) => x.Active = Interp.Truthy(o));
        AttrD<WindowData>(WindowC, "visible", x => B(x.Visible), (x, o) => x.Visible = Interp.Truthy(o));
        AttrD<WindowData>(WindowC, "arrows_visible", x => B(x.ArrowsVisible), (x, o) => x.ArrowsVisible = Interp.Truthy(o));
        AttrD<WindowData>(WindowC, "pause", x => B(x.Pause), (x, o) => x.Pause = Interp.Truthy(o));
        AttrD<WindowData>(WindowC, "stretch", x => B(x.Stretch), (x, o) => x.Stretch = Interp.Truthy(o));
        AttrD<WindowData>(WindowC, "x", x => (long)x.X, (x, o) => x.X = I(o)); AttrD<WindowData>(WindowC, "y", x => (long)x.Y, (x, o) => x.Y = I(o));
        AttrD<WindowData>(WindowC, "width", x => (long)x.Width, (x, o) => x.Width = Math.Max(0, I(o))); AttrD<WindowData>(WindowC, "height", x => (long)x.Height, (x, o) => x.Height = Math.Max(0, I(o)));
        AttrD<WindowData>(WindowC, "z", x => (long)x.Z, (x, o) => x.Z = I(o));
        AttrD<WindowData>(WindowC, "ox", x => (long)x.Ox, (x, o) => x.Ox = I(o)); AttrD<WindowData>(WindowC, "oy", x => (long)x.Oy, (x, o) => x.Oy = I(o));
        AttrD<WindowData>(WindowC, "padding", x => (long)x.Padding, (x, o) => { x.Padding = Math.Max(0, I(o)); x.PaddingBottom = x.Padding; });
        AttrD<WindowData>(WindowC, "padding_bottom", x => (long)x.PaddingBottom, (x, o) => x.PaddingBottom = Math.Max(0, I(o)));
        AttrD<WindowData>(WindowC, "opacity", x => (long)x.Opacity, (x, o) => x.Opacity = Math.Clamp(I(o), 0, 255));
        AttrD<WindowData>(WindowC, "back_opacity", x => (long)x.BackOpacity, (x, o) => x.BackOpacity = Math.Clamp(I(o), 0, 255));
        AttrD<WindowData>(WindowC, "contents_opacity", x => (long)x.ContentsOpacity, (x, o) => x.ContentsOpacity = Math.Clamp(I(o), 0, 255));
        AttrD<WindowData>(WindowC, "openness", x => (long)x.Openness, (x, o) => x.Openness = Math.Clamp(I(o), 0, 255));
        AttrD<WindowData>(WindowC, "tone", x => x.ToneObj, (x, o) => { var t = Ton(o); x.Tone.Set(t.R, t.G, t.B, t.Gray); });
        it.Def(WindowC, "move", 4, (i, self, a, b) => { var x = Dd<WindowData>(self); x.X = I(a[0]); x.Y = I(a[1]); x.Width = Math.Max(0, I(a[2])); x.Height = Math.Max(0, I(a[3])); return null; });
        it.Def(WindowC, "open?", 0, (i, self, a, b) => B(Dd<WindowData>(self).Openness >= 255)); it.Def(WindowC, "close?", 0, (i, self, a, b) => B(Dd<WindowData>(self).Openness <= 0));
        it.Def(WindowC, "update", 0, (i, self, a, b) => { Dd<WindowData>(self); return null; });
        it.Def(WindowC, "dispose", 0, (i, self, a, b) => { var x = D<WindowData>(self); if (!x.Disposed) w.Remove(x); return null; });
        it.Def(WindowC, "disposed?", 0, (i, self, a, b) => B(D<WindowData>(self).Disposed));
    }

    // ------------------------------------------------------------------ Tilemap
    private void DefineTilemap()
    {
        TilemapC = it.DefineClass("Tilemap", it.ObjectClass); TilemapC.Allocator = c => new RObject(c) { Data = new TilemapData() };
        it.Def(TilemapC, "initialize", -1, (i, self, a, b) => { var t = D<TilemapData>(self); t.Self = (RObject)self!; if (a.Length > 0) t.Viewport = VpArg(a[0]); w.Register(t); return null; });
        AttrD<TilemapData>(TilemapC, "tileset", t => t.TilesetObj, (t, o) => { t.TilesetObj = o as RObject; t.Tileset = BmpArg(o); });
        AttrD<TilemapData>(TilemapC, "autotiles", t => t.AutotilesArr);
        AttrD<TilemapData>(TilemapC, "bitmaps", t => t.BitmapsArr);
        AttrD<TilemapData>(TilemapC, "map_data", t => t.MapDataObj, (t, o) => t.MapDataObj = o as RObject);
        AttrD<TilemapData>(TilemapC, "priorities", t => t.PrioritiesObj, (t, o) => t.PrioritiesObj = o as RObject);
        AttrD<TilemapData>(TilemapC, "flags", t => t.FlagsObj, (t, o) => t.FlagsObj = o as RObject);
        AttrD<TilemapData>(TilemapC, "passages", t => t.FlagsObj, (t, o) => t.FlagsObj = o as RObject);
        AttrD<TilemapData>(TilemapC, "viewport", t => t.Viewport?.Self, (t, o) => t.Viewport = VpArg(o));
        AttrD<TilemapData>(TilemapC, "visible", t => B(t.Visible), (t, o) => t.Visible = Interp.Truthy(o));
        AttrD<TilemapData>(TilemapC, "ox", t => (long)t.Ox, (t, o) => t.Ox = I(o)); AttrD<TilemapData>(TilemapC, "oy", t => (long)t.Oy, (t, o) => t.Oy = I(o));
        it.Def(TilemapC, "update", 0, (i, self, a, b) => { Dd<TilemapData>(self); return null; });
        it.Def(TilemapC, "dispose", 0, (i, self, a, b) => { var t = D<TilemapData>(self); if (!t.Disposed) w.Remove(t); return null; });
        it.Def(TilemapC, "disposed?", 0, (i, self, a, b) => B(D<TilemapData>(self).Disposed));
    }
}
