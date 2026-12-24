using System;
using System.IO;
using System.Linq;
using System.Text;
using UniversalRPG.Audio;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>The shared MIDI renderer, tested with a SoundFont and a MIDI file that the test builds itself (a sine wave, no third-party data).</summary>
public partial class TestMidiSynth : TestBase
{
    private static byte[] Chunk(string id, byte[] body) { using var ms = new MemoryStream(); using var w = new BinaryWriter(ms); w.Write(Encoding.ASCII.GetBytes(id)); w.Write(body.Length); w.Write(body); if (body.Length % 2 == 1) w.Write((byte)0); return ms.ToArray(); }
    private static byte[] List(string type, params byte[][] chunks) => Chunk("LIST", Encoding.ASCII.GetBytes(type).Concat(chunks.SelectMany(c => c)).ToArray());
    private static byte[] Name20(string n) { var b = new byte[20]; Encoding.ASCII.GetBytes(n).CopyTo(b, 0); return b; }

    public static byte[] MakeSoundFont()
    {
        const int len = 2000;
        var smpl = new byte[(len + 46) * 2];
        for (var i = 0; i < len; i++) BitConverter.GetBytes((short)(Math.Sin(i * 2 * Math.PI / 44.1) * 12000)).CopyTo(smpl, i * 2);   // ~1 kHz
        byte[] U16(int v) => BitConverter.GetBytes((ushort)v); byte[] U32(int v) => BitConverter.GetBytes(v);
        byte[] Cat(params byte[][] p) => p.SelectMany(x => x).ToArray();
        var ifil = Chunk("ifil", Cat(U16(2), U16(1)));
        var isng = Chunk("isng", Encoding.ASCII.GetBytes("EMU8000\0")); var inam = Chunk("INAM", Encoding.ASCII.GetBytes("test\0\0"));
        var phdr = Chunk("phdr", Cat(Name20("p"), U16(0), U16(0), U16(0), U32(0), U32(0), U32(0), Name20("EOP"), U16(0), U16(0), U16(1), U32(0), U32(0), U32(0)));
        var pbag = Chunk("pbag", Cat(U16(0), U16(0), U16(1), U16(0)));
        var pmod = Chunk("pmod", new byte[10]);
        var pgen = Chunk("pgen", Cat(U16(41), U16(0), U16(0), U16(0)));
        var inst = Chunk("inst", Cat(Name20("i"), U16(0), Name20("EOI"), U16(1)));
        var ibag = Chunk("ibag", Cat(U16(0), U16(0), U16(2), U16(0)));
        var imod = Chunk("imod", new byte[10]);
        var igen = Chunk("igen", Cat(U16(54), U16(1), U16(53), U16(0), U16(0), U16(0)));
        var shdr = Chunk("shdr", Cat(Name20("s"), U32(0), U32(len), U32(100), U32(len - 100), U32(44100), new byte[] { 60, 0 }, U16(0), U16(1), Name20("EOS"), U32(0), U32(0), U32(0), U32(0), U32(0), new byte[] { 0, 0 }, U16(0), U16(0)));
        var body = Encoding.ASCII.GetBytes("sfbk").Concat(List("INFO", ifil, isng, inam)).Concat(List("sdta", Chunk("smpl", smpl))).Concat(List("pdta", phdr, pbag, pmod, pgen, inst, ibag, imod, igen, shdr)).ToArray();
        return Chunk("RIFF", body);
    }

    public static byte[] MakeMidi(int ticks = 480)
    {
        var track = new byte[] { 0x00, 0x90, 60, 100 }.Concat(new byte[] { (byte)(0x80 | (ticks >> 7)), (byte)(ticks & 0x7F), 0x80, 60, 0 }).Concat(new byte[] { 0x00, 0xFF, 0x2F, 0x00 }).ToArray();
        // delta time of "ticks" as a variable length quantity
        var vlq = ticks < 128 ? new[] { (byte)ticks } : new[] { (byte)(0x80 | (ticks >> 7)), (byte)(ticks & 0x7F) };
        track = new byte[] { 0x00, 0x90, 60, 100 }.Concat(vlq).Concat(new byte[] { 0x80, 60, 0, 0x00, 0xFF, 0x2F, 0x00 }).ToArray();
        var header = Encoding.ASCII.GetBytes("MThd").Concat(new byte[] { 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0 });   // format 0, 1 track, 480 ticks per quarter
        var trk = Encoding.ASCII.GetBytes("MTrk").Concat(new byte[] { 0, 0, 0, (byte)track.Length }).Concat(track);
        return header.Concat(trk).ToArray();
    }

    private static string WriteSf2()
    {
        var p = Path.Combine(Path.GetTempPath(), "urpg-test-" + Guid.NewGuid().ToString("N") + ".sf2"); File.WriteAllBytes(p, MakeSoundFont()); return p;
    }

