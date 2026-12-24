using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UniversalRPG.App.Library;
using UniversalRPG.Core;
using UniversalRPG.Rgss;
using UniversalRPG.Rm2k.Rendering;
using UniversalRPG.RgssVm;
using UniversalRPG.RubyVm;

namespace UniversalRPG.Plugins;

/// <summary>
/// Runs an RPG Maker XP, VX or VX Ace game on the managed Ruby VM: the game's own scripts execute on a worker
/// thread and pause in <c>Graphics.update</c>; each <see cref="Update"/> lets them run up to the next frame.
/// </summary>
/// <remarks>
/// The sandbox of the VM applies (step limit per frame, depth, memory, no host access); files go through
/// <see cref="RgssFileSystem"/>. Saves the game makes with <c>File</c> land in <see cref="SaveDirectory"/>.
/// </remarks>
public sealed class RgssVmRuntime : IEngineRuntime, IRgssFrameSource, IRgssInputSink, IDisposable
{
    /// <summary>Steps one frame of script may take before the VM stops the game instead of letting it hang.</summary>
    public const long StepsPerFrame = 200_000_000;
    private const int WorkerStackBytes = 256 * 1024 * 1024;
    private const int MaxFramesPerUpdate = 4;

    private readonly string _pluginId;
    private readonly PluginGameInfo _game;
    private readonly string _short;        // "xp" | "vx" | "vx-ace"
    private readonly RgssGen _gen;
    private readonly string _scriptExt, _archiveExt, _generationName;
    private RgssWorld? _world;
    private RgssFileSystem? _files;
    private Thread? _worker;
    private readonly SemaphoreSlim _resume = new(0), _frameReady = new(0);
    private readonly CancellationTokenSource _cts = new();
    private volatile bool _workerDone;
    private RgssRenderedFrame? _frame;
    private int _frames;
    private double _accumulator;
    private readonly List<string> _problems = new();
    private readonly object _gate = new();
    private RgssRuntimeInfo? _info;

    public PluginRuntimeState State { get; private set; } = PluginRuntimeState.Created;
    public RgssRuntimeInfo? RuntimeInfo => _info;
    public int Frames => Volatile.Read(ref _frames);
    public RgssRenderedFrame? RenderedFrame { get { lock (_gate) return _frame; } }
    public IReadOnlyList<string> ScriptProblems { get { lock (_gate) return _problems.ToArray(); } }
    /// <summary>Plain folder for the game's writes (tests, tools). When null, writes go to the shared save container under <see cref="SaveRoot"/>.</summary>
    public string? SaveDirectory { get; set; }
    /// <summary>Root of the shared save container; defaults to the launcher's save folder.</summary>
    public string? SaveRoot { get; set; }
    /// <summary>Why saved files from an earlier session could not be used (corrupt, newer schema); empty when fine.</summary>
    public string SaveProblem { get; private set; } = "";
    public IRgssAudio Audio { get; set; } = new NullAudio();
    public IReadOnlyList<string> RtpRoots { get; set; } = Array.Empty<string>();
    /// <summary>Text the game shows with msgbox/print/p; the host may show a dialog.</summary>
    public Action<string>? OnMessage { get; set; }
    public bool GameEnded => _workerDone;
    private RgssAudioMixer? _mixer;
    public bool HasAudio => _mixer != null || Audio is not NullAudio;
    /// <summary>Sounds the game asked for that could not be played (MIDI, WMA, missing file).</summary>
    public IReadOnlyList<string> AudioProblems => _mixer?.Problems ?? Array.Empty<string>();
    /// <summary>Connects BGM/BGS/ME/SE to a sound device. Safe to call while the game runs.</summary>
    public void AttachAudio(IRgssAudioSink sink)
    {
        if (_files == null) return;
        _mixer = new RgssAudioMixer(_files, sink);
        Audio = _mixer;
        if (_world != null) _world.Audio = _mixer;
    }
    /// <summary>The first lines the game printed with puts/p/msgbox.</summary>
    public IReadOnlyList<string> Messages { get { var w = _world; if (w == null) return Array.Empty<string>(); lock (w.MessageLog) return w.MessageLog.ToArray(); } }

