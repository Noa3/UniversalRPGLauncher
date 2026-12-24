using System;
using System.Collections.Generic;

namespace UniversalRPG.RgssVm;

public enum RgssAudioFormat { Unknown, Ogg, Wav, Mp3, Midi, Wma }

/// <summary>The part of audio playback that needs a sound device. The app implements it with Godot players.</summary>
public interface IRgssAudioSink
{
    /// <summary>Starts a sound on a channel ("bgm", "bgs", "me", "se"). loop true for BGM and BGS.</summary>
    void Start(string channel, byte[] data, RgssAudioFormat format, double volume, double pitch, bool loop, double positionSeconds);
    void Stop(string channel, int fadeMs);
    void Pause(string channel, bool paused);
    /// <summary>Whether this sink can play the format right now (MIDI needs a SoundFont).</summary>
    bool Supports(RgssAudioFormat format);
    /// <summary>Why a format is not supported (shown to the player), or empty.</summary>
    string WhyUnsupported(RgssAudioFormat format);
    /// <summary>Raised by the sink when a non-looping sound on the channel ends (used to resume BGM after ME).</summary>
    event Action<string>? Finished;
}

/// <summary>
/// RGSS audio semantics (Audio.bgm_play and friends) on top of a sink: file lookup (Audio/BGM/name with the usual extensions,
/// game folder, archive, RTP), format detection, volume 0..100, pitch 50..150, loop for BGM and BGS, fade out, and
/// BGM pausing while a ME plays. MIDI and WMA are reported as unsupported and stay silent.
/// </summary>
public sealed class RgssAudioMixer : IRgssAudio
{
    private static readonly string[] Extensions = { "", ".ogg", ".wav", ".mp3", ".mid", ".midi", ".wma" };
    public const long MaxFileBytes = 64L * 1024 * 1024;

    private readonly IRgssFiles _files;
    private readonly IRgssAudioSink _sink;
    private readonly object _gate = new();
    private readonly List<string> _unsupported = new();
    private bool _meActive, _bgmPlaying;
    private string _bgmName = "";
    private (string name, int volume, int pitch)? _bgmMemo;

    public RgssAudioMixer(IRgssFiles files, IRgssAudioSink sink)
    {
        _files = files; _sink = sink;
        _sink.Finished += OnFinished;
    }

    /// <summary>Sounds that could not be played, by name and reason (unsupported format, missing file), bounded.</summary>
    public IReadOnlyList<string> Problems { get { lock (_gate) return _unsupported.ToArray(); } }
    public string CurrentBgm { get { lock (_gate) return _bgmName; } }

    public static RgssAudioFormat Detect(byte[] d)
    {
        if (d.Length >= 4 && d[0] == 'O' && d[1] == 'g' && d[2] == 'g' && d[3] == 'S') return RgssAudioFormat.Ogg;
        if (d.Length >= 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'A' && d[10] == 'V' && d[11] == 'E') return RgssAudioFormat.Wav;
        if (d.Length >= 4 && d[0] == 'M' && d[1] == 'T' && d[2] == 'h' && d[3] == 'd') return RgssAudioFormat.Midi;
        if (d.Length >= 4 && d[0] == 0x30 && d[1] == 0x26 && d[2] == 0xB2 && d[3] == 0x75) return RgssAudioFormat.Wma;
        if (d.Length >= 3 && d[0] == 'I' && d[1] == 'D' && d[2] == '3') return RgssAudioFormat.Mp3;
        if (d.Length >= 2 && d[0] == 0xFF && (d[1] & 0xE0) == 0xE0) return RgssAudioFormat.Mp3;
        return RgssAudioFormat.Unknown;
    }

    private void Problem(string text) { if (_unsupported.Count < 64 && !_unsupported.Contains(text)) _unsupported.Add(text); }

    private byte[]? Find(string name)
    {
        foreach (var ext in Extensions)
        {
            byte[]? b = null;
            try { b = _files.Read(name + ext); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
            if (b != null && b.Length <= MaxFileBytes && b.Length > 0 && (ext != "" || Detect(b) != RgssAudioFormat.Unknown)) return b;
        }
        return null;
    }

    public void Play(string kind, string name, int volume, int pitch, int position)
    {
        if (string.IsNullOrWhiteSpace(name)) { Stop(kind); return; }
        lock (_gate)
        {
            var vol = Math.Clamp(volume, 0, 100) / 100.0; var pit = Math.Clamp(pitch, 50, 150) / 100.0;
            if (kind == "bgm" && _bgmPlaying && string.Equals(_bgmName, name, StringComparison.OrdinalIgnoreCase) && _bgmMemo is { } m && m.volume == volume && m.pitch == pitch && !_meActive) return;   // same track keeps playing
            var data = Find(name);
            if (data == null) { Problem($"{kind}: '{name}' was not found"); return; }
            var fmt = Detect(data);
            if (fmt is RgssAudioFormat.Wma or RgssAudioFormat.Unknown || !_sink.Supports(fmt))
            {
                var why = _sink.WhyUnsupported(fmt);
                Problem($"{kind}: '{name}' is {(fmt == RgssAudioFormat.Midi ? "MIDI" : fmt == RgssAudioFormat.Wma ? "WMA" : "an unknown format")}, which this launcher cannot play{(why.Length > 0 ? " (" + why + ")" : "")}");
                if (kind == "bgm") { _bgmPlaying = false; _bgmName = ""; _sink.Stop("bgm", 0); }
                return;
            }
            var loop = kind is "bgm" or "bgs";
            if (kind == "me")
            {
                _meActive = true;
                if (_bgmPlaying) _sink.Pause("bgm", true);
            }
            if (kind == "bgm") { _bgmPlaying = true; _bgmName = name; _bgmMemo = (name, volume, pitch); _meActive = false; }
            _sink.Start(kind, data, fmt, vol, pit, loop, Math.Max(0, position) / 1000.0);
        }
    }

    public void Stop(string kind, int fadeMs = 0)
    {
        lock (_gate)
        {
            if (kind == "bgm") { _bgmPlaying = false; _bgmName = ""; _bgmMemo = null; }
            if (kind == "me") { _meActive = false; if (_bgmPlaying) _sink.Pause("bgm", false); }
            _sink.Stop(kind, Math.Max(0, fadeMs));
        }
    }

    public void Fade(string kind, int ms) => Stop(kind, Math.Max(1, ms));

    private void OnFinished(string channel)
    {
        lock (_gate)
        {
            if (channel == "me" && _meActive) { _meActive = false; if (_bgmPlaying) _sink.Pause("bgm", false); }
        }
    }
}
