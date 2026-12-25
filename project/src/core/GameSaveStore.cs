using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UniversalRPG.Web;

namespace UniversalRPG.Core;

/// <summary>What a save slot shows in a menu, without its payload.</summary>
public sealed record SaveSlotInfo(
    int Slot, string EngineId, string Title, DateTime SavedUtc, long PlaySeconds, int PayloadSchema);

/// <summary>One loaded save: header plus the engine's own payload as JSON text.</summary>
public sealed record SaveEnvelope(
    string EngineId, int PayloadSchema, string Title, int Slot, DateTime SavedUtc,
    long PlaySeconds, string PayloadJson);

/// <summary>
/// The one save container every engine uses (RM2000/2003, XP, VX, VX Ace, MV, MZ).
/// </summary>
/// <remarks>
/// <para>
/// <strong>Layout.</strong> <c>{saveRoot}/{gameId}/slot{N}.urpgsave</c>, an app-owned directory;
/// imported game directories are never written. The file is a bounded, checksum-verified zlib
/// stream (the same primitives as <see cref="MzSaveStore"/>) holding UTF-8 JSON:
/// <c>{"format":"urpg-save","envelope":1,"engine":"...","schema":N,"title":"...","slot":N,
/// "savedUtc":"...","playSeconds":N,"payload":{...}}</c>.
/// </para>
/// <para>
/// <strong>Contract for engines.</strong> An engine serializes its complete durable state into
/// <c>payload</c> (any JSON object) and owns its <c>schema</c> number. Loading is two steps: this
/// store validates the container (format, envelope version, engine id, size, slot) and returns the
/// payload text; the engine then validates and applies it, and must leave live state untouched
/// when it refuses. Unknown or newer schemas are refused, never guessed at.
/// </para>
/// <para>
/// <strong>Safety.</strong> Names are portable ASCII, writes go to a unique temporary file and are
/// moved over the slot atomically (a failed write leaves the previous save intact), links are
/// refused, and every read is size-bounded.
/// </para>
/// </remarks>
public static class GameSaveStore
{
    public const string Format = "urpg-save";
    public const int EnvelopeVersion = 1;
    public const string Extension = ".urpgsave";
    public const int MaxSlots = 99;

    private static readonly object Gate = new();

    /// <summary>
    /// A stable, portable directory name for a game: sanitized title plus a hash of the
    /// engine id and the caller's identity key (for example a hash of the game's main data file,
    /// so a moved folder keeps its saves).
    /// </summary>
    public static string GameIdFor(string pEngineId, string pTitle, string pIdentityKey)
    {
        var clean = new string((pTitle ?? "").Where(char.IsAsciiLetterOrDigit).ToArray());
        if (clean.Length > 24)
        {
            clean = clean[..24];
        }
        if (clean.Length == 0)
        {
            clean = "game";
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(pEngineId + "\n" + pIdentityKey));
        return clean + "-" + Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    public static string SlotPath(string pSaveRoot, string pGameId, int pSlot)
    {
        if (string.IsNullOrWhiteSpace(pSaveRoot))
        {
            throw new ArgumentException("A save root is required.", nameof(pSaveRoot));
        }
        if (pSlot < 1 || pSlot > MaxSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(pSlot), $"Slots are 1..{MaxSlots}.");
        }
        if (string.IsNullOrEmpty(pGameId) || pGameId.Length > 64
            || !pGameId.All(pChar => char.IsAsciiLetterOrDigit(pChar) || pChar is '-' or '_'))
        {
            throw new ArgumentException("A game id may contain only letters, digits, '-' and '_'.", nameof(pGameId));
        }
        var gameDirectory = Path.Combine(Path.GetFullPath(pSaveRoot), pGameId);
        return Path.Combine(gameDirectory, "slot" + pSlot + Extension);
    }

    public static bool Save(
        string pSaveRoot, string pGameId, SaveEnvelope pEnvelope, out string pProblem)
    {
        pProblem = "";
        try
        {
            if (!IsPortable(pEnvelope.EngineId) || pEnvelope.PayloadSchema < 1)
            {
                pProblem = "The engine id or payload schema is invalid.";
                return false;
            }
            using (var check = JsonDocument.Parse(pEnvelope.PayloadJson))
            {
                if (check.RootElement.ValueKind != JsonValueKind.Object)
                {
                    pProblem = "The payload must be a JSON object.";
                    return false;
                }
            }

            return SaveFile(SlotPath(pSaveRoot, pGameId, pEnvelope.Slot), pEnvelope, out pProblem);
        }
        catch (Exception exception) when (
            exception is ArgumentException or JsonException)
        {
            pProblem = "The save could not be written: " + exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Path-based variant for engines that name their slots (slot 0 = named slot).
    /// The caller picks a file below an app-owned save directory.
    /// </summary>
    public static bool SaveFile(string pPath, SaveEnvelope pEnvelope, out string pProblem)
    {
        pProblem = "";
        try
        {
            if (!IsPortable(pEnvelope.EngineId) || pEnvelope.PayloadSchema < 1 || pEnvelope.Slot < 0 || pEnvelope.Slot > MaxSlots)
            {
                pProblem = "The engine id, payload schema or slot is invalid.";
                return false;
            }
            using (var check = JsonDocument.Parse(pEnvelope.PayloadJson))
            {
                if (check.RootElement.ValueKind != JsonValueKind.Object)
                {
                    pProblem = "The payload must be a JSON object.";
                    return false;
                }
            }
            var path = pPath;
            var json = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["format"] = Format,
                ["envelope"] = EnvelopeVersion,
                ["engine"] = pEnvelope.EngineId,
                ["schema"] = pEnvelope.PayloadSchema,
                ["title"] = pEnvelope.Title ?? "",
                ["slot"] = pEnvelope.Slot,
                ["savedUtc"] = pEnvelope.SavedUtc.ToUniversalTime().ToString("O"),
                ["playSeconds"] = pEnvelope.PlaySeconds,
                ["payload"] = JsonDocument.Parse(pEnvelope.PayloadJson).RootElement.Clone(),
            });
            var bytes = MzSaveStore.Zip(json);

            lock (Gate)
            {
                var directory = Path.GetDirectoryName(path)!;
                Directory.CreateDirectory(directory);
                RejectLink(directory);
                RejectLink(path);
                var temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(bytes);
                        file.Flush(true);
                    }
                    File.Move(temporary, path, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
            }
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or ArgumentException or JsonException or NotSupportedException)
        {
            pProblem = "The save could not be written: " + exception.Message;
            return false;
        }
    }

