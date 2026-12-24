using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniversalRPG.Core;
using UniversalRPG.Plugins;

namespace UniversalRPG.App.Library;

/// <summary>One line in the saves list of a game.</summary>
public sealed record SaveRow(string Label, DateTime SavedUtc, long PlaySeconds, bool Native);

/// <summary>Which save engine id and per-game directory a detected game uses (see docs/SAVE_FORMAT.md).</summary>
public static class GameSavesView
{
    /// <summary>Engine id used for <see cref="GameSaveStore"/>, or null when saving is not available for the engine.</summary>
    public static string? SaveEngineId(string pPluginId) => pPluginId switch
    {
        EnginePluginIds.RpgMaker2000 or EnginePluginIds.RpgMaker2003 or EnginePluginIds.RpgMaker2000_2003 => "rm2k",
        EnginePluginIds.RpgMakerMv or EnginePluginIds.RpgMakerMz => "mz",
        EnginePluginIds.RpgMakerXp => "rgss-xp",
        EnginePluginIds.RpgMakerVx => "rgss-vx",
        EnginePluginIds.RpgMakerVxAce => "rgss-vxace",
        _ => null,
    };

    /// <summary>MV and MZ keep the engine's own files, which cannot be exported as urpg backups.</summary>
    public static bool UsesNativeFiles(string pEngineId) => pEngineId == "mz";

    public static IReadOnlyList<SaveRow> Describe(string pSaveRoot, string pEngineId, string pGameId)
    {
        var rows = new List<SaveRow>();
        foreach (var slot in GameSaveStore.List(pSaveRoot, pGameId))
        {
            rows.Add(new SaveRow($"{slot.Slot}|{slot.Title}", slot.SavedUtc, slot.PlaySeconds, false));
        }
        if (UsesNativeFiles(pEngineId))
        {
            var directory = Path.Combine(pSaveRoot, pGameId);
            if (Directory.Exists(directory))
            {
                foreach (var path in Directory.GetFiles(directory)
                    .Where(p => p.EndsWith(".rmmzsave", StringComparison.Ordinal) || p.EndsWith(".rpgsave", StringComparison.Ordinal))
                    .OrderBy(p => p, StringComparer.Ordinal))
                {
                    var info = new FileInfo(path);
                    if (info.LinkTarget != null) continue; // never follow links out of the save directory
                    rows.Add(new SaveRow(info.Name, info.LastWriteTimeUtc, 0, true));
                }
            }
        }
        return rows;
    }
}
