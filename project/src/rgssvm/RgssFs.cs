using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniversalRPG.Rgss;

namespace UniversalRPG.RgssVm;

/// <summary>What a game's scripts may touch: its own folder (and archive), RTP folders, and one save folder.</summary>
public interface IRgssFiles
{
    byte[]? Read(string relative);
    bool FileExists(string relative);
    bool DirectoryExists(string relative);
    IReadOnlyList<string> List(string relative);
    void Write(string relative, byte[] data);
    bool Delete(string relative);
}

/// <summary>Layered, case-insensitive, sandboxed file access. Writes only ever reach the save folder.</summary>
public sealed class RgssFileSystem : IRgssFiles
{
    public const long MaxReadBytes = 256L * 1024 * 1024;
    public const long MaxWriteBytes = 64L * 1024 * 1024;
    private readonly string _gameDir;
    private readonly string? _saveDir;
    private readonly IRgssSaveStore? _store;
    private readonly List<string> _rtp = new();
    private Dictionary<string, RgssArchiveEntry>? _archive;
    private byte[]? _archiveBytes;
    private readonly string _archiveName = "";
    private readonly Dictionary<string, string> _memory = new();

    public RgssFileSystem(string gameDir, string? saveDir, string? archivePath = null, IEnumerable<string>? rtpRoots = null, IRgssSaveStore? store = null)
    {
        _store = store;
        _gameDir = Path.GetFullPath(gameDir);
        _saveDir = saveDir == null ? null : Path.GetFullPath(saveDir);
        if (_saveDir != null) Directory.CreateDirectory(_saveDir);
        if (rtpRoots != null) foreach (var r in rtpRoots) if (Directory.Exists(r)) _rtp.Add(Path.GetFullPath(r));
        if (archivePath != null && File.Exists(archivePath))
        {
            _archiveName = Path.GetFileName(archivePath);
            _archiveBytes = File.ReadAllBytes(archivePath);
            var list = new RgssArchiveReader().ListEntries(_archiveBytes, _archiveName);
            if (list.Success && list.Value != null)
            {
                _archive = new Dictionary<string, RgssArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in list.Value) _archive[e.Name.Replace('\\', '/')] = e;
            }
        }
    }

    public bool HasArchive => _archive != null;
    public string SaveDirectory => _saveDir ?? "";
    public string GameDirectory => _gameDir;

    /// <summary>Normalises a script path; null when it tries to leave the game (absolute, drive, "..").</summary>
    public static string? Clean(string path)
    {
        if (path.Length == 0 || path.Length > 1024 || path.Contains('\0')) return null;
        var p = path.Replace('\\', '/');
        if (p.StartsWith('/') || (p.Length > 1 && p[1] == ':')) return null;
        var parts = new List<string>();
        foreach (var seg in p.Split('/'))
        {
            if (seg.Length == 0 || seg == ".") continue;
            if (seg == "..") return null;
            if (seg.TrimEnd(' ', '.') != seg) return null;
            parts.Add(seg);
        }
        return string.Join('/', parts);
    }

    private static string? Resolve(string root, string rel)
    {
        var cur = root;
        var parts = rel.Length == 0 ? Array.Empty<string>() : rel.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            var cand = Path.Combine(cur, parts[i]);
            if (!File.Exists(cand) && !Directory.Exists(cand))
            {
                string? found = null;
                try
                {
                    foreach (var e in Directory.EnumerateFileSystemEntries(cur))
                        if (string.Equals(Path.GetFileName(e), parts[i], StringComparison.OrdinalIgnoreCase)) { found = e; break; }
                }
                catch (IOException) { return null; }
                if (found == null) return null;
                cand = found;
            }
            if ((File.GetAttributes(cand) & FileAttributes.ReparsePoint) != 0) return null;
            cur = cand;
        }
        return cur;
    }

    private IEnumerable<string> Roots()
    {
        if (_saveDir != null) yield return _saveDir;
        yield return _gameDir;
        foreach (var r in _rtp) yield return r;
    }

    public byte[]? Read(string relative)
    {
        var rel = Clean(relative); if (rel == null) return null;
        if (_memory.ContainsKey(rel)) return null;
        if (_store != null && _store.Get(rel) is { } saved) return saved;
        foreach (var root in Roots())
        {
            var p = Resolve(root, rel);
            if (p != null && File.Exists(p))
            {
                var info = new FileInfo(p);
                if (info.Length > MaxReadBytes) throw new IOException("File is too large: " + rel);
                return File.ReadAllBytes(p);
            }
        }
        if (_archive != null && _archive.TryGetValue(rel, out var entry))
        {
            var r = new RgssArchiveReader().ReadEntry(_archiveBytes!, entry, _archiveName);
            return r.Success ? r.Value : null;
        }
        return null;
    }

    public bool FileExists(string relative)
    {
        var rel = Clean(relative); if (rel == null) return false;
        if (_store != null && _store.Names.Contains(rel, StringComparer.OrdinalIgnoreCase)) return true;
        foreach (var root in Roots()) { var p = Resolve(root, rel); if (p != null && File.Exists(p)) return true; }
        return _archive != null && _archive.ContainsKey(rel);
    }

    public bool DirectoryExists(string relative)
    {
        var rel = Clean(relative); if (rel == null) return false;
        if (rel.Length == 0) return true;
        if (_store != null && _store.Names.Any(k => k.StartsWith(rel + "/", StringComparison.OrdinalIgnoreCase))) return true;
        foreach (var root in Roots()) { var p = Resolve(root, rel); if (p != null && Directory.Exists(p)) return true; }
        return _archive != null && _archive.Keys.Any(k => k.StartsWith(rel + "/", StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> List(string relative)
    {
        var rel = Clean(relative); if (rel == null) return Array.Empty<string>();
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Roots())
        {
            var p = Resolve(root, rel);
            if (p == null || !Directory.Exists(p)) continue;
            try { foreach (var e in Directory.EnumerateFileSystemEntries(p)) { if (names.Count >= 20000) break; names.Add(Path.GetFileName(e)); } } catch (IOException) { }
        }
        if (_store != null)
        {
            var sp = rel.Length == 0 ? "" : rel + "/";
            foreach (var k in _store.Names)
                if (k.StartsWith(sp, StringComparison.OrdinalIgnoreCase)) { var rest = k.Substring(sp.Length); var slash = rest.IndexOf('/'); names.Add(slash < 0 ? rest : rest.Substring(0, slash)); }
        }
        if (_archive != null)
        {
            var prefix = rel.Length == 0 ? "" : rel + "/";
            foreach (var k in _archive.Keys)
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { var rest = k.Substring(prefix.Length); var slash = rest.IndexOf('/'); names.Add(slash < 0 ? rest : rest.Substring(0, slash)); }
        }
        return names.ToList();
    }

    public void Write(string relative, byte[] data)
    {
        var rel = Clean(relative) ?? throw new UnauthorizedAccessException("Path is outside the game: " + relative);
        if (_store != null)
        {
            if (rel.Length == 0 || rel.Length > 200 || data.LongLength > MaxWriteBytes) throw new IOException("File is too large to save.");
            _store.Put(rel, data); return;
        }
        if (_saveDir == null) throw new UnauthorizedAccessException("This game may not write files.");
        if (rel.Length == 0 || data.LongLength > MaxWriteBytes) throw new IOException("File is too large to save.");
        var dir = _saveDir; var parts = rel.Split('/');
        for (var i = 0; i < parts.Length - 1; i++) { dir = Path.Combine(dir, parts[i]); Directory.CreateDirectory(dir); }
        var existing = Resolve(_saveDir, rel);
        File.WriteAllBytes(existing ?? Path.Combine(dir, parts[^1]), data);
    }

    public bool Delete(string relative)
    {
        var rel = Clean(relative); if (rel == null) return false;
        if (_store != null) return _store.Remove(rel);
        if (_saveDir == null) return false;
        var p = Resolve(_saveDir, rel);
        if (p == null || !File.Exists(p)) return false;
        File.Delete(p); return true;
    }
}

/// <summary>In memory file system for tests.</summary>
public sealed class RgssMemoryFiles : IRgssFiles
{
    public readonly Dictionary<string, byte[]> Files = new(StringComparer.OrdinalIgnoreCase);
    public byte[]? Read(string relative) { var r = RgssFileSystem.Clean(relative); return r != null && Files.TryGetValue(r, out var b) ? b : null; }
    public bool FileExists(string relative) { var r = RgssFileSystem.Clean(relative); return r != null && Files.ContainsKey(r); }
    public bool DirectoryExists(string relative) { var r = RgssFileSystem.Clean(relative); return r != null && (r.Length == 0 || Files.Keys.Any(k => k.StartsWith(r + "/", StringComparison.OrdinalIgnoreCase))); }
    public IReadOnlyList<string> List(string relative)
    {
        var r = RgssFileSystem.Clean(relative); if (r == null) return Array.Empty<string>();
        var prefix = r.Length == 0 ? "" : r + "/";
        return Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(k => { var rest = k.Substring(prefix.Length); var s = rest.IndexOf('/'); return s < 0 ? rest : rest.Substring(0, s); }).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }
    public void Write(string relative, byte[] data) { var r = RgssFileSystem.Clean(relative) ?? throw new UnauthorizedAccessException(relative); Files[r] = data; }
    public bool Delete(string relative) { var r = RgssFileSystem.Clean(relative); return r != null && Files.Remove(r); }
}
