using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UniversalRPG.Web;

namespace UniversalRPG.Core;

/// <summary>Export and import of one game's saves as a ZIP (backup, device transfer).</summary>
/// <remarks>
/// Import never trusts the archive: it goes through <see cref="SafeArchiveExtractor"/> into a
/// temporary directory, every slot must be a valid container for the expected engine, and only
/// then are slots copied in. Existing slots are kept unless the caller allows overwriting, so a
/// transfer cannot silently destroy newer progress.
/// </remarks>
public static class SaveBackup
{
    public static bool Export(string pSaveRoot, string pGameId, string pZipPath, out string pProblem)
    {
        pProblem = "";
        try
        {
            var slots = GameSaveStore.List(pSaveRoot, pGameId);
            if (slots.Count == 0)
            {
                pProblem = "There are no saves to export.";
                return false;
            }
            var temporary = pZipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach (var slot in slots)
                    {
                        zip.CreateEntryFromFile(
                            GameSaveStore.SlotPath(pSaveRoot, pGameId, slot.Slot), "slot" + slot.Slot + GameSaveStore.Extension);
                    }
                }
                File.Move(temporary, pZipPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            pProblem = "The backup could not be written: " + exception.Message;
            return false;
        }
    }

    /// <summary>Imports a backup; returns the slots that were written.</summary>
    public static IReadOnlyList<int> Import(
        string pZipPath, string pSaveRoot, string pGameId, string pExpectedEngineId,
        bool pOverwrite, out string pProblem)
    {
        pProblem = "";
        var written = new List<int>();
        var staging = Path.Combine(Path.GetTempPath(), "urpg-saveimport-" + Guid.NewGuid().ToString("N"));
        try
        {
            var limits = new ArchiveExtractionLimits { MaxEntries = GameSaveStore.MaxSlots, MaxDepth = 1 };
            var result = SafeArchiveExtractor.Extract(pZipPath, staging, limits);
            if (!result.Success)
            {
                pProblem = result.Reason;
                return written;
            }

            // Validate everything before touching the save directory.
            var pending = new List<SaveEnvelope>();
            foreach (var file in Directory.GetFiles(staging).OrderBy(pFile => pFile, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (!name.StartsWith("slot", StringComparison.Ordinal) || !name.EndsWith(GameSaveStore.Extension, StringComparison.Ordinal)
                    || !int.TryParse(name[4..^GameSaveStore.Extension.Length], out var slot)
                    || slot < 1 || slot > GameSaveStore.MaxSlots)
                {
                    pProblem = $"Unexpected file '{name}' in the backup.";
                    return written;
                }
                var probeRoot = Path.Combine(staging, "probe");
                var probeDirectory = Path.Combine(probeRoot, "g");
                Directory.CreateDirectory(probeDirectory);
                File.Copy(file, Path.Combine(probeDirectory, name), overwrite: true);
                if (!GameSaveStore.TryLoad(probeRoot, "g", slot, pExpectedEngineId, out var envelope, out var problem))
                {
                    pProblem = $"'{name}' is not a valid save: {problem}";
                    return written;
                }
                pending.Add(envelope!);
            }

            foreach (var envelope in pending)
            {
                if (!pOverwrite && File.Exists(GameSaveStore.SlotPath(pSaveRoot, pGameId, envelope.Slot)))
                {
                    continue;
                }
                if (!GameSaveStore.Save(pSaveRoot, pGameId, envelope, out pProblem))
                {
                    return written;
                }
                written.Add(envelope.Slot);
            }
            return written;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            pProblem = "The backup could not be imported: " + exception.Message;
            return written;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
            catch (IOException)
            {
            }
        }
    }

    // ---- MV / MZ: the engine's own files (file{N}.rmmzsave / .rvdata2 and global) ----

    private static IEnumerable<string> NativeNames()
    {
        for (var id = 1; id <= MzSaveStore.MaxSavefiles; id++)
        {
            yield return MzSaveStore.SlotName(id);
        }
        yield return MzSaveStore.GlobalName;
    }

    /// <summary>Exports the readable MV/MZ save files of one game; generation is "MV" or "MZ".</summary>
    public static bool ExportNative(string pSaveDirectory, string pGeneration, string pZipPath, out string pProblem)
    {
        pProblem = "";
        try
        {
            var suffix = MzSaveStore.GetSuffix(pGeneration);
            var files = new List<(string Name, string Path)>();
            foreach (var name in NativeNames())
            {
                if (MzSaveStore.Exists(pSaveDirectory, name, pGeneration))
                {
                    files.Add((name + suffix, MzSaveStore.PathOf(pSaveDirectory, name, suffix)));
                }
            }
            if (files.Count == 0)
            {
                pProblem = "There are no saves to export.";
                return false;
            }
            var temporary = pZipPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    foreach (var (name, path) in files)
                    {
                        zip.CreateEntryFromFile(path, name);
                    }
                }
                File.Move(temporary, pZipPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            pProblem = "The backup could not be written: " + exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Imports an MV/MZ backup. Every file is validated (bounded zlib JSON of the right generation)
    /// before anything is written; existing files are kept unless <paramref name="pOverwrite"/>.
    /// The <c>global</c> info file is only written when none exists, so a merged slot list is never
    /// replaced by a stale one. Returns the file names that were written.
    /// </summary>
    public static IReadOnlyList<string> ImportNative(
        string pZipPath, string pSaveDirectory, string pGeneration, bool pOverwrite, out string pProblem)
    {
        pProblem = "";
        var written = new List<string>();
        var staging = Path.Combine(Path.GetTempPath(), "urpg-nativeimport-" + Guid.NewGuid().ToString("N"));
        try
        {
            var suffix = MzSaveStore.GetSuffix(pGeneration);
            var limits = new ArchiveExtractionLimits { MaxEntries = MzSaveStore.MaxSavefiles + 1, MaxDepth = 1 };
            var result = SafeArchiveExtractor.Extract(pZipPath, staging, limits);
            if (!result.Success)
            {
                pProblem = result.Reason;
                return written;
            }

            var allowed = new HashSet<string>(NativeNames(), StringComparer.Ordinal);
            var pending = new List<(string Name, string Path)>();
            foreach (var file in Directory.GetFiles(staging).OrderBy(pFile => pFile, StringComparer.Ordinal))
            {
                var fileName = Path.GetFileName(file);
                if (!fileName.EndsWith(suffix, StringComparison.Ordinal)
                    || !allowed.Contains(fileName[..^suffix.Length]))
                {
                    pProblem = $"Unexpected file '{fileName}' in the backup (expected {pGeneration} saves).";
                    return written;
                }
                var name = fileName[..^suffix.Length];
                if (!MzSaveStore.TryLoad(staging, name, pGeneration, out _, out var problem))
                {
                    pProblem = $"'{fileName}' is not a valid {pGeneration} save: {problem}";
                    return written;
                }
                pending.Add((name, file));
            }

            Directory.CreateDirectory(pSaveDirectory);
            foreach (var (name, source) in pending)
            {
                var target = MzSaveStore.PathOf(pSaveDirectory, name, suffix);
                var exists = File.Exists(target);
                if (exists && (!pOverwrite || name == MzSaveStore.GlobalName))
                {
                    continue;
                }
                var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(source, temporary, overwrite: false);
                    File.Move(temporary, target, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                written.Add(name + suffix);
            }
            return written;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            pProblem = "The backup could not be imported: " + exception.Message;
            return written;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
