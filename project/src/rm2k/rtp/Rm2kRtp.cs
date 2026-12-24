using System;
using System.Collections.Generic;
using System.IO;

namespace UniversalRPG.Rtp;

/// <summary>
/// Where an RM2000/2003 game's missing files come from: the RTP the user installed or let the
/// launcher fetch. A game's own folder always wins; the RTP only fills what the game leaves out.
/// </summary>
public static class Rm2kRtp
{
    /// <summary>"rm2k" or "rm2k3", set by the running RM2000/2003 runtime.</summary>
    public static string CurrentGeneration { get; set; } = "";

    /// <summary>The folder of the installed RTP for a generation, or null.</summary>
    public static string? Root(string pGeneration)
    {
        if (string.IsNullOrEmpty(pGeneration)) return null;
        try
        {
            foreach (var ort in RtpAblage.Orte(pGeneration))
            {
                var path = ort.StartsWith("user://", StringComparison.Ordinal)
                    ? Godot.ProjectSettings.GlobalizePath(ort) : ort;
                if (Directory.Exists(path)) return RtpImport.FindRoot(path, pGeneration) ?? path;
            }
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>The game folder first, then the RTP folder when one is installed.</summary>
    public static IEnumerable<string> Roots(string pGameRoot)
    {
        yield return pGameRoot;
        var rtp = Root(CurrentGeneration);
        if (rtp != null && !string.Equals(rtp, pGameRoot, StringComparison.Ordinal)) yield return rtp;
    }
}
