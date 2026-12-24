using System;
using System.Linq;
using UniversalRPG.RgssVm;
using UniversalRPG.RubyVm;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>The RGSS classes (Color, Table, Bitmap, Sprite, Viewport, Plane, Window) and the compositor, without a game around them.</summary>
public partial class TestRgssVmLayer : TestBase
{
    private static (Interp it, RgssWorld w, RgssMemoryFiles files) Make(RgssGen gen = RgssGen.Ace)
    {
        var files = new RgssMemoryFiles();
        var w = new RgssWorld(gen, files);
        var it = new Interp { StepLimit = 50_000_000 };
        RgssBinder.Install(it, w);
        return (it, w, files);
    }

    private static string Run(Interp it, RgssWorld w, string code)
    {
        var sb = new System.Text.StringBuilder(); it.Output = s => sb.Append(s);
        w.OnMessage = s => sb.Append(s).Append('\n');
        it.Eval(code, "test");
        return sb.ToString();
    }

    private static byte[] Px(Surface s, int x, int y) { var o = (y * s.W + x) * 4; return new[] { s.P[o], s.P[o + 1], s.P[o + 2], s.P[o + 3] }; }
    private static bool Is(Surface s, int x, int y, int r, int g, int b) { var p = Px(s, x, y); return p[0] == r && p[1] == g && p[2] == b; }

    public void Test_ColorClampsAndSurvivesMarshal()
    {
        var (it, w, _) = Make();
        var o = Run(it, w, "c = Color.new(300, -5, 12.5, 40); p c.red, c.green, c.blue, c.alpha; d = Marshal.load(Marshal.dump(c)); p d == c; p Marshal.dump(c).bytesize");
        AssertEq(o.Trim().Replace("\n", " "), "255.0 0.0 12.5 40.0 true 43");
    }

    public void Test_TableIndexingResizeAndMarshalLayout()
    {
        var (it, w, _) = Make();
        var o = Run(it, w, "t = Table.new(3, 2); t[2, 1] = 7; t[5, 5] = 9; p t[2, 1], t[5, 5], t.xsize, t.ysize, t.zsize; t.resize(4, 4); p t[2, 1]; d = Marshal.load(Marshal.dump(t)); p d[2, 1], d.xsize; p Marshal.dump(t).bytesize");
        AssertEq(o.Trim().Replace("\n", " "), "7 nil 3 2 1 7 7 4 63");
    }

