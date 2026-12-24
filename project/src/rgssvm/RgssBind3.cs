using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UniversalRPG.Rgss;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

public sealed partial class RgssBinder
{
    private static readonly string[] ButtonNames =
    {
        "DOWN", "LEFT", "RIGHT", "UP", "A", "B", "C", "X", "Y", "Z", "L", "R", "SHIFT", "CTRL", "ALT", "F5", "F6", "F7", "F8", "F9",
    };
    private static readonly int[] ButtonValues = { 2, 4, 6, 8, 11, 12, 13, 14, 15, 16, 17, 18, 21, 22, 23, 25, 26, 27, 28, 29 };

    private int Button(object? o)
    {
        if (o is long l) return (int)l;
        if (o is RSymbol s) { var ix = Array.IndexOf(ButtonNames, s.Name); if (ix >= 0) return ButtonValues[ix]; }
        throw it.ArgError("invalid button: " + it.Inspect(o));
    }

    private void DefineGraphicsInputAudio()
    {
        var G = it.DefineModule("Graphics");
        it.DefS(G, "update", 0, (i, self, a, b) => { w.UpdateFrame(); return null; });
        it.DefS(G, "wait", 1, (i, self, a, b) => { var n = Math.Min(I(a[0]), 100000); for (var k = 0; k < n; k++) w.UpdateFrame(); return null; });
        it.DefS(G, "freeze", 0, (i, self, a, b) => { w.Frozen = RgssCompositor.Compose(w); w.TransitionFrames = 0; return null; });
        it.DefS(G, "transition", -1, (i, self, a, b) =>
        {
            var d = a.Length > 0 ? Math.Min(Math.Max(0, I(a[0])), 1000) : 10;
            var file = a.Length > 1 ? it.RStr(a[1]).Value : "";
            w.TransitionVague = a.Length > 2 ? Math.Max(1, I(a[2])) : 40;
            if (w.Frozen == null) { for (var k = 0; k < d; k++) w.UpdateFrame(); return null; }
            if (d == 0) { w.Frozen = null; return null; }
            w.TransitionMask = null;
            if (file.Length > 0) { try { w.TransitionMask = w.LoadImage(file); } catch (RubyError) { } }
            w.TransitionFrames = d; w.TransitionStep = 0;
            for (var k = 0; k < d && w.TransitionFrames > 0; k++) w.UpdateFrame();
            w.TransitionFrames = 0; w.Frozen = null; w.TransitionMask = null;
            return null;
        });
        it.DefS(G, "fadeout", 1, (i, self, a, b) => { var d = Math.Max(1, Math.Min(I(a[0]), 1000)); var start = w.Brightness; for (var k = 1; k <= d; k++) { w.Brightness = start - start * k / d; w.UpdateFrame(); } w.Brightness = 0; return null; });
        it.DefS(G, "fadein", 1, (i, self, a, b) => { var d = Math.Max(1, Math.Min(I(a[0]), 1000)); var start = w.Brightness; for (var k = 1; k <= d; k++) { w.Brightness = start + (255 - start) * k / d; w.UpdateFrame(); } w.Brightness = 255; return null; });
        it.DefS(G, "brightness", 0, (i, self, a, b) => (long)w.Brightness); it.DefS(G, "brightness=", 1, (i, self, a, b) => { w.Brightness = Math.Clamp(I(a[0]), 0, 255); return a[0]; });
        it.DefS(G, "frame_rate", 0, (i, self, a, b) => (long)w.FrameRate); it.DefS(G, "frame_rate=", 1, (i, self, a, b) => { w.FrameRate = Math.Clamp(I(a[0]), w.Gen == RgssGen.Xp ? 10 : 10, w.Gen == RgssGen.Xp ? 120 : 120); return a[0]; });
        it.DefS(G, "frame_count", 0, (i, self, a, b) => (long)w.FrameCount); it.DefS(G, "frame_count=", 1, (i, self, a, b) => { w.FrameCount = I(a[0]); return a[0]; });
        it.DefS(G, "frame_reset", 0, (i, self, a, b) => null);
        it.DefS(G, "play_movie", 1, (i, self, a, b) => null);
        it.DefS(G, "snap_to_bitmap", 0, (i, self, a, b) => NewBitmapObj(w.Frozen != null ? w.Frozen.Copy() : RgssCompositor.Compose(w)));
        it.DefS(G, "width", 0, (i, self, a, b) => (long)w.Width); it.DefS(G, "height", 0, (i, self, a, b) => (long)w.Height);
        it.DefS(G, "resize_screen", 2, (i, self, a, b) => { w.Width = Math.Clamp(I(a[0]), 640 > 0 ? 160 : 0, 1920); w.Height = Math.Clamp(I(a[1]), 120, 1080); return null; });
        it.DefS(G, "wait_vsync", 0, (i, self, a, b) => null);

        var In = it.DefineModule("Input");
        for (var k = 0; k < ButtonNames.Length; k++) In.Consts[ButtonNames[k]] = (long)ButtonValues[k];
        it.DefS(In, "update", 0, (i, self, a, b) => { w.Input.Update(); return null; });
        it.DefS(In, "trigger?", 1, (i, self, a, b) => B(w.Input.Trigger(Button(a[0])))); it.DefS(In, "press?", 1, (i, self, a, b) => B(w.Input.Press(Button(a[0]))));
        it.DefS(In, "repeat?", 1, (i, self, a, b) => B(w.Input.Repeat(Button(a[0])))); it.DefS(In, "release?", 1, (i, self, a, b) => B(w.Input.Release(Button(a[0]))));
        it.DefS(In, "dir4", 0, (i, self, a, b) => (long)w.Input.Dir4()); it.DefS(In, "dir8", 0, (i, self, a, b) => (long)w.Input.Dir8());

        var A = it.DefineModule("Audio");
        foreach (var kind in new[] { "bgm", "bgs", "me", "se" })
        {
            var k = kind;
            it.DefS(A, k + "_play", -1, (i, self, a, b) => { w.Audio.Play(k, it.RStr(a[0]).Value, a.Length > 1 ? Math.Clamp(I(a[1]), 0, 100) : 100, a.Length > 2 ? Math.Clamp(I(a[2]), 50, 150) : 100, a.Length > 3 ? Math.Max(0, I(a[3])) : 0); return null; });
            it.DefS(A, k + "_stop", 0, (i, self, a, b) => { w.Audio.Stop(k); return null; });
            it.DefS(A, k + "_fade", 1, (i, self, a, b) => { w.Audio.Fade(k, Math.Max(0, I(a[0]))); return null; });
        }
        it.DefS(A, "bgm_pos", 0, (i, self, a, b) => 0L); it.DefS(A, "bgs_pos", 0, (i, self, a, b) => 0L);
        it.DefS(A, "setup_midi", 0, (i, self, a, b) => null);
    }

