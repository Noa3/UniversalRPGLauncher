using System;
using Godot;
using UniversalRPG.Audio;

namespace UniversalRPG.App.Ui;

/// <summary>
/// One MIDI "channel" for any engine (BGM, ME, ...): a SoundFont synthesizer feeding an AudioStreamGenerator.
/// Add it to the scene tree; call <see cref="Play"/>, <see cref="Stop"/>, <see cref="SetPaused"/>.
/// Without a SoundFont, <see cref="Available"/> is false and Play reports why.
/// </summary>
public partial class MidiVoice : Node
{
    private const int BlockFrames = 1024;
    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private MidiSynthHost? _host;
    private readonly float[] _left = new float[BlockFrames], _right = new float[BlockFrames];
    private bool _running, _paused, _loop;
    private Tween? _fade;
    public event Action? Finished;

    /// <summary>Folders searched for a .sf2 (in addition to URPG_SOUNDFONT and system folders).</summary>
    public static string[] SoundFontFolders() => new[]
    {
        ProjectSettings.GlobalizePath("user://soundfonts"),
        ProjectSettings.GlobalizePath("res://assets/soundfonts"),
    };

    public const string BundledResource = "res://assets/soundfonts/FluidR3_GM_reduced.sf2";

    /// <summary>A SoundFont the player supplied, else the bundled reduced FluidR3 (copied once to user://soundfonts/.bundled, since a packed res:// file has no real path).</summary>
    public static string? SoundFontPath() => MidiSoundFonts.Find(SoundFontFolders()) ?? ExtractBundled();

    private static string? ExtractBundled()
    {
        try
        {
            var target = ProjectSettings.GlobalizePath("user://soundfonts/.bundled/FluidR3_GM_reduced.sf2");
            using var src = Godot.FileAccess.Open(BundledResource, Godot.FileAccess.ModeFlags.Read);
            if (src == null) return System.IO.File.Exists(target) ? target : null;
            var length = (long)src.GetLength();
            if (System.IO.File.Exists(target) && new System.IO.FileInfo(target).Length == length) return target;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            var tmp = target + ".tmp" + System.Environment.ProcessId;
            System.IO.File.WriteAllBytes(tmp, src.GetBuffer(length));
            System.IO.File.Move(tmp, target, true);
            return target;
        }
        catch (Exception) { return null; }
    }
    public static bool Available => SoundFontPath() != null;

    private void Build()
    {
        if (_player != null) return;
        _player = new AudioStreamPlayer { Stream = new AudioStreamGenerator { MixRate = MidiSynthHost.SampleRate, BufferLength = 0.3f } };
        AddChild(_player);
    }

    public bool Play(byte[] midi, bool loop, double volume, double pitch, out string problem)
    {
        Build();
        problem = "";
        var path = SoundFontPath();
        if (path == null) { problem = "no SoundFont (.sf2) found"; return false; }
        _host ??= MidiSynthHost.TryCreate(path, out problem);
        if (_host == null) return false;
        if (!_host.Play(midi, loop, pitch, out problem)) return false;
        _fade?.Kill(); _loop = loop; _paused = false; _running = true;
        _player!.VolumeDb = volume <= 0.0001 ? -80f : (float)Mathf.LinearToDb(volume);
        _player.Play();
        _playback = (AudioStreamGeneratorPlayback)_player.GetStreamPlayback();
        Pump();
        return true;
    }

    public void Stop(int fadeMs)
    {
        if (!_running) return;
        if (fadeMs <= 0 || _player == null) { End(false); return; }
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_player, "volume_db", -80f, fadeMs / 1000.0);
        _fade.TweenCallback(Callable.From(() => End(false)));
    }

    public void SetPaused(bool paused) { _paused = paused; }
    public bool Running => _running;

    private void End(bool natural)
    {
        if (!_running) return;
        _running = false; _host?.Stop(); _player?.Stop(); _playback = null;
        if (natural) Finished?.Invoke();
    }

    public override void _Process(double delta) => Pump();

    /// <summary>Feeds the generator with as many blocks as it has room for (also callable from tests).</summary>
    public void Pump()
    {
        if (!_running || _paused || _playback == null || _host == null) return;
        var guard = 0;
        while (_playback.GetFramesAvailable() >= BlockFrames && guard++ < 16)
        {
            _host.Render(_left, _right);
            var buf = new Vector2[BlockFrames];
            for (var i = 0; i < BlockFrames; i++) buf[i] = new Vector2(_left[i], _right[i]);
            _playback.PushBuffer(buf);
            if (!_loop && _host.Finished) { End(true); return; }
        }
    }
}
