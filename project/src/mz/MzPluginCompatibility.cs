using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace UniversalRPG.Web;

/// <summary>What became of one plugin of an MV/MZ project.</summary>
public enum PluginStatus
{
    /// <summary>The plugin's code ran inside the sandbox.</summary>
    Executed,

    /// <summary>The project switched it off in the plugin manager.</summary>
    Disabled,

    /// <summary>plugins.js lists it, but its .js file is not in the project.</summary>
    FileMissing,

    /// <summary>It needs something the sandbox never offers (Node.js, NW.js, files, network).</summary>
    NeedsHostApi,

    /// <summary>It needs a browser or engine feature this runtime does not emulate.</summary>
    NeedsUnsupportedFeature,

    /// <summary>It was stopped by the time, memory, statement or recursion limit.</summary>
    StoppedByLimit,

    /// <summary>It threw an error that fits none of the other classes.</summary>
    Failed,
}

/// <summary>One plugin, its status, and what a player or author can do.</summary>
public sealed record PluginCompatibilityEntry(
    string Name, PluginStatus Status, string Reason, string Advice);

/// <summary>
/// Turns the plugin host's raw results into a player-readable compatibility
/// report, so that a plugin that will not run is named and explained and never
/// silently missing. The report carries no game content, only plugin names and
/// short engine messages, so it can be shared safely.
/// </summary>
public static class MzPluginCompatibility
{
    /// <summary>Classify one failure message from the sandbox.</summary>
    public static PluginStatus Classify(string pReason)
    {
        var r = pReason ?? "";
        if (r.Contains("missing", StringComparison.OrdinalIgnoreCase)
            && r.Contains("file", StringComparison.OrdinalIgnoreCase))
        {
            return PluginStatus.FileMissing;
        }

        if (r.Contains("timeout", StringComparison.OrdinalIgnoreCase)
            || r.Contains("recursion", StringComparison.OrdinalIgnoreCase)
            || r.Contains("statement", StringComparison.OrdinalIgnoreCase)
            || r.Contains("memory", StringComparison.OrdinalIgnoreCase)
            || r.Contains("time limit", StringComparison.OrdinalIgnoreCase))
        {
            return PluginStatus.StoppedByLimit;
        }

        foreach (var name in HostApiNames)
        {
            if (r.Contains(name + " is not defined", StringComparison.Ordinal)
                || r.Contains("'" + name + "'", StringComparison.Ordinal)
                    && r.Contains("not defined", StringComparison.Ordinal))
            {
                return PluginStatus.NeedsHostApi;
            }
        }

        if (r.Contains("is not defined", StringComparison.Ordinal)
            || r.Contains("is not a function", StringComparison.Ordinal)
            || r.Contains("Cannot read propert", StringComparison.Ordinal)
            || r.Contains("of undefined", StringComparison.Ordinal))
        {
            return PluginStatus.NeedsUnsupportedFeature;
        }

        return PluginStatus.Failed;
    }

    private static readonly string[] HostApiNames =
    {
        "require", "process", "nw", "Buffer", "fs", "path", "child_process",
        "fetch", "WebSocket", "Greenworks", "chrome",
    };

    /// <summary>The advice for one status.</summary>
    public static string AdviceFor(PluginStatus pStatus) => pStatus switch
    {
        PluginStatus.Executed => "",
        PluginStatus.Disabled => "Switched off in the project; nothing to do.",
        PluginStatus.FileMissing =>
            "Copy the plugin's .js file into js/plugins/ or switch it off in the plugin manager.",
        PluginStatus.NeedsHostApi =>
            "The plugin wants Node.js, NW.js or file/network access. These are never "
            + "offered to imported games; the game runs without it.",
        PluginStatus.NeedsUnsupportedFeature =>
            "The plugin needs a browser or engine feature this player does not emulate yet. "
            + "The game runs without it; parts it controls may look or behave differently.",
        PluginStatus.StoppedByLimit =>
            "The plugin ran into a safety limit (time, memory or recursion) and was stopped.",
        _ => "The plugin raised an error while loading; the game runs without it.",
    };