    public RgssVmRuntime(string pluginId, PluginGameInfo game, string shortId)
    {
        _pluginId = pluginId ?? throw new ArgumentNullException(nameof(pluginId));
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _short = shortId;
        (_gen, _scriptExt, _archiveExt, _generationName) = shortId switch
        {
            "xp" => (RgssGen.Xp, ".rxdata", ".rgssad", "rgss1"),
            "vx" => (RgssGen.Vx, ".rvdata", ".rgss2a", "RGSS202"),
            "vx-ace" => (RgssGen.Ace, ".rvdata2", ".rgss3a", "rgss3"),
            _ => throw new ArgumentException("Unknown RGSS generation: " + shortId),
        };
    }

    public void SetKey(RgssKey key, bool down) => _world?.Input.SetKey(key, down);
    public void ReleaseAllKeys() => _world?.Input.ReleaseAllKeys();

    public PluginOperationResult Initialize(EnginePluginRuntimeContext context)
    {
        if (State != PluginRuntimeState.Created) return Fail(PluginErrorCode.InvalidLifecycleTransition, "The runtime was already initialized.", "initialize");
        if (context?.Game == null) return Fail(PluginErrorCode.InvalidGame, "The runtime context is missing the detected game.", "initialize");
        if (!context.Game.EngineId.Equals(_pluginId, StringComparison.Ordinal) || !context.Selection.Plugin.Metadata.Id.Equals(_pluginId, StringComparison.Ordinal))
            return Fail(PluginErrorCode.UnsupportedEngine, "The runtime context does not match this plugin.", "initialize");

        var baseRuntime = new RgssEngineRuntime(_pluginId, _short, _generationName, _scriptExt, _archiveExt, _game);
        var baseResult = baseRuntime.Initialize(context);
        if (!baseResult.Success) return baseResult;
        _info = baseRuntime.RuntimeInfo;

        try
        {
            if (!Directory.Exists(_game.GameDirectory)) throw new DirectoryNotFoundException("Game directory not found: " + _game.GameDirectory);
            var archive = Directory.EnumerateFiles(_game.GameDirectory).FirstOrDefault(f => Path.GetExtension(f).Equals(_archiveExt, StringComparison.OrdinalIgnoreCase)
                || (_gen == RgssGen.Vx && Path.GetExtension(f).Equals(".rgss2a", StringComparison.OrdinalIgnoreCase)));
            if (RtpRoots.Count == 0)
            {
                var rtpKey = _short switch { "xp" => "rmxp", "vx" => "rmvx", _ => "rmvxace" };
                var found = new List<string>();
                foreach (var ort in UniversalRPG.Rtp.RtpAblage.Orte(rtpKey))
                {
                    var path = ort.StartsWith("user://", StringComparison.Ordinal) ? Godot.ProjectSettings.GlobalizePath(ort) : ort;
                    if (Directory.Exists(path)) found.Add(UniversalRPG.Rtp.RtpImport.FindRoot(path, rtpKey) ?? path);
                }
                RtpRoots = found;
            }
            _files = new RgssFileSystem(_game.GameDirectory, SaveDirectory, archive, RtpRoots);
            var scripts = _files.Read("Data/Scripts" + _scriptExt);
            if (scripts == null)
                return Fail(PluginErrorCode.InvalidGame, "Data/Scripts" + _scriptExt + " was not found in the game folder or its archive.", "initialize");
            if (SaveDirectory == null)
            {
                var title = string.IsNullOrWhiteSpace(_info?.Title) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(_game.GameDirectory)) : _info!.Title;
                var key = Convert.ToHexString(SHA256.HashData(scripts));
                var engineId = RgssContainerSaveStore.EngineIdFor(_short);
                var store = new RgssContainerSaveStore(SaveRoot ?? GameLibrary.SaveRoot, GameSaveStore.GameIdFor(engineId, title, key), engineId, title);
                SaveProblem = store.LoadProblem;
                _files = new RgssFileSystem(_game.GameDirectory, null, archive, RtpRoots, store);
            }
        }
        catch (Exception ex)
        {
            return Fail(PluginErrorCode.InvalidGame, "Failed to open the game: " + ex.Message, "initialize");
        }
        State = PluginRuntimeState.Initialized;
        return PluginOperationResult.Succeeded(new[] { PluginDiagnostic.Info(_short + ".runtime-initialized", "Prepared the " + _short + " runtime on the managed Ruby VM.", _pluginId) });
    }

    public PluginOperationResult Start()
    {
        if (State != PluginRuntimeState.Initialized) return Fail(PluginErrorCode.InvalidLifecycleTransition, "The runtime must be initialized before it starts.", "start");
        InstallTextRenderer();
        _world = new RgssWorld(_gen, _files!) { Audio = Audio, OnMessage = OnMessage, Cancel = _cts.Token };
        _world.Present = OnPresent;
        _worker = new Thread(Work, WorkerStackBytes) { IsBackground = true, Name = "rgss-vm-" + _short };
        _worker.Start();
        State = PluginRuntimeState.Running;
        return PluginOperationResult.Succeeded();
    }

    private static void InstallTextRenderer()
    {
        // Real fonts through Godot's text server when it is there; otherwise the built-in pixel font stays.
        try
        {
            if (RgssText.Renderer is UniversalRPG.App.Ui.RgssGodotTextRenderer) return;
            if (Godot.TextServerManager.GetPrimaryInterface() != null) RgssText.Renderer = new UniversalRPG.App.Ui.RgssGodotTextRenderer();
        }
        catch (Exception) { }
    }

    private void OnPresent(Surface s)
    {
        var buf = new Rm2kPixelBuffer(s.W, s.H);
        Array.Copy(s.P, buf.Pixels, Math.Min(s.P.Length, buf.Pixels.Length));
        lock (_gate) _frame = new RgssRenderedFrame(buf, "");
        Interlocked.Increment(ref _frames);
        _world!.It.Steps = 0;
        RunTestHook();
        _frameReady.Release();
        _resume.Wait(_cts.Token);
        _world.It.Steps = 0;
    }

    private int _hookDone;

    /// <summary>Test hook for the flow probe: <c>URPG_RGSS_EVAL=frame:file.rb</c> runs a Ruby file once on the VM thread at that frame; its result lands in <see cref="Messages"/>.</summary>
    private void RunTestHook()
    {
        var spec = Environment.GetEnvironmentVariable("URPG_RGSS_EVAL");
        if (string.IsNullOrEmpty(spec) || _hookDone != 0) return;
        var cut = spec.IndexOf(':');
        if (cut < 1 || !int.TryParse(spec.AsSpan(0, cut), out var at) || _frames < at) return;
        _hookDone = 1;
        try
        {
            var r = _world!.It.Eval(File.ReadAllText(spec[(cut + 1)..]), "(hook)");
            _world.Message("HOOK: " + (r is RString rs ? rs.Value : r?.ToString() ?? "nil"));
        }
        catch (Exception ex) { _world!.Message("HOOK failed: " + ex.Message); }
    }

    private static string Where(Interp pIt, RubyError pError)
    {
        try
        {
            if (pIt.Send(pError.Exc, "backtrace") is RArray bt && bt.L.Count > 0 && bt.L[0] is RString first)
            {
                return " (at " + first.Value + ")";
            }
        }
        catch (Exception) { }
        return "";
    }

    private void Problem(string text)
    {
        lock (_gate) if (_problems.Count < 64 && !_problems.Contains(text)) _problems.Add(text);
    }

    private void Work()
    {
        try
        {
            _resume.Wait(_cts.Token);
            UniversalRPG.App.Ui.RgssGodotTextRenderer.GameFile = path => _files!.Read(path);
            var it = new Interp { Cancellation = _cts.Token, StepLimit = StepsPerFrame, LenientSuperclass = true };
            var w = _world!;
            it.Output = s => w.Message(s.TrimEnd('\n'));
            it.ErrOutput = it.Output;
            RgssBinder.Install(it, w);
            RunScripts(it);
        }
        catch (OperationCanceledException) { }
        catch (RgssQuitException) { }
        catch (Exception ex) { Problem("runtime: " + ex.Message); }
        finally
        {
            PublishEndNote();
            _workerDone = true;
            try { _frameReady.Release(); } catch (ObjectDisposedException) { }
        }
    }

    /// <summary>When the game stops with an error, the last picture stays and carries the reason, so the player sees why it froze.</summary>
    private void PublishEndNote()
    {
        string? note;
        lock (_gate) note = _problems.Count > 0 ? _problems[0] : null;
        if (note == null || _world == null) return;
        var last = _world.LastFrame;
        var buf = new Rm2kPixelBuffer(last?.W ?? _world.Width, last?.H ?? _world.Height);
        if (last != null) Array.Copy(last.P, buf.Pixels, Math.Min(last.P.Length, buf.Pixels.Length));
        else for (var o = 3; o < buf.Pixels.Length; o += 4) buf.Pixels[o] = 255;
        lock (_gate) _frame = new RgssRenderedFrame(buf, note);
        Interlocked.Increment(ref _frames);
    }

    private void RunScripts(Interp it)
    {
        var bytes = _files!.Read("Data/Scripts" + _scriptExt);
        if (bytes == null) { Problem("Data/Scripts" + _scriptExt + " is missing."); return; }
        List<(string name, string code)> scripts;
        try
        {
            var arr = (RArray)it.Send(it.ObjectClass.Consts["Marshal"], "load", RString.FromBytes(bytes, true))!;
            scripts = new();
            foreach (var e in arr.L)
            {
                var row = (RArray)e!;
                var name = row.L[1] is RString n ? n.Value : "?";
                var data = ((RString)row.L[2]!).ToBytes();
                scripts.Add((name, Inflate(data)));
            }
        }
        catch (Exception ex) when (ex is RubyError or InvalidDataException or InvalidCastException or ArgumentOutOfRangeException)
        {
            Problem("Scripts" + _scriptExt + " could not be read: " + ex.Message); return;
        }

        if (_gen == RgssGen.Xp)
        {
            try { it.Eval(UniversalRPG.RgssVm.RgssRpgModule.Xp, "RPG (built in)"); }
            catch (RubyError e) { Problem($"Built-in RPG module: {e.Message}"); return; }
        }
        else
        {
            try { it.Eval(UniversalRPG.RgssVm.RgssRpgModule.VxAce, "RPG (built in)"); }
            catch (RubyError e) { Problem($"Built-in RPG module: {e.Message}"); return; }
        }
        for (var i = 0; i < scripts.Count; i++)
        {
            var (name, code) = scripts[i];
            if (code.Trim().Length == 0) continue;
            try { it.Eval(code, name); }
            catch (RgssQuitException) { return; }
            catch (RubyError e) when (e.Exc.Class == it.SystemExitClass) { return; }
            catch (RubyError e) { Problem($"Script '{name}': {e.Message}{Where(it, e)}"); return; }
            catch (VmLimitException e) { Problem($"Script '{name}': {e.Message}"); return; }
        }
    }

    private static string Inflate(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var o = new MemoryStream();
        var buf = new byte[81920]; int n; long total = 0;
        while ((n = z.Read(buf, 0, buf.Length)) > 0) { total += n; if (total > 32L * 1024 * 1024) throw new InvalidDataException("script too large"); o.Write(buf, 0, n); }
        return new UTF8Encoding(false).GetString(o.ToArray());
    }

    public PluginOperationResult Update(double deltaSeconds)
    {
        if (State != PluginRuntimeState.Running) return Fail(PluginErrorCode.InvalidLifecycleTransition, "The runtime is not running.", "update");
        if (_workerDone) return PluginOperationResult.Succeeded();
        _accumulator += Math.Max(0, deltaSeconds) * (_world!.FrameRate);
        var count = Math.Min((int)_accumulator, MaxFramesPerUpdate);
        _accumulator = count == MaxFramesPerUpdate ? 0 : _accumulator - count;
        for (var i = 0; i < count && !_workerDone; i++) Step();
        return PluginOperationResult.Succeeded();
    }

    /// <summary>Lets the game run to its next <c>Graphics.update</c> (or to its end). Used by Update and by tests.</summary>
    public void Step()
    {
        if (State != PluginRuntimeState.Running || _workerDone) return;
        _resume.Release();
        _frameReady.Wait();
    }

    public PluginOperationResult Stop()
    {
        if (State == PluginRuntimeState.Stopped || State == PluginRuntimeState.Disposed) return PluginOperationResult.Succeeded();
        Shutdown();
        State = PluginRuntimeState.Stopped;
        return PluginOperationResult.Succeeded();
    }

    private void Shutdown()
    {
        if (_mixer != null) foreach (var c in new[] { "bgm", "bgs", "me", "se" }) _mixer.Stop(c, 0);
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _resume.Release(); } catch (ObjectDisposedException) { }
        _worker?.Join(TimeSpan.FromSeconds(5));
    }

    public void Dispose()
    {
        if (State == PluginRuntimeState.Disposed) return;
        Shutdown();
        State = PluginRuntimeState.Disposed;
    }

    private PluginOperationResult Fail(PluginErrorCode code, string message, string phase)
        => PluginOperationResult.Failed(PluginError.Create(code, message, _pluginId, phase));
}