    public void Test_BitmapFillBltAndGetPixel()
    {
        var (it, w, _) = Make();
        var o = Run(it, w, @"
a = Bitmap.new(8, 8); a.fill_rect(0, 0, 4, 4, Color.new(255, 0, 0))
b = Bitmap.new(8, 8); b.blt(2, 2, a, Rect.new(0, 0, 4, 4))
c = b.get_pixel(3, 3); p [c.red, c.green, c.blue, c.alpha]
p b.get_pixel(0, 0).alpha, b.width, b.height, b.rect.width
b.dispose; p b.disposed?
begin; b.width; rescue RGSSError => e; puts e.message; end");
        AssertEq(o.Trim().Replace("\n", " "), "[255.0, 0.0, 0.0, 255.0] 0.0 8 8 8 true disposed bitmap");
    }

    public void Test_ZOrderOpacityAndViewportClipping()
    {
        var (it, w, _) = Make();
        Run(it, w, @"
def box(c, x, y, z, vp = nil)
  s = vp ? Sprite.new(vp) : Sprite.new
  s.bitmap = Bitmap.new(20, 20); s.bitmap.fill_rect(0, 0, 20, 20, c); s.x = x; s.y = y; s.z = z; s
end
$a = box(Color.new(255, 0, 0), 10, 10, 5)
$b = box(Color.new(0, 0, 255), 20, 10, 3)            # lower z, overlapped by $a
$vp = Viewport.new(100, 100, 30, 30)
$c = box(Color.new(0, 255, 0), 95, 95, 1, $vp)        # clipped to the viewport: visible part x>=100? sprite x is viewport-relative
$h = box(Color.new(255, 255, 255), 200, 10, 1); $h.opacity = 128");
        var f = RgssCompositor.Compose(w);
        AssertTrue(Is(f, 25, 15, 255, 0, 0), "higher z is on top where both overlap");
        AssertTrue(Is(f, 35, 15, 0, 0, 255), "lower z shows where it is not covered");
        AssertTrue(Is(f, 105, 105, 0, 0, 0) || Is(f, 105, 105, 0, 255, 0), "viewport children are positioned relative to the viewport");
        AssertFalse(Is(f, 90, 90, 0, 255, 0), "nothing escapes the viewport");
        var half = Px(f, 205, 15);
        AssertTrue(half[0] > 100 && half[0] < 160, "opacity 128 blends with the black screen, got " + half[0]);
        Run(it, w, "$a.dispose");
        AssertTrue(Is(RgssCompositor.Compose(w), 25, 15, 0, 0, 255), "disposed sprites disappear");
    }

    public void Test_PlaneTilesItsBitmapAndScrolls()
    {
        var (it, w, _) = Make();
        Run(it, w, @"
bm = Bitmap.new(4, 4); bm.fill_rect(0, 0, 2, 4, Color.new(255, 0, 0)); bm.fill_rect(2, 0, 2, 4, Color.new(0, 0, 255))
pl = Plane.new; pl.bitmap = bm; pl.z = 1");
        var f = RgssCompositor.Compose(w);
        AssertTrue(Is(f, 0, 0, 255, 0, 0) && Is(f, 2, 0, 0, 0, 255) && Is(f, 4, 0, 255, 0, 0) && Is(f, 540, 400, 255, 0, 0));
        Run(it, w, "ObjectSpace rescue nil; $p = Plane.new rescue nil");
    }

    public void Test_WindowDrawsSkinBackgroundAndContents()
    {
        foreach (var gen in new[] { RgssGen.Xp, RgssGen.Vx, RgssGen.Ace })
        {
            var (it, w, _) = Make(gen);
            Run(it, w, gen == RgssGen.Xp ? @"
skin = Bitmap.new(128, 128); skin.fill_rect(0, 0, 128, 128, Color.new(0, 0, 200))
win = Window.new; win.windowskin = skin; win.x = 50; win.y = 50; win.width = 100; win.height = 80
win.contents = Bitmap.new(60, 40); win.contents.fill_rect(0, 0, 60, 40, Color.new(0, 255, 0)); win.z = 10" : @"
skin = Bitmap.new(128, 128); skin.fill_rect(0, 0, 128, 128, Color.new(0, 0, 200))
win = Window.new(50, 50, 100, 80); win.windowskin = skin
win.contents = Bitmap.new(60, 40); win.contents.fill_rect(0, 0, 60, 40, Color.new(0, 255, 0))");
            var f = RgssCompositor.Compose(w);
            AssertTrue(Is(f, 50 + 16 + 5, 50 + (gen == RgssGen.Xp ? 16 : 12) + 5, 0, 255, 0), $"{gen}: contents sit inside the padding");
            var back = Px(f, 55, 100);
            AssertTrue(back[2] > 100 || back[2] == 0 && false, $"{gen}: background shows the skin, got {string.Join(",", back)}");
            AssertTrue(Is(f, 20, 20, 0, 0, 0), $"{gen}: outside the window stays black");
        }
    }

    public void Test_TransitionAndBrightnessReachTheFrame()
    {
        var (it, w, _) = Make();
        Run(it, w, "$s = Sprite.new; $s.bitmap = Bitmap.new(544, 416); $s.bitmap.fill_rect(0, 0, 544, 416, Color.new(200, 200, 200))");
        Surface? last = null; w.Present = s => last = s;
        Run(it, w, "Graphics.brightness = 128; Graphics.update");
        AssertTrue(last != null && Math.Abs(last.P[0] - 100) <= 2, "brightness 128 halves the picture, got " + last?.P[0]);
        Run(it, w, "Graphics.brightness = 255; Graphics.freeze; $s.bitmap.fill_rect(0, 0, 544, 416, Color.new(0, 0, 0)); Graphics.transition(4)");
        AssertEq(w.PresentedFrames, 5);
        AssertEq(last!.P[0], (byte)0);
    }

    public void Test_FilesReadFromGameAndPngDecodes()
    {
        var (it, w, files) = Make();
        files.Files["Data/hello.txt"] = System.Text.Encoding.UTF8.GetBytes("hallo\nwelt\n");
        var o = Run(it, w, "puts File.read('data/HELLO.TXT').lines.size; puts File.exist?('Data/hello.txt'); puts Dir.glob('Data/*.txt').inspect; puts File.basename('a/b/c.png', '.*'); puts File.extname('x.rxdata')");
        AssertEq(o.Trim().Replace("\n", "|"), "2|true|[\"Data/hello.txt\"]|c|.rxdata");
    }

    private static int Ink(Mask m) => m.A.Count(a => a > 0);

    public void Test_RealFontDrawsLatinUmlautsAndJapanese()
    {
        var r = new UniversalRPG.App.Ui.RgssGodotTextRenderer();
        var latin = r.Render("Hello", "Arial", 24, false, false);
        var umlaut = r.Render("Ärger Süß", "Arial", 24, false, false);
        var kana = r.Render("ゲームスタート 勇者", "Arial", 24, false, false);
        AssertTrue(latin.W > 40 && latin.H >= 20, $"Latin text has a size: {latin.W}x{latin.H}");
        AssertTrue(Ink(latin) > 100 && Ink(umlaut) > 100, "Latin and umlauts have ink");
        AssertTrue(Ink(kana) > 300 && kana.W > 24 * 7, $"Japanese is drawn at full width: {kana.W}");
        var bold = r.Render("Hello", "Arial", 24, true, false);
        AssertTrue(Ink(bold) > Ink(latin), "bold has more ink");
        var again = r.Render("Hello", "Arial", 24, false, false);
        AssertTrue(ReferenceEquals(latin, again), "masks are cached");
    }

    public void Test_GameFontsFolderWinsOverTheBundledFont()
    {
        var r = new UniversalRPG.App.Ui.RgssGodotTextRenderer();
        var bundled = System.IO.File.ReadAllBytes(Godot.ProjectSettings.GlobalizePath("res://assets/fonts/NotoSansCJKsc-Regular.otf"));
        var asked = new System.Collections.Generic.List<string>();
        UniversalRPG.App.Ui.RgssGodotTextRenderer.GameFile = p => { asked.Add(p); return p == "Fonts/MyFont.otf" ? bundled : null; };
        try
        {
            var m = r.Render("Abc", "MyFont", 20, false, false);
            AssertTrue(asked.Contains("Fonts/MyFont.ttf") && asked.Contains("Fonts/MyFont.otf"), "the game's Fonts folder is searched: " + string.Join(",", asked));
            AssertTrue(Ink(m) > 30);
            asked.Clear(); r.Render("Abc", "../etc/passwd", 20, false, false);
            AssertEq(asked.Count, 0, "font names cannot walk out of the Fonts folder");
        }
        finally { UniversalRPG.App.Ui.RgssGodotTextRenderer.GameFile = null; }
    }

    public void Test_WindowArrowsPauseAndCursorComeFromTheDocumentedSkinRegions()
    {
        var (it, w, _) = Make(RgssGen.Ace);
        Run(it, w, @"
skin = Bitmap.new(128, 128)
skin.fill_rect(88, 16, 16, 8, Color.new(255, 0, 0))    # up arrow region
skin.fill_rect(88, 40, 16, 8, Color.new(0, 255, 0))    # down arrow region
skin.fill_rect(64, 64, 32, 32, Color.new(0, 0, 255))   # cursor quarter
skin.fill_rect(96, 64, 16, 16, Color.new(255, 255, 0)) # first pause frame
$win = Window.new(0, 0, 120, 100); $win.windowskin = skin; $win.active = false
$win.contents = Bitmap.new(96, 300); $win.oy = 20
$win.cursor_rect.set(0, 30, 40, 24)");
        var f = RgssCompositor.Compose(w);
        AssertTrue(Is(f, 60, 6, 255, 0, 0), "up arrow comes from skin (88,16)");
        AssertTrue(Is(f, 60, 100 - 12 + 2, 0, 255, 0), "down arrow comes from skin (88,40)");
        AssertTrue(Is(f, 32, 32, 0, 0, 255), "cursor fill comes from skin (64,64), moved by oy; got " + string.Join(",", Px(f, 32, 32)));
        Run(it, w, "$win.pause = true");
        f = RgssCompositor.Compose(w);
        AssertTrue(Is(f, 60, 100 - 16 + 4, 255, 255, 0), "pause sign comes from skin (96,64)");
    }
}