    /// <summary>
    /// Build the report for a project: every plugin listed in plugins.js,
    /// enabled or not, in the editor's order.
    /// </summary>
    public static IReadOnlyList<PluginCompatibilityEntry> Build(MzPluginHost pHost)
    {
        var entries = new List<PluginCompatibilityEntry>();
        var root = MzPluginHost.ResolveRoot(pHost.GameDirectory);
        var pluginsPath = Path.Combine(root, "js", "plugins.js");
        var enabled = new HashSet<string>(
            MzPluginHost.ActivePluginNames(pHost.GameDirectory), StringComparer.Ordinal);
        var failed = pHost.FailedPlugins.ToDictionary(f => f.Name, f => f.Reason, StringComparer.Ordinal);
        var loaded = new HashSet<string>(pHost.LoadedPlugins, StringComparer.Ordinal);

        foreach (var name in AllPluginNames(pluginsPath))
        {
            if (loaded.Contains(name))
            {
                entries.Add(new(name, PluginStatus.Executed, "", ""));
            }
            else if (failed.TryGetValue(name, out var reason))
            {
                var status = Classify(reason);
                entries.Add(new(name, status, reason, AdviceFor(status)));
            }
            else if (!enabled.Contains(name))
            {
                entries.Add(new(name, PluginStatus.Disabled, "", AdviceFor(PluginStatus.Disabled)));
            }
            else
            {
                entries.Add(new(name, PluginStatus.Failed, "The plugin was not run.",
                    AdviceFor(PluginStatus.Failed)));
            }
        }

        if (failed.TryGetValue("js/plugins.js", out var listReason))
        {
            entries.Add(new("js/plugins.js", PluginStatus.Failed, listReason,
                "The plugin list itself could not be read, so no plugin ran."));
        }

        return entries;
    }

    /// <summary>All plugin names in plugins.js, enabled or not.</summary>
    public static IReadOnlyList<string> AllPluginNames(string pPluginsJsPath)
    {
        var names = new List<string>();
        if (!File.Exists(pPluginsJsPath))
        {
            return names;
        }

        string text;
        try
        {
            text = File.ReadAllText(pPluginsJsPath);
        }
        catch (IOException)
        {
            return names;
        }

        var start = text.IndexOf('[');
        var end = text.LastIndexOf(']');
        if (start < 0 || end <= start)
        {
            return names;
        }

        try
        {
            var list = MzDataFile.ReadText("js/plugins.js", text.Substring(start, end - start + 1));
            foreach (var item in list.Root.Items)
            {
                var name = item.Member("name")?.StringOr("") ?? "";
                if (name.Length > 0)
                {
                    names.Add(name);
                }
            }
        }
        catch (MzDataException)
        {
        }

        return names;
    }

    /// <summary>A plain-text report a player can copy into a bug report.</summary>
    public static string RenderText(IReadOnlyList<PluginCompatibilityEntry> pEntries)
    {
        var sb = new StringBuilder();
        var ok = pEntries.Count(e => e.Status == PluginStatus.Executed);
        var off = pEntries.Count(e => e.Status == PluginStatus.Disabled);
        sb.AppendLine($"Plugins: {pEntries.Count} listed, {ok} ran, {off} switched off, "
            + $"{pEntries.Count - ok - off} did not run.");
        foreach (var e in pEntries.Where(e => e.Status is not (PluginStatus.Executed or PluginStatus.Disabled)))
        {
            sb.AppendLine($"- {e.Name}: {e.Status}. {e.Reason}");
            if (e.Advice.Length > 0)
            {
                sb.AppendLine($"  {e.Advice}");
            }
        }

        return sb.ToString();
    }
}