    /// <summary>Loads and validates the container. The engine still has to validate the payload.</summary>
    public static bool TryLoad(
        string pSaveRoot, string pGameId, int pSlot, string pExpectedEngineId,
        out SaveEnvelope? pEnvelope, out string pProblem)
    {
        return TryLoadFile(SlotPath(pSaveRoot, pGameId, pSlot), pExpectedEngineId, out pEnvelope, out pProblem);
    }

    /// <summary>Path-based variant of <see cref="TryLoad"/> for named slots.</summary>
    public static bool TryLoadFile(
        string pPath, string pExpectedEngineId, out SaveEnvelope? pEnvelope, out string pProblem)
    {
        pEnvelope = null;
        if (!TryRead(pPath, out var envelope, out pProblem))
        {
            return false;
        }
        if (!string.Equals(envelope!.EngineId, pExpectedEngineId, StringComparison.Ordinal))
        {
            pProblem = $"The save belongs to engine '{envelope.EngineId}', not '{pExpectedEngineId}'.";
            return false;
        }
        pEnvelope = envelope;
        return true;
    }

    public static IReadOnlyList<SaveSlotInfo> List(string pSaveRoot, string pGameId)
    {
        var result = new List<SaveSlotInfo>();
        for (var slot = 1; slot <= MaxSlots; slot++)
        {
            var path = SlotPath(pSaveRoot, pGameId, slot);
            if (File.Exists(path) && TryRead(path, out var envelope, out _))
            {
                result.Add(new SaveSlotInfo(
                    slot, envelope!.EngineId, envelope.Title, envelope.SavedUtc,
                    envelope.PlaySeconds, envelope.PayloadSchema));
            }
        }
        return result;
    }

    public static bool Remove(string pSaveRoot, string pGameId, int pSlot)
    {
        var path = SlotPath(pSaveRoot, pGameId, pSlot);
        lock (Gate)
        {
            if (!File.Exists(path))
            {
                return false;
            }
            RejectLink(path);
            File.Delete(path);
            return true;
        }
    }

    private static bool TryRead(string pPath, out SaveEnvelope? pEnvelope, out string pProblem)
    {
        pEnvelope = null;
        pProblem = "";
        try
        {
            if (!File.Exists(pPath))
            {
                pProblem = "There is no save in this slot.";
                return false;
            }
            RejectLink(pPath);
            var info = new FileInfo(pPath);
            if (info.Length > MzSaveStore.MaxFileBytes)
            {
                pProblem = "The save file is too large.";
                return false;
            }
            var json = MzSaveStore.Unzip(File.ReadAllBytes(pPath));
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MzSaveStore.MaxSaveDepth });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var format) || format.GetString() != Format)
            {
                pProblem = "This is not a UniversalRPG save.";
                return false;
            }
            if (!root.TryGetProperty("envelope", out var version) || version.GetInt32() != EnvelopeVersion)
            {
                pProblem = "This save was written by an unsupported (newer?) version.";
                return false;
            }
            var engine = root.GetProperty("engine").GetString() ?? "";
            var schema = root.GetProperty("schema").GetInt32();
            var slot = root.GetProperty("slot").GetInt32();
            if (!IsPortable(engine) || schema < 1 || slot < 0 || slot > MaxSlots
                || root.GetProperty("payload").ValueKind != JsonValueKind.Object)
            {
                pProblem = "The save header is invalid.";
                return false;
            }
            pEnvelope = new SaveEnvelope(
                engine, schema, root.GetProperty("title").GetString() ?? "", slot,
                DateTime.Parse(root.GetProperty("savedUtc").GetString() ?? "", null,
                    System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime(),
                root.GetProperty("playSeconds").GetInt64(),
                root.GetProperty("payload").GetRawText());
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or KeyNotFoundException or FormatException
                or InvalidOperationException or ArgumentException)
        {
            pEnvelope = null;
            pProblem = "The save could not be read: " + exception.Message;
            return false;
        }
    }

    private static bool IsPortable(string pName)
        => !string.IsNullOrEmpty(pName) && pName.Length <= 32
            && pName.All(pChar => char.IsAsciiLetterOrDigit(pChar) || pChar is '-' or '_' or '.');

    private static void RejectLink(string pPath)
    {
        if ((File.Exists(pPath) || Directory.Exists(pPath))
            && File.GetAttributes(pPath).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("Links are not allowed in the save directory.");
        }
    }
}
