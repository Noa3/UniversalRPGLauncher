using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UniversalRPG.Core;

namespace UniversalRPG.RgssVm;

/// <summary>Where the files a game writes (its own save slots, config) end up.</summary>
public interface IRgssSaveStore
{
    IReadOnlyCollection<string> Names { get; }
    byte[]? Get(string name);
    void Put(string name, byte[] data);
    bool Remove(string name);
}

/// <summary>
/// Keeps a game's written files in the shared <see cref="GameSaveStore"/> container (engine ids rgss-xp, rgss-vx,
/// rgss-vxace, payload schema 1: <c>{"files":{"Save1.rxdata":"&lt;base64&gt;"}}</c>), one container slot per game.
/// The game keeps managing its own slots (Save1..N) exactly as it would in its folder; the launcher just owns where they live.
/// </summary>
public sealed class RgssContainerSaveStore : IRgssSaveStore
{
    public const int PayloadSchema = 1;
    public const int ContainerSlot = 1;
    public const int MaxFiles = 256;
    public const long MaxFileBytes = 4L * 1024 * 1024;
    public const long MaxTotalBytes = 8L * 1024 * 1024;   // base64 + zlib still fit the container's 16 MiB bound

    private readonly string _root, _gameId, _engineId, _title;
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private long _playSeconds;
    public string LoadProblem { get; private set; } = "";

    public RgssContainerSaveStore(string saveRoot, string gameId, string engineId, string title)
    {
        _root = saveRoot; _gameId = gameId; _engineId = engineId; _title = title;
        Load();
    }

    public static string EngineIdFor(string shortId) => shortId switch { "xp" => "rgss-xp", "vx" => "rgss-vx", "vx-ace" => "rgss-vxace", _ => throw new ArgumentException(shortId) };

    private void Load()
    {
        if (!File.Exists(GameSaveStore.SlotPath(_root, _gameId, ContainerSlot))) return;
        if (!GameSaveStore.TryLoad(_root, _gameId, ContainerSlot, _engineId, out var env, out var problem)) { LoadProblem = problem; return; }
        try
        {
            if (env!.PayloadSchema != PayloadSchema) { LoadProblem = $"The saved files use schema {env.PayloadSchema}; this version reads schema {PayloadSchema}."; return; }
            using var doc = JsonDocument.Parse(env.PayloadJson);
            if (!doc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object) { LoadProblem = "The saved files are missing."; return; }
            var loaded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); long total = 0;
            foreach (var p in files.EnumerateObject())
            {
                var name = RgssFileSystem.Clean(p.Name);
                if (name == null || name.Length == 0 || loaded.Count >= MaxFiles) { LoadProblem = "A saved file has an invalid name."; return; }
                var data = Convert.FromBase64String(p.Value.GetString() ?? "");
                total += data.Length;
                if (data.Length > MaxFileBytes || total > MaxTotalBytes) { LoadProblem = "The saved files are too large."; return; }
                loaded[name] = data;
            }
            foreach (var kv in loaded) _files[kv.Key] = kv.Value;
            _playSeconds = env.PlaySeconds;
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException) { LoadProblem = "The saved files could not be read: " + e.Message; }
    }

    public IReadOnlyCollection<string> Names { get { lock (_gate) return _files.Keys.ToArray(); } }
    public byte[]? Get(string name) { lock (_gate) return _files.TryGetValue(name, out var d) ? (byte[])d.Clone() : null; }

    public void Put(string name, byte[] data)
    {
        lock (_gate)
        {
            if (data.LongLength > MaxFileBytes) throw new IOException("The file is too large to save.");
            var had = _files.TryGetValue(name, out var old);
            if (!had && _files.Count >= MaxFiles) throw new IOException("Too many saved files.");
            if (_files.Where(kv => !kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Sum(kv => (long)kv.Value.Length) + data.Length > MaxTotalBytes) throw new IOException("The saved files are too large.");
            _files[name] = (byte[])data.Clone();
            try { Persist(); }
            catch { if (had) _files[name] = old!; else _files.Remove(name); throw; }
        }
    }

    public bool Remove(string name)
    {
        lock (_gate)
        {
            if (!_files.Remove(name, out var old)) return false;
            try { Persist(); } catch { _files[name] = old; throw; }
            return true;
        }
    }

    private void Persist()
    {
        var dict = _files.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(kv => kv.Key, kv => Convert.ToBase64String(kv.Value));
        var json = JsonSerializer.Serialize(new { files = dict });
        var env = new SaveEnvelope(_engineId, PayloadSchema, _title, ContainerSlot, DateTime.UtcNow, _playSeconds, json);
        if (!GameSaveStore.Save(_root, _gameId, env, out var problem)) throw new IOException(problem);
    }
}

/// <summary>A save store that only lives in memory (tests).</summary>
public sealed class RgssMemorySaveStore : IRgssSaveStore
{
    public readonly Dictionary<string, byte[]> Files = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyCollection<string> Names => Files.Keys.ToArray();
    public byte[]? Get(string name) => Files.TryGetValue(name, out var d) ? d : null;
    public void Put(string name, byte[] data) => Files[name] = data;
    public bool Remove(string name) => Files.Remove(name);
}
