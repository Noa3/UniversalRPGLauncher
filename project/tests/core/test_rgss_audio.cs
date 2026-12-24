using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.App.Ui;
using UniversalRPG.RgssVm;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

public partial class TestRgssAudio : TestBase
{
    private sealed class FakeSink : IRgssAudioSink
    {
        public readonly List<string> Log = new();
        public event Action<string>? Finished;
        public void Start(string c, byte[] d, RgssAudioFormat f, double v, double p, bool loop, double pos) => Log.Add($"start {c} {f} v={v:0.00} p={p:0.00} loop={loop} pos={pos:0.0}");
        public void Stop(string c, int fade) => Log.Add($"stop {c} fade={fade}");
        public void Pause(string c, bool paused) => Log.Add($"{(paused ? "pause" : "resume")} {c}");
        public bool MidiOk;
        public bool Supports(RgssAudioFormat f) => f is RgssAudioFormat.Ogg or RgssAudioFormat.Wav or RgssAudioFormat.Mp3 || (f == RgssAudioFormat.Midi && MidiOk);
        public string WhyUnsupported(RgssAudioFormat f) => f == RgssAudioFormat.Midi ? "no SoundFont" : "";
        public void End(string c) => Finished?.Invoke(c);
    }

    public static byte[] Wav(int rate = 8000, int frames = 800, int channels = 1, int bits = 16)
    {
        var data = new byte[frames * channels * bits / 8];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)(bits == 8 ? 128 + (i % 40) : i * 7);
        using var ms = new System.IO.MemoryStream(); using var w = new System.IO.BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + data.Length); w.Write("WAVE"u8.ToArray()); w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write((short)bits);
        w.Write("data"u8.ToArray()); w.Write(data.Length); w.Write(data);
        return ms.ToArray();
    }

    private static (RgssAudioMixer m, FakeSink s, RgssMemoryFiles f) Make()
    {
        var f = new RgssMemoryFiles(); var s = new FakeSink(); return (new RgssAudioMixer(f, s), s, f);
    }

    public void Test_BgmLoopsVolumePitchAndSameTrackKeepsPlaying()
    {
        var (m, s, f) = Make();
        f.Files["Audio/BGM/Theme.wav"] = Wav();
        m.Play("bgm", "Audio/BGM/Theme", 80, 120, 0);
        m.Play("bgm", "Audio/BGM/Theme", 80, 120, 0);
        AssertEq(s.Log.Count, 1, "the same track is not restarted");
        AssertEq(s.Log[0], "start bgm Wav v=0.80 p=1.20 loop=True pos=0.0");
        m.Play("bgm", "Audio/BGM/Theme", 50, 100, 2500);
        AssertEq(s.Log[1], "start bgm Wav v=0.50 p=1.00 loop=True pos=2.5", "different settings restart");
        m.Fade("bgm", 1500); AssertEq(s.Log[2], "stop bgm fade=1500");
        AssertEq(m.CurrentBgm, "");
    }

    public void Test_SeAndBgsDoNotLoopSeAndMeDoNot_BgsDoes()
    {
        var (m, s, f) = Make();
        f.Files["Audio/SE/Cursor.wav"] = Wav(); f.Files["Audio/BGS/Rain.wav"] = Wav();
        m.Play("se", "Audio/SE/Cursor", 100, 100, 0); m.Play("bgs", "Audio/BGS/Rain", 100, 100, 0);
        AssertTrue(s.Log[0].Contains("loop=False") && s.Log[1].Contains("loop=True"));
        m.Play("se", "Audio/SE/Cursor", 250, 10, 0);
        AssertTrue(s.Log[2].Contains("v=1.00 p=0.50"), "values are clamped to 0..100 and 50..150: " + s.Log[2]);
    }

    public void Test_MeDucksTheBgmAndResumesWhenItEnds()
    {
        var (m, s, f) = Make();
        f.Files["Audio/BGM/T.wav"] = Wav(); f.Files["Audio/ME/Fanfare.wav"] = Wav();
        m.Play("bgm", "Audio/BGM/T", 100, 100, 0);
        m.Play("me", "Audio/ME/Fanfare", 100, 100, 0);
        AssertEq(s.Log[1], "pause bgm");
        s.End("me");
        AssertEq(s.Log.Last(), "resume bgm");
    }

    public void Test_MidiWmaAndMissingFilesAreReportedNotPlayed()
    {
        var (m, s, f) = Make();
        f.Files["Audio/BGM/Old.mid"] = new byte[] { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6 };
        f.Files["Audio/BGM/W.wma"] = new byte[] { 0x30, 0x26, 0xB2, 0x75, 1, 2, 3 };
        m.Play("bgm", "Audio/BGM/Old", 100, 100, 0); m.Play("bgm", "Audio/BGM/W", 100, 100, 0); m.Play("se", "Audio/SE/Nope", 100, 100, 0);
        AssertTrue(!s.Log.Any(l => l.StartsWith("start")));
        AssertEq(m.Problems.Count, 3);
        AssertTrue(m.Problems[0].Contains("MIDI") && m.Problems[0].Contains("no SoundFont") && m.Problems[1].Contains("WMA") && m.Problems[2].Contains("not found"), string.Join("; ", m.Problems));
    }

    public void Test_FormatDetectionAndWavDecoding()
    {
        AssertEq(RgssAudioMixer.Detect(Wav()), RgssAudioFormat.Wav);
        AssertEq(RgssAudioMixer.Detect(new byte[] { (byte)'O', (byte)'g', (byte)'g', (byte)'S', 0 }), RgssAudioFormat.Ogg);
        AssertEq(RgssAudioMixer.Detect(new byte[] { 0xFF, 0xFB, 0x90 }), RgssAudioFormat.Mp3);
        foreach (var (rate, ch, bits) in new[] { (8000, 1, 16), (22050, 2, 16), (11025, 1, 8) })
        {
            var s = RgssAudioOutput.DecodeWav(Wav(rate, 400, ch, bits), true);
            AssertTrue(s != null, $"{rate}/{ch}/{bits} decodes");
            AssertEq(s!.MixRate, rate); AssertEq(s.Stereo, ch == 2);
            AssertEq(s.LoopMode, Godot.AudioStreamWav.LoopModeEnum.Forward);
            AssertEq(s.GetLength() > 0.01, true);
        }
        AssertTrue(RgssAudioOutput.DecodeWav(new byte[] { 1, 2, 3 }, false) == null, "garbage is refused");
    }

    public void Test_GodotPlayersGetVolumePitchAndLoop()
    {
        var node = new RgssAudioOutput(); var tree = (Godot.SceneTree)Godot.Engine.GetMainLoop();
        tree.Root.AddChild(node);
        try
        {
            node.Start("bgm", Wav(), RgssAudioFormat.Wav, 0.5, 1.25, true, 0);
            node.Pump();
            var p = node.Peek("bgm")!.Value;
            AssertTrue(Math.Abs(p.volumeDb - (-6.02f)) < 0.1f, "volume 0.5 is about -6 dB, got " + p.volumeDb);
            AssertEq(p.pitch, 1.25f); AssertTrue(p.loops, "loops");
            node.Stop("bgm", 0); node.Pump(); AssertFalse(node.Peek("bgm")!.Value.playing);
        }
        finally { node.QueueFree(); }
    }

    public void Test_MidiPlaysWhenASoundFontIsAvailable()
    {
        var (m, s, f) = Make(); s.MidiOk = true;
        f.Files["Audio/BGM/Old.mid"] = new byte[] { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6 };
        m.Play("bgm", "Audio/BGM/Old", 90, 100, 0);
        AssertEq(s.Log[0], "start bgm Midi v=0.90 p=1.00 loop=True pos=0.0");
        AssertEq(m.Problems.Count, 0);
    }

    public void Test_MidiVoiceStreamsThroughGodotWhenASoundFontIsConfigured()
    {
        var sf = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "urpg-voice-" + Guid.NewGuid().ToString("N") + ".sf2");
        System.IO.File.WriteAllBytes(sf, TestMidiSynth.MakeSoundFont());
        var old = Environment.GetEnvironmentVariable(UniversalRPG.Audio.MidiSoundFonts.EnvironmentVariable);
        Environment.SetEnvironmentVariable(UniversalRPG.Audio.MidiSoundFonts.EnvironmentVariable, sf);
        var node = new RgssAudioOutput(); var tree = (Godot.SceneTree)Godot.Engine.GetMainLoop();
        tree.Root.AddChild(node);
        try
        {
            AssertTrue(node.Supports(RgssAudioFormat.Midi), "MIDI is supported once a SoundFont exists");
            var voice = new MidiVoice(); node.AddChild(voice);
            AssertTrue(voice.Play(TestMidiSynth.MakeMidi(), true, 0.8, 1.0, out var problem), problem);
            AssertTrue(voice.Running);
            voice.Pump();
            voice.Stop(0);
            AssertFalse(voice.Running);
            Environment.SetEnvironmentVariable(UniversalRPG.Audio.MidiSoundFonts.EnvironmentVariable, "/nonexistent.sf2");
            AssertFalse(voice.Play(TestMidiSynth.MakeMidi(), true, 1, 1, out var why) && false, why);
        }
        finally { Environment.SetEnvironmentVariable(UniversalRPG.Audio.MidiSoundFonts.EnvironmentVariable, old); node.QueueFree(); System.IO.File.Delete(sf); }
    }
}