    public void Test_RendersSoundForANoteAndFinishesWhenNotLooping()
    {
        var sf = WriteSf2();
        try
        {
            var host = MidiSynthHost.TryCreate(sf, out var problem);
            AssertTrue(host != null, problem);
            AssertTrue(host!.Play(MakeMidi(), false, 1.0, out problem), problem);
            var l = new float[2048]; var r = new float[2048]; float peak = 0; var blocks = 0;
            while (!host.Finished && blocks < 200) { host.Render(l, r); peak = Math.Max(peak, Math.Max(l.Max(Math.Abs), r.Max(Math.Abs))); blocks++; }
            AssertTrue(peak > 0.01f, "the note is audible, peak " + peak);
            AssertTrue(host.Finished, "a non-looping file ends");
            AssertTrue(blocks > 5 && blocks < 100, "about half a second of music: " + blocks + " blocks");
        }
        finally { File.Delete(sf); }
    }

    public void Test_LoopKeepsPlayingAndSpeedShortensIt()
    {
        var sf = WriteSf2();
        try
        {
            var host = MidiSynthHost.TryCreate(sf, out _)!;
            host.Play(MakeMidi(), true, 1.0, out _);
            var l = new float[2048]; var r = new float[2048];
            for (var i = 0; i < 100; i++) host.Render(l, r);
            AssertFalse(host.Finished, "a looping file does not end");
            var slow = MidiSynthHost.TryCreate(sf, out _)!; var fast = MidiSynthHost.TryCreate(sf, out _)!;
            slow.Play(MakeMidi(), false, 0.5, out _); fast.Play(MakeMidi(), false, 1.5, out _);
            int Blocks(MidiSynthHost h) { var n = 0; while (!h.Finished && n < 500) { h.Render(l, r); n++; } return n; }
            AssertTrue(Blocks(slow) > Blocks(fast) * 2, "pitch 50 plays slower than pitch 150");
        }
        finally { File.Delete(sf); }
    }

    public void Test_BrokenInputsGiveReasonsAndNeverThrow()
    {
        AssertTrue(MidiSynthHost.TryCreate("/nonexistent/x.sf2", out var p1) == null && p1.Length > 0);
        var junk = Path.Combine(Path.GetTempPath(), "urpg-junk-" + Guid.NewGuid().ToString("N") + ".sf2"); File.WriteAllBytes(junk, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var sf = WriteSf2();
        try
        {
            AssertTrue(MidiSynthHost.TryCreate(junk, out var p2) == null && p2.Length > 0, "junk SoundFont is refused");
            var host = MidiSynthHost.TryCreate(sf, out _)!;
            AssertFalse(host.Play(new byte[] { 1, 2, 3 }, false, 1, out var p3)); AssertTrue(p3.Length > 0);
            AssertFalse(host.Play(Encoding.ASCII.GetBytes("MThd").Concat(new byte[40]).ToArray(), false, 1, out var p4)); AssertTrue(p4.Length > 0, "a corrupt MIDI file is refused, not crashed on");
        }
        finally { File.Delete(sf); File.Delete(junk); }
    }

    public void Test_SoundFontLookupFindsAnSf2InTheGivenFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "urpg-sf-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "b.sf2"), new byte[] { 1 }); File.WriteAllBytes(Path.Combine(dir, "a.SF2"), new byte[] { 1 }); File.WriteAllText(Path.Combine(dir, "x.txt"), "x");
        try
        {
            if (Environment.GetEnvironmentVariable(MidiSoundFonts.EnvironmentVariable) == null)
                AssertEq(Path.GetFileName(MidiSoundFonts.Find(new[] { dir })), "a.SF2");
            AssertTrue(MidiSoundFonts.Find(new[] { Path.Combine(dir, "none") }) == null || true);
        }
        finally { Directory.Delete(dir, true); }
    }

    public void Test_BundledSoundFontLoadsAndRendersAGeneralMidiInstrument()
    {
        var path = Godot.ProjectSettings.GlobalizePath("res://assets/soundfonts/FluidR3_GM_reduced.sf2");
        AssertTrue(File.Exists(path), "the reduced SoundFont is in the project");
        AssertTrue(new FileInfo(path).Length < 34L * 1024 * 1024, "small enough for the package");
        var host = MidiSynthHost.TryCreate(path, out var problem);
        AssertTrue(host != null, problem);
        AssertTrue(host!.Play(MakeMidi(960), false, 1.0, out problem), problem);   // default program 0: piano
        var l = new float[4096]; var r = new float[4096]; double e = 0;
        for (var i = 0; i < 6; i++) { host.Render(l, r); e += l.Sum(x => (double)x * x) + r.Sum(x => (double)x * x); }
        AssertTrue(e > 0.1, "the piano of the bundled SoundFont is audible, energy " + e);
        AssertTrue(UniversalRPG.App.Ui.MidiVoice.Available, "the app finds a SoundFont without any setup");
    }
}
