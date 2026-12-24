using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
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
    /// <summary>Folder where the game's writes (save files) go. Defaults to a per-game folder in the user's app data.</summary>
    public string? SaveDirectory { get; set; }
    public IRgssAudio Audio { get; set; } = new NullAudio();
    public IReadOnlyList<string> RtpRoots { get; set; } = Array.Empty<string>();
    /// <summary>Text the game shows with msgbox/print/p; the host may show a dialog.</summary>
    public Action<string>? OnMessage { get; set; }
    public bool GameEnded => _workerDone;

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
            SaveDirectory ??= DefaultSaveDirectory(_game.GameDirectory);
            _files = new RgssFileSystem(_game.GameDirectory, SaveDirectory, archive, RtpRoots);
            if (!_files.FileExists("Data/Scripts" + _scriptExt))
                return Fail(PluginErrorCode.InvalidGame, "Data/Scripts" + _scriptExt + " was not found in the game folder or its archive.", "initialize");
        }
        catch (Exception ex)
        {
            return Fail(PluginErrorCode.InvalidGame, "Failed to open the game: " + ex.Message, "initialize");
        }
        State = PluginRuntimeState.Initialized;
        return PluginOperationResult.Succeeded(new[] { PluginDiagnostic.Info(_short + ".runtime-initialized", "Prepared the " + _short + " runtime on the managed Ruby VM.", _pluginId) });
    }

    private static string DefaultSaveDirectory(string gameDir)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(gameDir)))).Substring(0, 16);
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
        return Path.Combine(root, "UniversalRPG", "rgss-saves", hash);
    }

    public PluginOperationResult Start()
    {
        if (State != PluginRuntimeState.Initialized) return Fail(PluginErrorCode.InvalidLifecycleTransition, "The runtime must be initialized before it starts.", "start");
        _world = new RgssWorld(_gen, _files!) { Audio = Audio, OnMessage = OnMessage, Cancel = _cts.Token };
        _world.Present = OnPresent;
        _worker = new Thread(Work, WorkerStackBytes) { IsBackground = true, Name = "rgss-vm-" + _short };
        _worker.Start();
        State = PluginRuntimeState.Running;
        return PluginOperationResult.Succeeded();
    }

    private void OnPresent(Surface s)
    {
        var buf = new Rm2kPixelBuffer(s.W, s.H);
        Array.Copy(s.P, buf.Pixels, Math.Min(s.P.Length, buf.Pixels.Length));
        lock (_gate) _frame = new RgssRenderedFrame(buf, "");
        Interlocked.Increment(ref _frames);
        _world!.It.Steps = 0;
        _frameReady.Release();
        _resume.Wait(_cts.Token);
        _world.It.Steps = 0;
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
            var it = new Interp { Cancellation = _cts.Token, StepLimit = StepsPerFrame };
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
            _workerDone = true;
            try { _frameReady.Release(); } catch (ObjectDisposedException) { }
        }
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

        for (var i = 0; i < scripts.Count; i++)
        {
            var (name, code) = scripts[i];
            if (code.Trim().Length == 0) continue;
            try { it.Eval(code, name); }
            catch (RgssQuitException) { return; }
            catch (RubyError e) when (e.Exc.Class == it.SystemExitClass) { return; }
            catch (RubyError e) { Problem($"Script '{name}': {e.Message}"); return; }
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
