using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MeltySynth;

namespace UniversalRPG.Audio;

/// <summary>
/// Shared MIDI rendering for every engine (RM2000/2003, XP, VX, VX Ace): a SoundFont synthesizer (MeltySynth, MIT) that
/// turns a Standard MIDI File into audio blocks. It has no sound device code; hosts pull blocks and play them.
/// The launcher ships no SoundFont; see <see cref="MidiSoundFonts"/> for where one is looked up.
/// </summary>
public sealed class MidiSynthHost
{
    public const int SampleRate = 44100;
    public const long MaxMidiBytes = 4L * 1024 * 1024;
    public const long MaxSoundFontBytes = 512L * 1024 * 1024;

    private static readonly object CacheGate = new();
    private static string? _cachedPath; private static SoundFont? _cachedFont;

    private readonly Synthesizer _synth;
    private readonly MidiFileSequencer _seq;

    private MidiSynthHost(SoundFont font)
    {
        _synth = new Synthesizer(font, new SynthesizerSettings(SampleRate) { EnableReverbAndChorus = true });
        _seq = new MidiFileSequencer(_synth);
    }

    /// <summary>Loads (and caches per path) the SoundFont and creates a synthesizer. Null with a reason when it cannot.</summary>
    public static MidiSynthHost? TryCreate(string soundFontPath, out string problem)
    {
        problem = "";
        try
        {
            var info = new FileInfo(soundFontPath);
            if (!info.Exists) { problem = "The SoundFont file does not exist."; return null; }
            if (info.Length > MaxSoundFontBytes) { problem = "The SoundFont is larger than 512 MiB."; return null; }
            SoundFont font;
            lock (CacheGate)
            {
                if (_cachedPath != info.FullName || _cachedFont == null)
                {
                    using var fs = File.OpenRead(info.FullName);
                    _cachedFont = new SoundFont(fs); _cachedPath = info.FullName;
                }
                font = _cachedFont;
            }
            return new MidiSynthHost(font);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or ArgumentException or UnauthorizedAccessException or OutOfMemoryException)
        {
            problem = "The SoundFont could not be read: " + e.Message; return null;
        }
    }

    /// <summary>Starts a Standard MIDI File. False with a reason when the data is not a valid or reasonable MIDI file.</summary>
    public bool Play(byte[] midi, bool loop, double speed, out string problem)
    {
        problem = "";
        if (midi.Length < 14 || midi.Length > MaxMidiBytes) { problem = "The MIDI file has an unusual size."; return false; }
        try
        {
            using var ms = new MemoryStream(midi);
            var file = new MidiFile(ms);
            _synth.Reset();
            _seq.Speed = (float)Math.Clamp(speed, 0.5, 1.5);
            _seq.Play(file, loop);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or NotSupportedException or IndexOutOfRangeException or EndOfStreamException or InvalidOperationException)
        {
            problem = "The MIDI file could not be read: " + e.Message; return false;
        }
    }

    public void Stop() { _seq.Stop(); _synth.NoteOffAll(true); }
    public double Speed { get => _seq.Speed; set => _seq.Speed = (float)Math.Clamp(value, 0.5, 1.5); }
    public bool Finished => _seq.EndOfSequence;

    /// <summary>Renders the next block into the two buffers (equal length).</summary>
    public void Render(float[] left, float[] right) => _seq.Render(left, right);
}

/// <summary>Where a SoundFont is looked for. The launcher bundles none (size and licence): the player places a .sf2 in one of these folders.</summary>
public static class MidiSoundFonts
{
    public const string EnvironmentVariable = "URPG_SOUNDFONT";

    /// <summary>First .sf2 found: the environment variable (a file), then each folder given, then well-known system folders.</summary>
    public static string? Find(IEnumerable<string> folders)
    {
        var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return Path.GetFullPath(env);
        var all = folders.Concat(new[] { "/usr/share/sounds/sf2", "/usr/share/soundfonts", "/usr/share/sounds/sf3" });
        foreach (var dir in all)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                var hit = Directory.EnumerateFiles(dir).Where(f => f.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (hit != null) return Path.GetFullPath(hit);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }
}
