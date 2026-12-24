using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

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
}
