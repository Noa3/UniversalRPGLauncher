using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UniversalRPG.Rtp;

/// <summary>
/// Bringing an RTP the user already has into the launcher: a folder (an installed RTP, or an unpacked installer) or a ZIP of it.
/// Nothing is run; files are copied. The result lands in <c>user://rtp/&lt;key&gt;</c>, where the runtimes look.
/// </summary>
public static class RtpImport
{
    /// <summary>Folder names that mark the root of an RTP, by engine key.</summary>
    private static string[] Markers(string pKey) => pKey switch
    {
        "rm2k" or "rm2k3" => new[] { "CharSet", "ChipSet", "Music", "System" },
        _ => new[] { "Graphics", "Audio" },
    };

    /// <summary>The folder that holds the RTP's own folders, searched a few levels down, or null.</summary>
    public static string? FindRoot(string pFolder, string pKey)
    {
        if (!Directory.Exists(pFolder)) return null;
        var marks = Markers(pKey);
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((pFolder, 0));
        while (queue.Count > 0)
        {
            var (dir, depth) = queue.Dequeue();
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch (Exception) { continue; }
            var names = subs.Select(Path.GetFileName).ToList();
            var hits = marks.Count(m => names.Any(n => string.Equals(n, m, StringComparison.OrdinalIgnoreCase)));
            if (hits >= 2 || (marks.Length == 2 && hits >= 1 && names.Any(n => string.Equals(n, "Graphics", StringComparison.OrdinalIgnoreCase)))) return dir;
            if (depth < 5) foreach (var s in subs) queue.Enqueue((s, depth + 1));
        }
        return null;
    }

    /// <summary>Copies a folder or unpacks a ZIP into <paramref name="pTarget"/> (the key's folder). Returns null on success, otherwise the reason.</summary>
    public static string? Import(string pSource, string pKey, string pTarget)
    {
        var temp = pTarget.TrimEnd('/', '\\') + ".import";
        try
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            string search;
            if (Directory.Exists(pSource))
            {
                search = pSource;
            }
            else if (File.Exists(pSource) && RtpEntpacker.IstZip(pSource))
            {
                var r = RtpEntpacker.Entpacke(pSource, temp);
                if (r.Dateien == 0) return "NOTHING";
                search = temp;
            }
            else return "NOTZIP";

            var root = FindRoot(search, pKey);
            if (root == null) return "NORTP";
            if (Directory.Exists(pTarget)) Directory.Delete(pTarget, true);
            Directory.CreateDirectory(pTarget);
            CopyTree(root, pTarget);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return "IO:" + e.Message;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception) { }
        }
    }

    private static void CopyTree(string pFrom, string pTo)
    {
        foreach (var dir in Directory.GetDirectories(pFrom, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(pTo, Path.GetRelativePath(pFrom, dir)));
        foreach (var file in Directory.GetFiles(pFrom, "*", SearchOption.AllDirectories))
        {
            var info = new FileInfo(file);
            if (info.Length == 0) continue; // a cut-off archive leaves empty files; they would hide a missing one
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            File.Copy(file, Path.Combine(pTo, Path.GetRelativePath(pFrom, file)), true);
        }
    }
}