    private void DefineKernel()
    {
        var K = it.KernelModule;
        it.DefPrivate(K, "load_data", 1, (i, self, a, b) =>
        {
            var path = it.RStr(a[0]).Value; var bytes = w.Files.Read(path);
            if (bytes == null) throw i.MakeError(i.ENOENTClass, "No such file or directory - " + path);
            return i.Send(i.ObjectClass.Consts["Marshal"], "load", RString.FromBytes(bytes, true));
        });
        it.DefPrivate(K, "save_data", 2, (i, self, a, b) =>
        {
            var path = it.RStr(a[1]).Value; var data = (RString)i.Send(i.ObjectClass.Consts["Marshal"], "dump", a[0])!;
            try { w.Files.Write(path, data.ToBytes()); } catch (UnauthorizedAccessException e) { throw i.MakeError(i.SecurityErrorClass, e.Message); } catch (System.IO.IOException e) { throw i.MakeError(i.IOErrorClass, e.Message); }
            return null;
        });
        it.DefPrivate(K, "rgss_stop", 0, (i, self, a, b) => throw new RgssQuitException());
        it.DefPrivate(K, "rgss_main", 0, (i, self, a, b) =>
        {
            var reset = i.ObjectClass.Consts.TryGetValue("RGSSReset", out var rc) ? (RClass?)rc : null;
            while (true)
            {
                try { i.CallProcFull(b!, Array.Empty<object?>(), null); return null; }
                catch (RubyError e) when (reset != null && e.Exc.Class.IsSubclassOf(reset)) { w.Frozen = null; }
            }
        });
        it.DefPrivate(K, "msgbox", -1, (i, self, a, b) => { w.Message(string.Concat(a.Select(x => it.ToStr(x)))); return null; });
        it.DefPrivate(K, "msgbox_p", -1, (i, self, a, b) => { w.Message(string.Join("\n", a.Select(x => it.Inspect(x)))); return null; });
        it.DefPrivate(K, "print", -1, (i, self, a, b) => { w.Message(string.Concat(a.Select(x => it.ToStr(x)))); return null; });
        it.DefPrivate(K, "p", -1, (i, self, a, b) => { if (a.Length > 0) w.Message(string.Join("\n", a.Select(x => it.Inspect(x)))); return a.Length == 0 ? null : a.Length == 1 ? a[0] : new RArray(new List<object?>(a)); });
        it.DefPrivate(K, "sleep", -1, (i, self, a, b) => { var n = a.Length > 0 ? (int)Math.Min(F(a[0]) * w.FrameRate, 100000) : 0; for (var k = 0; k < n; k++) w.UpdateFrame(); return (long)Math.Round(a.Length > 0 ? F(a[0]) : 0); });

        // Win32API: games poke at it for window handling and keyboard state; none of it is reachable
        var win = it.DefineClass("Win32API", it.ObjectClass);
        it.Def(win, "initialize", -1, (i, self, a, b) => { ((RObject)self!).SetIvar("@func", a.Length > 1 ? a[1] : null); return null; });
        it.Def(win, "call", -1, (i, self, a, b) => 0L); it.Alias(win, "Call", "call");
        it.ObjectClass.Consts["RGSS_VERSION"] = new RString(w.Gen == RgssGen.Ace ? "3.0.1" : "2.0.1") { Frozen = true };
        if (w.Gen == RgssGen.Xp) it.ObjectClass.Consts.Remove("RGSS_VERSION");
        it.ObjectClass.Consts["RUBY_VERSION"] = new RString(w.Gen == RgssGen.Xp ? "1.8.1" : "1.9.2") { Frozen = true };
        it.ObjectClass.Consts["Fixnum"] = it.IntegerClass; it.ObjectClass.Consts["Bignum"] = it.IntegerClass;
        it.SetGlobal("$TEST", Interp.False); it.SetGlobal("$BTEST", Interp.False); it.SetGlobal("$DEBUG", Interp.False);
        it.SetGlobal("$0", new RString("Game.exe"));
        w.FontDefaults.Outline = w.Gen == RgssGen.Ace;
        w.FontDefaults.NameText = w.Gen == RgssGen.Xp ? "Arial" : w.Gen == RgssGen.Vx ? "Arial" : "VL Gothic";
        w.FontDefaults.Size = w.Gen == RgssGen.Xp ? 22 : 20;
        if (w.Gen == RgssGen.Ace) w.FontDefaults.Size = 24;
    }
}
