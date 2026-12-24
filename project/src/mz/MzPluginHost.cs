using UniversalRPG.Mz;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Jint;

namespace UniversalRPG.Web;

/// <summary>
/// And a game's own plugin JavaScript, run in a sandbox that has nothing.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this is the one place this repository executes a game's own
/// code.</strong> The user asked for it on 2026-10-07 and accepted the risk:
/// a game's menus, windows and messages are what its plugins make them, and
/// reading only the plugin <em>parameters</em> cannot reproduce that.
/// </para>
/// <para>
/// <strong>And it runs in a box with no doors.</strong> The interpreter is
/// Jint, a pure managed JavaScript engine with no native dependency, and the
/// script is given <em>no</em> host API: no file access, no network, no
/// process, no <c>require</c>, no clock it can wait on. It gets the engine's
/// own <c>js/rmmz_*.js</c>, the project's data files as globals, and the
/// plugins -- and nothing else. It is bounded by a timeout, a memory limit
/// and a statement budget, so a plugin that loops forever or allocates
/// without end is stopped rather than allowed to take the launcher with it.
/// </para>
/// <para>
/// <strong>And detection and parsing still execute nothing.</strong> A probe,
/// a detector or a parser never starts this host; it is started when a game
/// is run.
/// </para>
/// <para>
/// <strong>And a plugin that will not load is reported and does not stop the
/// rest.</strong> Measured on a real project (81 plugins, 72 active): the
/// whole engine loads, and 70 of 72 plugins execute in about two seconds,
/// the seventeen obfuscated VisuStella files included. The two that failed
/// were a plugin wanting <c>console</c> and a debugger plugin.
/// </para>
/// </remarks>
public sealed class MzPluginHost
{
    /// <summary>How long one plugin may take before it is stopped.</summary>
    public const int TimeoutSeconds = 30;

    /// <summary>How much memory the sandbox may hold.</summary>
    public const long MemoryLimitBytes = 768L * 1024 * 1024;

    /// <summary>How many statements the sandbox may run in one call.</summary>
    public const int StatementBudget = 50_000_000;

    /// <summary>Deepest JavaScript call nesting a game script may reach.</summary>
    public const int RecursionLimit = 500;

    private readonly Engine _engine;

    private MzPluginHost(
        string pGameDirectory,
        Engine pEngine,
        IReadOnlyList<string> pEngineFiles,
        IReadOnlyList<string> pLoaded,
        IReadOnlyList<(string Name, string Reason)> pFailed,
        string pProblem)
    {
        GameDirectory = pGameDirectory;
        _engine = pEngine;
        EngineFiles = pEngineFiles;
        LoadedPlugins = pLoaded;
        FailedPlugins = pFailed;
        Problem = pProblem;
    }

    /// <summary>Which project this host was built for.</summary>
    public string GameDirectory { get; }

    /// <summary>Which of the engine's own files are in the sandbox.</summary>
    public IReadOnlyList<string> EngineFiles { get; }

    /// <summary>And which plugins executed.</summary>
    public IReadOnlyList<string> LoadedPlugins { get; }

    /// <summary>And which did not, each with the reason it gave.</summary>
    public IReadOnlyList<(string Name, string Reason)> FailedPlugins { get; }

    /// <summary>
    /// Why there is no sandbox at all, and empty when there is one.
    /// </summary>
    public string Problem { get; }

    /// <summary>Whether a name exists inside the sandbox.</summary>
    /// <param name="pName">The global the engine or a plugin defines.</param>
    public bool IsDefined(string pName) =>
        _engine.Evaluate($"typeof {pName} !== 'undefined'").AsBoolean();

    /// <summary>
    /// And one expression, evaluated inside the sandbox.
    /// </summary>
    /// <param name="pJavaScript">What to ask.</param>
    /// <returns>What it answered, or null when it threw.</returns>
    public string? Evaluate(string pJavaScript)
    {
        try
        {
            return _engine.Evaluate(pJavaScript).ToString();
        }
        catch (Exception ausnahme)
        {
            return null;
        }
    }

