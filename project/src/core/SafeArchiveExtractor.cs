using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace UniversalRPG.Core;

/// <summary>Resource limits for extracting an untrusted archive.</summary>
public sealed class ArchiveExtractionLimits
{
    public int MaxEntries { get; init; } = 20000;
    public long MaxFileBytes { get; init; } = 512L * 1024 * 1024;
    public long MaxTotalBytes { get; init; } = 4L * 1024 * 1024 * 1024;
    public int MaxPathLength { get; init; } = 240;
    public int MaxDepth { get; init; } = 32;

    /// <summary>Largest allowed expanded/compressed ratio for one file (zip bombs).</summary>
    public double MaxRatio { get; init; } = 200.0;

    /// <summary>The ratio is only checked above this expanded size, so tiny files never trip it.</summary>
    public long RatioFloorBytes { get; init; } = 1024 * 1024;
}

/// <summary>Outcome of one extraction attempt. Nothing is left on disk when Success is false.</summary>
public sealed class ArchiveExtractionResult
{
    public bool Success { get; init; }
    public string Reason { get; init; } = "";
    public string Directory { get; init; } = "";
    public int Files { get; init; }
    public long Bytes { get; init; }
}

/// <summary>
/// Extracts a ZIP from an untrusted source into a fresh, app-owned staging directory.
/// </summary>
/// <remarks>
/// Rejects the whole archive (and deletes the staging directory) on the first violation:
/// absolute, drive or UNC paths, <c>..</c>, control characters, reserved Windows device
/// names, trailing dots or spaces, symbolic-link entries, duplicate names (also by case or
/// Unicode normalization), and any exceeded entry, size, depth or expansion-ratio limit.
/// Sizes are enforced on the bytes actually written, not on the sizes the archive declares.
/// The destination must not exist yet; the caller registers the result only after success.
/// </remarks>
public static class SafeArchiveExtractor
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static ArchiveExtractionResult Extract(
        string pArchivePath, string pStagingDirectory, ArchiveExtractionLimits? pLimits = null)
    {
        var limits = pLimits ?? new ArchiveExtractionLimits();
        var staging = Path.GetFullPath(pStagingDirectory);
        if (Directory.Exists(staging) || File.Exists(staging))
        {
            return Fail("The staging directory already exists; it must be new and empty.");
        }

        try
        {
            Directory.CreateDirectory(staging);
            var result = ExtractInto(pArchivePath, staging, limits);
            if (!result.Success)
            {
                DeleteQuietly(staging);
            }
            return result;
        }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or UnauthorizedAccessException
                or NotSupportedException or ArgumentException)
        {
            DeleteQuietly(staging);
            return Fail("The archive could not be read: " + exception.GetType().Name);
        }
    }

    private static ArchiveExtractionResult ExtractInto(
        string pArchivePath, string pStaging, ArchiveExtractionLimits pLimits)
    {
        using var stream = File.OpenRead(pArchivePath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Count > pLimits.MaxEntries)
        {
            return Fail($"The archive has more than {pLimits.MaxEntries} entries.");
        }

        // First pass: validate every name before anything is written.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var plan = new List<(ZipArchiveEntry Entry, string Target, bool IsDirectory)>();
        foreach (var entry in archive.Entries)
        {
            var problem = ValidateName(entry.FullName, pLimits, out var isDirectory, out var segments);
            if (problem != null)
            {
                return Fail($"Entry '{Printable(entry.FullName)}' rejected: {problem}");
            }
            if (IsSymbolicLink(entry))
            {
                return Fail($"Entry '{Printable(entry.FullName)}' rejected: symbolic links are not allowed.");
            }
            if (!isDirectory && entry.Length > pLimits.MaxFileBytes)
            {
                return Fail($"Entry '{Printable(entry.FullName)}' exceeds the per-file size limit.");
            }

            var key = string.Join("/", segments)
                .Normalize(NormalizationForm.FormC)
                .ToUpperInvariant();
            if (!seen.Add(key))
            {
                return Fail($"Entry '{Printable(entry.FullName)}' collides with another entry (same name, case or Unicode form).");
            }

            var target = Path.GetFullPath(Path.Combine(new[] { pStaging }.Concat(segments).ToArray()));
            if (!target.StartsWith(pStaging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return Fail($"Entry '{Printable(entry.FullName)}' rejected: it leaves the destination.");
            }
            plan.Add((entry, target, isDirectory));
        }

        // A file may not also be used as a directory by another entry.
        var fileKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in plan.Where(pItem => !pItem.IsDirectory))
        {
            fileKeys.Add(item.Target.ToUpperInvariant());
        }
        foreach (var item in plan)
        {
            var parent = Path.GetDirectoryName(item.Target);
            while (parent != null && parent.Length > pStaging.Length)
            {
                if (fileKeys.Contains(parent.ToUpperInvariant()))
                {
                    return Fail($"Entry '{Printable(item.Entry.FullName)}' rejected: its parent is also a file.");
                }
                parent = Path.GetDirectoryName(parent);
            }
        }

        // Second pass: write, counting the bytes that really arrive.
        long total = 0;
        var files = 0;
        foreach (var (entry, target, isDirectory) in plan)
        {
            if (isDirectory)
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            long written = 0;
            using (var input = entry.Open())
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    total += read;
                    if (written > pLimits.MaxFileBytes)
                    {
                        return Fail($"Entry '{Printable(entry.FullName)}' exceeds the per-file size limit.");
                    }
                    if (total > pLimits.MaxTotalBytes)
                    {
                        return Fail("The archive exceeds the total size limit.");
                    }
                    if (written > pLimits.RatioFloorBytes
                        && entry.CompressedLength > 0
                        && written / (double)entry.CompressedLength > pLimits.MaxRatio)
                    {
                        return Fail($"Entry '{Printable(entry.FullName)}' expands suspiciously (zip bomb).");
                    }
                    output.Write(buffer, 0, read);
                }
            }
            files++;
        }

        return new ArchiveExtractionResult
        {
            Success = true,
            Directory = pStaging,
            Files = files,
            Bytes = total,
        };
    }

    /// <summary>Why a name is unsafe, or null when it is acceptable.</summary>
    private static string? ValidateName(
        string pName, ArchiveExtractionLimits pLimits, out bool pIsDirectory, out string[] pSegments)
    {
        pIsDirectory = false;
        pSegments = Array.Empty<string>();
        if (string.IsNullOrEmpty(pName) || pName.Length > pLimits.MaxPathLength)
        {
            return "empty or too long.";
        }
        foreach (var character in pName)
        {
            if (character < 0x20 || character == 0x7F || character == '\0')
            {
                return "control characters are not allowed.";
            }
        }
        if (pName.StartsWith('/') || pName.StartsWith('\\') || pName.Contains(':'))
        {
            return "absolute, drive or UNC paths are not allowed.";
        }

        pIsDirectory = pName.EndsWith('/') || pName.EndsWith('\\');
        var segments = pName.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Length > pLimits.MaxDepth)
        {
            return "empty or nested too deeply.";
        }
        foreach (var segment in segments)
        {
            if (segment == "." || segment == "..")
            {
                return "'.' and '..' segments are not allowed.";
            }
            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                return "names ending in a dot or space are not allowed.";
            }
            if (segment.IndexOfAny(new[] { '<', '>', '"', '|', '?', '*' }) >= 0)
            {
                return "characters reserved by Windows are not allowed.";
            }
            var stem = segment.Split('.')[0];
            if (Reserved.Contains(stem))
            {
                return "reserved device names are not allowed.";
            }
        }
        pSegments = segments;
        return null;
    }

    private static bool IsSymbolicLink(ZipArchiveEntry pEntry)
    {
        // Unix mode lives in the upper 16 bits of the external attributes; S_IFLNK = 0xA000.
        var mode = (pEntry.ExternalAttributes >> 16) & 0xF000;
        return mode == 0xA000;
    }

    private static string Printable(string pName)
    {
        var builder = new StringBuilder();
        foreach (var character in pName.Length > 80 ? pName[..80] : pName)
        {
            builder.Append(char.IsControl(character) ? '?' : character);
        }
        return builder.ToString();
    }

    private static ArchiveExtractionResult Fail(string pReason)
        => new() { Success = false, Reason = pReason };

    private static void DeleteQuietly(string pDirectory)
    {
        try
        {
            if (Directory.Exists(pDirectory))
            {
                Directory.Delete(pDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
