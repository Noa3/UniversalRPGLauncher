using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using UniversalRPG.RgssVm;

namespace UniversalRPG.App.Ui;

/// <summary>Plays RGSS sounds through Godot players. Commands arrive from the script thread and are applied on the main thread.</summary>
public partial class RgssAudioOutput : Node, IRgssAudioSink
{
    private const int SePlayers = 8;
    private readonly Dictionary<string, AudioStreamPlayer> _single = new();
    private readonly List<AudioStreamPlayer> _se = new();
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly Dictionary<string, Tween> _fades = new();
    private readonly Dictionary<string, MidiVoice> _midi = new();
    public event Action<string>? Finished;

    public bool Supports(RgssAudioFormat f) => f is RgssAudioFormat.Ogg or RgssAudioFormat.Wav or RgssAudioFormat.Mp3 || (f == RgssAudioFormat.Midi && MidiVoice.Available);
    public string WhyUnsupported(RgssAudioFormat f) => f == RgssAudioFormat.Midi ? "put a SoundFont (.sf2) into " + MidiVoice.SoundFontFolders()[0] : "";

    private MidiVoice Voice(string channel)
    {
        if (_midi.TryGetValue(channel, out var v)) return v;
        v = new MidiVoice { Name = "midi-" + channel }; AddChild(v); _midi[channel] = v;
        var ch = channel; v.Finished += () => Finished?.Invoke(ch);
        return v;
    }

    private bool _built;
    private void Build()
    {
        if (_built) return; _built = true;
        foreach (var c in new[] { "bgm", "bgs", "me" }) { var p = new AudioStreamPlayer { Name = c }; AddChild(p); _single[c] = p; var ch = c; p.Finished += () => { if (!p.StreamPaused) Finished?.Invoke(ch); }; }
        for (var i = 0; i < SePlayers; i++) { var p = new AudioStreamPlayer(); AddChild(p); _se.Add(p); }
    }

    public override void _Ready() => Build();
    public override void _Process(double delta) { Pump(); }

    /// <summary>Applies queued commands now (tests and hosts without a scene tree).</summary>
    public void Pump() { Build(); while (_queue.TryDequeue(out var a)) a(); }

    public static AudioStream? Decode(byte[] data, RgssAudioFormat format, bool loop)
    {
        switch (format)
        {
            case RgssAudioFormat.Ogg: { var s = AudioStreamOggVorbis.LoadFromBuffer(data); if (s != null) s.Loop = loop; return s; }
            case RgssAudioFormat.Mp3: return new AudioStreamMP3 { Data = data, Loop = loop };
            case RgssAudioFormat.Wav: return DecodeWav(data, loop);
            default: return null;
        }
    }

    /// <summary>PCM WAV (8 or 16 bit, mono or stereo). Other encodings are refused.</summary>
    public static AudioStreamWav? DecodeWav(byte[] d, bool loop)
    {
        int pos = 12; int channels = 0, rate = 0, bits = 0, fmtTag = 0; int dataStart = -1, dataLen = 0;
        while (pos + 8 <= d.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(d, pos, 4); var len = BitConverter.ToInt32(d, pos + 4);
            if (len < 0) return null;
            if (id == "fmt " && pos + 8 + 16 <= d.Length) { fmtTag = BitConverter.ToUInt16(d, pos + 8); channels = BitConverter.ToUInt16(d, pos + 10); rate = BitConverter.ToInt32(d, pos + 12); bits = BitConverter.ToUInt16(d, pos + 22); }
            else if (id == "data") { dataStart = pos + 8; dataLen = Math.Min(len, d.Length - dataStart); break; }
            pos += 8 + len + (len & 1);
        }
        if (dataStart < 0 || fmtTag != 1 || channels is < 1 or > 2 || rate < 4000 || rate > 192000 || bits is not (8 or 16)) return null;
        var pcm = new byte[dataLen];
        if (bits == 8) for (var i = 0; i < dataLen; i++) pcm[i] = (byte)(d[dataStart + i] - 128);   // WAV 8 bit is unsigned, Godot's is signed
        else Array.Copy(d, dataStart, pcm, 0, dataLen);
        var frames = dataLen / (channels * bits / 8);
        return new AudioStreamWav
        {
            Data = pcm, Format = bits == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate, Stereo = channels == 2,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopBegin = 0, LoopEnd = frames,
        };
    }

    public void Start(string channel, byte[] data, RgssAudioFormat format, double volume, double pitch, bool loop, double positionSeconds)
        => _queue.Enqueue(() =>
        {
            if (format == RgssAudioFormat.Midi)
            {
                StopMidi(channel);
                var vm = Voice(channel);
                vm.Play(data, loop, volume, pitch, out _);
                return;
            }
            AudioStream? stream;
            try { stream = Decode(data, format, loop); } catch (Exception) { stream = null; }
            if (stream == null) return;
            var p = channel == "se" ? _se.Find(x => !x.Playing) ?? _se[0] : _single.GetValueOrDefault(channel);
            if (p == null) return;
            StopMidi(channel);
            KillFade(channel == "se" ? p.GetPath().ToString() : channel);
            p.Stop(); p.StreamPaused = false; p.Stream = stream;
            p.VolumeDb = volume <= 0.0001 ? -80f : (float)Mathf.LinearToDb(volume); p.PitchScale = (float)Math.Clamp(pitch, 0.5, 1.5);
            p.Play((float)positionSeconds);
        });

    private void StopMidi(string channel) { if (_midi.TryGetValue(channel, out var v) && v.Running) v.Stop(0); }

    public void Stop(string channel, int fadeMs)
        => _queue.Enqueue(() =>
        {
            if (_midi.TryGetValue(channel, out var mv)) mv.Stop(fadeMs);
            var targets = channel == "se" ? _se : (_single.TryGetValue(channel, out var one) ? new List<AudioStreamPlayer> { one } : new List<AudioStreamPlayer>());
            foreach (var p in targets)
            {
                if (!p.Playing) continue;
                if (fadeMs <= 0) { p.Stop(); continue; }
                var key = channel == "se" ? p.GetPath().ToString() : channel;
                KillFade(key);
                var t = CreateTween(); _fades[key] = t;
                t.TweenProperty(p, "volume_db", -80f, fadeMs / 1000.0);
                t.TweenCallback(Callable.From(() => { p.Stop(); }));
            }
        });

    public void Pause(string channel, bool paused)
        => _queue.Enqueue(() => { if (_single.TryGetValue(channel, out var p)) p.StreamPaused = paused; if (_midi.TryGetValue(channel, out var mv)) mv.SetPaused(paused); });

    private void KillFade(string key) { if (_fades.Remove(key, out var t) && t.IsValid()) t.Kill(); }

    /// <summary>For tests: whether a channel currently has a playing stream, with its settings.</summary>
    public (bool playing, bool paused, float volumeDb, float pitch, bool loops)? Peek(string channel)
    {
        Build();
        if (!_single.TryGetValue(channel, out var p)) return null;
        var loops = p.Stream is AudioStreamOggVorbis o ? o.Loop : p.Stream is AudioStreamMP3 m ? m.Loop : p.Stream is AudioStreamWav w && w.LoopMode != AudioStreamWav.LoopModeEnum.Disabled;
        return (p.Playing, p.StreamPaused, p.VolumeDb, p.PitchScale, loops);
    }
}