    /// <summary>
    /// Runs one piece of script and returns what it answered, or the reason it threw.
    /// </summary>
    /// <param name="pJavaScript">The script.</param>
    /// <param name="pError">The exception text, or an empty string.</param>
    /// <returns>The completion value as text, or null when it threw.</returns>
    public string? Run(string pJavaScript, out string pError)
    {
        try
        {
            pError = "";
            return _engine.Evaluate(pJavaScript).ToString();
        }
        catch (Exception ausnahme)
        {
            pError = Kurz(ausnahme);
            return null;
        }
    }

    /// <summary>And one command the executed engine offers on its title.</summary>
    /// <param name="Name">What the player reads.</param>
    /// <param name="Symbol">And what the engine calls it.</param>
    /// <param name="Enabled">Whether it can be chosen.</param>
    public sealed record Command(string Name, string Symbol, bool Enabled);

    /// <summary>
    /// And what the executed engine says its title offers.
    /// </summary>
    /// <returns>
    /// The commands the <em>plugins</em> left on the title, or null when the
    /// question could not be asked.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <strong>And this is why the sandbox is worth its weight.</strong> A
    /// plugin's parameters give the <em>name</em> of a command it adds; only
    /// the plugin's own code gives the finished list -- what the engine put
    /// there, what the plugin put there, in what order, and which of them are
    /// switched off.
    /// </para>
    /// <para>
    /// <strong>And the window is a stand-in with the engine's own
    /// prototype.</strong> A real <c>Window_TitleCommand</c> needs a canvas
    /// and a scene behind it, which this runtime draws itself; what the
    /// question needs is the prototype chain, so that a plugin's replacement
    /// of <c>makeCommandList</c> is the one that runs. Measured: the first
    /// attempt called the engine's method on a plain object and failed with
    /// <em>Property 'makeCoreEngineCommandList' of object is not a
    /// function</em> -- which was the proof that a plugin had replaced it.
    /// </para>
    /// <para>
    /// <strong>And it is told the truth about saves.</strong> The engine asks
    /// <c>DataManager.isAnySavefileExists()</c> to decide whether "Continue"
    /// can be chosen, and reading a save file is exactly what this sandbox is
    /// not allowed to do. This runtime has no save files yet, so it answers
    /// that there are none -- rather than let the title offer something that
    /// is not there.
    /// </para>
    /// </remarks>
    public IReadOnlyList<Command>? TitleCommands()
    {
        if (Problem.Length > 0 || !IsDefined("Window_TitleCommand"))
        {
            return null;
        }

        var antwort = Evaluate(Titelbefehle);
        if (antwort == null || !antwort.StartsWith('['))
        {
            return null;
        }

        try
        {
            using var dokument = JsonDocument.Parse(antwort);
            var befehle = new List<Command>();
            foreach (var eintrag in dokument.RootElement.EnumerateArray())
            {
                befehle.Add(new Command(
                    eintrag.GetProperty("name").GetString() ?? "",
                    eintrag.GetProperty("symbol").GetString() ?? "",
                    eintrag.GetProperty("enabled").GetBoolean()));
            }
            return befehle;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>And the question itself, asked inside the sandbox.</summary>
    private const string Titelbefehle = """
(function () {
    if (typeof Window_TitleCommand === 'undefined') { return ''; }
    if (typeof StorageManager !== 'undefined') {
        StorageManager.isAnySavefileExists = function () { return false; };
        StorageManager.exists = function () { return false; };
    }
    var fenster = Object.create(Window_TitleCommand.prototype);
    fenster._list = [];
    fenster.addCommand = function (name, symbol, enabled) {
        this._list.push({ name: String(name), symbol: String(symbol),
            enabled: enabled !== false });
    };
    fenster.isContinueEnabled = function () {
        try {
            return Window_TitleCommand.prototype.isContinueEnabled.call(this);
        } catch (e) { return false; }
    };
    fenster.maxItems = function () { return this._list.length; };
    try {
        Window_TitleCommand.prototype.makeCommandList.call(fenster);
    } catch (e) {
        return 'ERROR ' + e.message;
    }
    return JSON.stringify(fenster._list);
})()
""";

    /// <summary>
    /// And the names of the plugins the project switched on.
    /// </summary>
    /// <param name="pGameDirectory">Where the project is.</param>
    /// <returns>
    /// The names, in the order the editor lists them, or an empty list when
    /// the project has no <c>js/plugins.js</c>.
    /// </returns>
    public static IReadOnlyList<string> ActivePluginNames(string pGameDirectory)
    {
        var pfad = Path.Combine(ResolveRoot(pGameDirectory), "js", "plugins.js");
        if (!File.Exists(pfad))
        {
            return Array.Empty<string>();
        }

        try
        {
            return PluginNames(File.ReadAllText(pfad));
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>And the switched-on names out of a <c>plugins.js</c> text.</summary>
    public static IReadOnlyList<string> PluginNames(string pPluginsJs)
    {
        var namen = new List<string>();
        var anfang = pPluginsJs.IndexOf('[');
        var ende = pPluginsJs.LastIndexOf(']');
        if (anfang < 0 || ende <= anfang)
        {
            return namen;
        }

        MzDataFile liste;
        try
        {
            liste = MzDataFile.ReadText(
                "js/plugins.js", pPluginsJs.Substring(anfang, ende - anfang + 1));
        }
        catch (MzDataException)
        {
            return namen;
        }

        foreach (var eintrag in liste.Root.Items)
        {
            var status = eintrag.Member("status");
            var name = eintrag.Member("name")?.StringOr("") ?? "";
            if (name.Length > 0 && status != null
                && status.Kind == MzKind.Bool && status.Boolean)
            {
                namen.Add(name);
            }
        }

        return namen;
    }

    /// <summary>
    /// And a project's engine, data and plugins, in a sandbox.
    /// </summary>
    /// <param name="pGameDirectory">Where the project is.</param>
    /// <returns>
    /// The host, and one that carries a <see cref="Problem"/> when the
    /// engine's own files are not there.
    /// </returns>
    public static MzPluginHost Start(string pGameDirectory)
    {
        var engine = new Engine(o => o
            .TimeoutInterval(TimeSpan.FromSeconds(TimeoutSeconds))
            .LimitMemory(MemoryLimitBytes)
            .MaxStatements(StatementBudget)
            // Without a depth limit a plugin that recurses without end overflows the
            // native stack and takes the whole app down (reproduced on 2026-12-24).
            .LimitRecursion(RecursionLimit));

        engine.Execute(Sandkasten);

        var jsOrdner = Path.Combine(ResolveRoot(pGameDirectory), "js");
        var geladen = new List<string>();
        var problem = "";
        foreach (var name in EngineFileNamesFor(jsOrdner))
        {
            var pfad = Path.Combine(jsOrdner, name);
            if (!File.Exists(pfad))
            {
                continue;
            }
            try
            {
                engine.Execute(File.ReadAllText(pfad));
                geladen.Add(name);
            }
            catch (Exception ausnahme)
            {
                problem = $"{name} could not be executed: {Kurz(ausnahme)}";
                break;
            }
        }

        if (problem.Length == 0 && geladen.Count == 0)
        {
            problem = "The project has none of the engine's own js/rmmz_*.js "
                + "or js/rpg_*.js files, and a plugin patches an engine that is not there.";
        }

        var ok = new List<string>();
        var fehler = new List<(string Name, string Reason)>();
        if (problem.Length == 0)
        {
            LadeDaten(engine, pGameDirectory);
            LadePlugins(engine, pGameDirectory, ok, fehler);
            try
            {
                // The round loop of the script battle, defined after the plugins so it sees their patches.
                engine.Execute(MzScriptBattle.Script);
            }
            catch (Exception ausnahme)
            {
                problem = "the battle bridge could not be defined: " + Kurz(ausnahme);
            }
        }

        return new MzPluginHost(
            pGameDirectory, engine, geladen, ok, fehler, problem);
    }

    /// <summary>
    /// And the engine's own files, in the order the engine loads them.
    /// </summary>
    /// <remarks>
    /// <strong>And the order is load-bearing:</strong>
    /// <c>rmmz_core.js</c> defines <c>Bitmap</c>, and
    /// <c>rmmz_managers.js</c> builds on it; a reader that loaded them the
    /// other way round failed with <em>Property 'initialize' of object is
    /// not a function</em>, which names nothing useful.
    /// </remarks>
    private static readonly string[] EngineFileNames =
    {
        "rmmz_core.js",
        "rmmz_managers.js",
        "rmmz_objects.js",
        "rmmz_sprites.js",
        "rmmz_scenes.js",
        "rmmz_windows.js",
    };

    /// <summary>
    /// MV keeps its whole web project in <c>www/</c> when it was deployed from
    /// the editor, MZ keeps it beside the executable. Returns the folder that
    /// holds <c>js/</c> and <c>data/</c>.
    /// </summary>
    public static string ResolveRoot(string pGameDirectory)
    {
        if (Directory.Exists(Path.Combine(pGameDirectory, "js")))
        {
            return pGameDirectory;
        }

        var www = Path.Combine(pGameDirectory, "www");
        return Directory.Exists(Path.Combine(www, "js")) ? www : pGameDirectory;
    }

    /// <summary>MV's engine files, in load order (the same order as MZ's).</summary>
    private static readonly string[] MvEngineFileNames =
    {
        "rpg_core.js",
        "rpg_managers.js",
        "rpg_objects.js",
        "rpg_scenes.js",
        "rpg_sprites.js",
        "rpg_windows.js",
    };

    /// <summary>
    /// The engine files of whichever generation the project is: MZ when
    /// <c>rmmz_core.js</c> exists, MV when <c>rpg_core.js</c> does.
    /// </summary>
    private static string[] EngineFileNamesFor(string pJsFolder) =>
        !File.Exists(Path.Combine(pJsFolder, "rmmz_core.js"))
            && File.Exists(Path.Combine(pJsFolder, "rpg_core.js"))
            ? MvEngineFileNames
            : EngineFileNames;

    private static void LadeDaten(Engine pEngine, string pGameDirectory)
    {
        pGameDirectory = ResolveRoot(pGameDirectory);
        var paare = new (string Global, string Datei)[]
        {
            ("$dataSystem", "System.json"),
            ("$dataMapInfos", "MapInfos.json"),
            ("$dataTilesets", "Tilesets.json"),
            ("$dataActors", "Actors.json"),
            ("$dataClasses", "Classes.json"),
            ("$dataSkills", "Skills.json"),
            ("$dataItems", "Items.json"),
            ("$dataWeapons", "Weapons.json"),
            ("$dataArmors", "Armors.json"),
            ("$dataEnemies", "Enemies.json"),
            ("$dataTroops", "Troops.json"),
            ("$dataStates", "States.json"),
            ("$dataCommonEvents", "CommonEvents.json"),
        };

        foreach (var (global, datei) in paare)
        {
            var pfad = Path.Combine(pGameDirectory, "data", datei);
            if (!File.Exists(pfad))
            {
                continue;
            }
            try
            {
                pEngine.Execute($"var {global} = {File.ReadAllText(pfad)};");
            }
            catch (Exception)
            {
                // **And a data file that will not parse is left out**, and
                // said so by the plugin that then cannot read it -- which is
                // a better report than a silent nothing.
            }
        }
    }

    private static void LadePlugins(
        Engine pEngine, string pGameDirectory,
        List<string> pOk, List<(string, string)> pFehler)
    {
        pGameDirectory = ResolveRoot(pGameDirectory);
        var pluginsPfad = Path.Combine(pGameDirectory, "js", "plugins.js");
        if (!File.Exists(pluginsPfad))
        {
            return;
        }

        var text = File.ReadAllText(pluginsPfad);
        try
        {
            pEngine.Execute(text);
        }
        catch (Exception ausnahme)
        {
            pFehler.Add(("js/plugins.js", Kurz(ausnahme)));
            return;
        }

        foreach (var name in PluginNames(text))
        {
            var pfad = Path.Combine(pGameDirectory, "js", "plugins", name + ".js");
            if (!File.Exists(pfad))
            {
                pFehler.Add((name, "The plugin's own file is missing."));
                continue;
            }
            try
            {
                RegisterParameters(pEngine, name);
                pEngine.Execute(File.ReadAllText(pfad));
                pOk.Add(name);
            }
            catch (Exception ausnahme)
            {
                pFehler.Add((name, Kurz(ausnahme)));
            }
        }
    }

    /// <summary>
    /// The engine's own <c>PluginManager.setup</c> hands each plugin its
    /// parameters before its script runs, and plugins read them at load time
    /// (<c>PluginManager.parameters(name)</c>). The sandbox does not use
    /// <c>setup</c>, because that loads scripts through the DOM, so the
    /// parameters are registered here, one plugin at a time. Without this a
    /// plugin read <c>undefined</c> for every parameter and failed.
    /// </summary>
    private static void RegisterParameters(Engine pEngine, string pName)
    {
        pEngine.SetValue("__urpgPluginName", pName);
        try
        {
            pEngine.Execute(
                "(function(n){ if (typeof PluginManager === 'undefined' "
                + "|| typeof PluginManager.setParameters !== 'function' "
                + "|| typeof $plugins === 'undefined') { return; } "
                + "for (var i = 0; i < $plugins.length; i++) { "
                + "if ($plugins[i] && $plugins[i].name === n) { "
                + "PluginManager.setParameters(n, $plugins[i].parameters || {}); "
                + "return; } } })(__urpgPluginName);");
        }
        catch (Exception)
        {
            // The plugin then runs without parameters and reports why it fails.
        }
    }

    private static string Kurz(Exception pAusnahme)
    {
        var text = pAusnahme.Message.Replace("\r", " ").Replace("\n", " ");
        return text.Length > 200 ? text[..200] : text;
    }

    /// <summary>
    /// And the little the engine is given to stand on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And every line here exists because a run said it was
    /// missing.</strong> Measured, in order: <c>rmmz_core.js</c> failed with
    /// <em>PIXI is not defined</em>, so the rendering library the engine's
    /// <c>Bitmap</c> extends is a stand-in; then the browser it asks about
    /// became a stand-in too.
    /// </para>
    /// <para>
    /// <strong>And none of it does anything.</strong> The rendering stub
    /// hands out a function for whatever it is asked for, so
    /// <c>X.prototype</c> exists; the browser answers and forgets. There is
    /// no canvas, no image, no sound and no request that leaves the process --
    /// which is the point of running a game's code in here rather than in a
    /// browser with a file system behind it.
    /// </para>
    /// </remarks>
    public const string Sandkasten = """
var PIXI = new Proxy(function () {}, {
    get: function (t, k) {
        if (k === 'prototype') { return t.prototype; }
        if (!(k in t)) { t[k] = new Proxy(function () {}, { get: function (s, p) {
            if (p === 'prototype') { return s.prototype; }
            if (!(p in s)) { s[p] = function () {}; }
            return s[p];
        } }); }
        return t[k];
    }
});
var console = { log: function () {}, warn: function () {}, error: function () {},
    info: function () {}, debug: function () {} };
var document = {
    createElement: function () { return { style: {}, getContext: function () { return null; },
        addEventListener: function () {}, removeEventListener: function () {} }; },
    addEventListener: function () {}, removeEventListener: function () {},
    body: { appendChild: function () {} },
    documentElement: { style: {} }
};
var window = { addEventListener: function () {}, removeEventListener: function () {},
    document: document, navigator: { userAgent: 'UniversalRPG' }, location: { href: '', search: '' } };
var navigator = { userAgent: 'UniversalRPG', platform: 'UniversalRPG' };
var location = { href: '', search: '', protocol: 'file:' };
var performance = { now: function () { return Date.now(); } };
var requestAnimationFrame = function () { return 0; };
var Image = function () { this.width = 0; this.height = 0;
    this.addEventListener = function () {}; this.removeEventListener = function () {}; };
var XMLHttpRequest = function () {
    this.open = function () {}; this.send = function () {}; this.abort = function () {};
    this.overrideMimeType = function () {}; this.setRequestHeader = function () {};
    this.addEventListener = function () {}; this.removeEventListener = function () {};
};
var URL = { createObjectURL: function () { return ''; }, revokeObjectURL: function () {} };
var Blob = function () {};
var Audio = function () { this.play = function () {}; this.stop = function () {}; };
var HTMLCanvasElement = function () {};
var ImageData = function () {};
""";
}
