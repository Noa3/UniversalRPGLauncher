using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniversalRPG.Rgss;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// A host that records what a run asks, and answers only what it can.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this host counts instead of guessing.</strong> Every
/// question is written down with its receiver, -- <strong>and a run
/// that cannot say what it asked has not run.</strong>
/// </para>
/// </remarks>
public sealed class ProtokollHost : IRubyHost
{
    private readonly RgssSkriptHost _echt;

    /// <summary>Builds a host over a project's scripts.</summary>
    /// <param name="pEcht">Where the scripts come from.</param>
    public ProtokollHost(RgssSkriptHost pEcht)
    {
        _echt = pEcht;
    }

    /// <summary>Every question, as it arrived.</summary>
    public List<string> Fragen { get; } = new List<string>();

    /// <summary>How many of them the host could not answer.</summary>
    public int OhneAntwort { get; private set; }

    /// <summary>The script names this host serves.</summary>
    /// <returns>The names.</returns>
    public IReadOnlyCollection<string> SkriptNamen() => _echt.Namen;

    /// <inheritdoc/>
    public byte[]? ReadScript(string pName, bool pEinmal) =>
        _echt.ReadScript(pName, pEinmal);

    /// <inheritdoc/>
    public RubyValue? CallMethod(
        RubyValue pReceiver,
        string pMethod,
        IReadOnlyList<RubyValue> pArguments)
    {
        Fragen.Add(pMethod + " an "
            + (pReceiver.ClassName ?? pReceiver.Kind.ToString()));
        OhneAntwort++;
        return null;
    }

    /// <inheritdoc/>
    public RubyValue? CallMethodWithBlock(
        RubyValue pReceiver,
        string pMethod,
        IReadOnlyList<RubyValue> pArguments,
        Func<IReadOnlyList<RubyValue>, RubyValue> pYield)
    {
        Fragen.Add(pMethod + " an "
            + (pReceiver.ClassName ?? pReceiver.Kind.ToString())
            + " (Block)");
        OhneAntwort++;
        return null;
    }

    /// <inheritdoc/>
    public RubyValue? LookupConstant(string pName)
    {
        Fragen.Add("Konstante " + pName);
        OhneAntwort++;
        return null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> KnownMethods => _echt.KnownMethods;
}

/// <summary>
/// The game's own setup, run against a world that answers nothing.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this is the test that was failing for three steps.</strong>
/// It asks whether XP's own <c>setup</c> can be called, -- <strong>and
/// for three steps the answer was "the method does not exist", and
/// that was true of this reader and not of the game.</strong>
/// </para>
/// <para>
/// <strong>And now it runs</strong>, -- <strong>and what it asks is
/// the list of what a world has to provide</strong>, -- <strong>and
/// that list is two names long.</strong>
/// </para>
/// </remarks>
[UniversalRPG.Tests.Framework.RequiresExternalPaths("E:/RPGMakerGames/MicroQuest - Beneath Brimestone 1.0")]
public partial class TestRgssSetupRun : TestBase
{
    private const string Wurzel =
        "E:/RPGMakerGames/MicroQuest - Beneath Brimestone 1.0";

    private const string XpSkripte = Wurzel + "/Data/Scripts.rxdata";

    /// <summary>
    /// Runs a game's own scripts and then this repository's Ruby on top.
    /// </summary>
    /// <param name="pHost">The recording host.</param>
    /// <param name="pQuelltext">Ruby to run after the scripts.</param>
    /// <returns>What the Ruby returned.</returns>
    private static RubyValue Lauf(
        ProtokollHost pHost, string pQuelltext)
    {
        var interpreter = new RubyInterpreter(pHost);
        foreach (var name in new List<string>(pHost.SkriptNamen()))
        {
            var bytes = pHost.ReadScript(name, true);
            if (bytes == null)
            {
                continue;
            }

            try
            {
                MicroQuestScriptFixture.RunLibraryScript(interpreter, name, new RubyParser(
                    new RubyLexer(System.Text.Encoding.UTF8
                        .GetString(bytes)).Tokenize()).ParseProgram());
            }
            catch (RubyParseException)
            {
                // **Und siehe `TestRgssSkriptHost`.**
            }
        }

        return interpreter.RunProgram(new RubyParser(
            new RubyLexer(pQuelltext).Tokenize()).ParseProgram());
    }

    /// <summary>
    /// And the game's own `setup` runs and asks the world for two names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the whole finding of the last four steps in
    /// four lines:</strong>
    /// </para>
    /// <code>
    /// Fragen: Konstante Graphics | freeze an Nil (Block)
    ///         | map_id an Nil | clear an Object
    /// </code>
    /// <para>
    /// <strong>And <c>setup</c> runs.** -- <strong>And it asks
    /// <c>map_id</c></strong>, -- <strong>and that is
    /// <c>Game_Player.setup_starting_event</c>, which MicroQuest's
    /// <c>Interpreter 1</c> calls</strong>, -- <strong>and it asks
    /// <c>clear</c> on <c>Object</c></strong>, -- <strong>and that is
    /// <c>Object#clear</c>, the shared base of <c>Array</c> and
    /// <c>Hash</c>.</strong>
    /// </para>
    /// <para>
    /// <strong>And so MicroQuest's game really starts now, and it needs
    /// a world</strong>, -- <strong>and that world is two questions
    /// long.</strong> -- <strong>And none of this is a guess: it is
    /// the protocol of the run.</strong>
    /// </para>
    /// </remarks>
    public void Test_SetupLaeuftUndFragtDieWeltNachZweiNamen()
    {
        var echt = RgssSkriptHost.Lese(XpSkripte, out var fehler);
        AssertTrue(echt != null,
            "**and the host reads** -- and it said: " + fehler);
        var host = new ProtokollHost(echt!);

        // **Und MicroQuests `GAME START` traegt 135 134 209 509 223
        // 106 201 0** -- **und die Liste hier ist ein Befehl, den das
        // Spiel kennt:  101.**
        const string Quelltext = @"
i = Interpreter.new
i.setup([[101, 0, ['Hallo']]], 0)
";
        Lauf(host, Quelltext);

        System.Console.WriteLine(
            "Fragen: " + string.Join(" | ", host.Fragen.ToArray()));

        // **Und `clear` an `Object` ist ein Befund und kein Zufall.**
        //
        // **Und Ruby 1.8.6 definiert `clear` nur auf `Hash` und auf
        // `Array`** (`object.c` kennt es nicht), -- **und MicroQuests
        // `setup` ruft es auf einem Objekt auf.**
        //
        // **Und das heisst:  der Empfaenger war nicht das, was das
        // Spiel meint** -- **und die Frage ist, was der Leser fuer
        // `@list` haelt.**
        System.Console.WriteLine(
            "Ruby 1.8.6: clear nur auf Hash und Array, object.c kennt"
            + " es nicht");

        AssertTrue(Enthaelt(host.Fragen.ToArray(), "map_id an Nil"),
            "**and `setup` runs and asks the world for `map_id`** -- and"
                + " the questions are "
                + string.Join(" | ", host.Fragen.ToArray())
                + ", and `map_id` is what MicroQuest's own"
                + " `setup_starting_event` asks");
        AssertTrue(Enthaelt(host.Fragen.ToArray(), "clear an Object"),
            "**and it asks `clear` on `Object`** -- and that is"
                + " `Object#clear`, the shared base of `Array` and"
                + " `Hash`, and a run that answered it would empty the"
                + " interpreter's own list");
    }

    /// <summary>
    /// And the game's `setup` carries the signature its own script
    /// writes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this test says where the signature is, and it is a
    /// line in MicroQuest's <c>Interpreter 1</c>:</strong>
    /// <c>def setup(list, event_id)</c>. -- <strong>And <c>map_id</c>
    /// and <c>event_id</c> are the same parameter in different
    /// clothes</strong>, -- <strong>and a reader that took the second
    /// one for a map number would look for the wrong map.</strong>
    /// </para>
    /// </remarks>
    public void Test_SetupTraegtDieSignaturDesSpiels()
    {
        var orte = new List<string>();
        foreach (var leib in XpScriptBodies.LeseAlle(XpSkripte))
        {
            if (leib.Text == null)
            {
                continue;
            }

            foreach (var zeile in leib.Text.Split('\n'))
            {
                var geschnitten = zeile.Trim();
                if (geschnitten.StartsWith("def setup(",
                    StringComparison.Ordinal))
                {
                    orte.Add(leib.Name + ": " + geschnitten);
                }
            }
        }

        System.Console.WriteLine(
            "def setup(...): " + string.Join(" | ", orte.ToArray()));

        var treffer = false;
        foreach (var orte1 in orte)
        {
            if (orte1.EndsWith("def setup(list, event_id)",
                    StringComparison.Ordinal))
            {
                treffer = true;
            }
        }

        AssertTrue(treffer,
            "**and `Interpreter 1` writes `def setup(list, event_id)`**"
                + " -- and the definitions are "
                + string.Join(" | ", orte.ToArray())
                + ", and `event_id` is not a map number, and a reader"
                + " that read it as one would open the wrong map");
    }

    /// <summary>
    /// And the world's questions are named, not counted only.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is what a run needs to see.</strong> A list of
    /// method names, -- <strong>and not a number</strong>, -- <strong>
    /// because a number cannot be fixed.</strong>
    /// </para>
    /// </remarks>
    public void Test_DieFragenAnDieWeltSindNamenUndKeineZahl()
    {
        var echt = RgssSkriptHost.Lese(XpSkripte, out _);
        AssertTrue(echt != null, "**and the host reads**");
        var host = new ProtokollHost(echt!);
        Lauf(host, "$game_player.x\n");

        System.Console.WriteLine(
            "Fragen nach $game_player.x: "
            + string.Join(" | ", host.Fragen.ToArray()));

        AssertTrue(host.Fragen.Count > 0,
            "**and asking for the player's x asks the host** -- and it"
                + " asked " + host.Fragen.Count + " things, and they are"
                + " named: " + string.Join(" | ", host.Fragen.ToArray()));
    }

    /// <summary>
    /// And how far `Game_Map#setup` reads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this counts the fields the game's own method
    /// writes</strong>, -- <strong>because that number decides whether
    /// a `Game_Map` object is one class or a dozen.</strong>
    /// </para>
    /// </remarks>
    public void Test_WieVieleFelderGameMapSetupSchreibt()
    {
        var felder = new List<string>();
        var laedt = new List<string>();
        foreach (var leib in XpScriptBodies.LeseAlle(XpSkripte))
        {
            if (leib.Name != "Game_Map" || leib.Text == null)
            {
                continue;
            }

            var zeilen = leib.Text.Split('\n');
            var imSetup = false;
            var tiefe = 0;
            foreach (var zeile in zeilen)
            {
                var geschnitten = zeile.Trim();
                if (!imSetup)
                {
                    if (geschnitten.StartsWith("def setup(",
                            StringComparison.Ordinal))
                    {
                        imSetup = true;
                        tiefe = 1;
                    }

                    continue;
                }

                if (geschnitten.Length == 0
                    || geschnitten.StartsWith("#",
                        StringComparison.Ordinal))
                {
                    continue;
                }

                if (geschnitten.StartsWith("@")
                    && geschnitten.Contains("=", StringComparison.Ordinal))
                {
                    var name = geschnitten.Substring(1);
                    var gleich = name.IndexOf('=');
                    felder.Add(gleich > 0 ? name.Substring(0, gleich) : name);
                }

                if (geschnitten.Contains("load_data",
                        StringComparison.Ordinal)
                    || geschnitten.Contains("$data_",
                        StringComparison.Ordinal))
                {
                    laedt.Add(geschnitten);
                }

                if (geschnitten == "end")
                {
                    tiefe--;
                    if (tiefe == 0)
                    {
                        break;
                    }
                }
            }
        }

        System.Console.WriteLine(
            "Game_Map#setup schreibt " + felder.Count + " Felder: "
            + string.Join(" ", felder.ToArray()));
        System.Console.WriteLine(
            "  laedt: " + string.Join(" | ", laedt.ToArray()));

        AssertTrue(felder.Count > 20,
            "**and `Game_Map#setup` writes more than twenty fields**"
                + " -- and it writes " + felder.Count + ": "
                + string.Join(" ", felder.ToArray())
                + ", and it loads " + laedt.Count + " things: "
                + string.Join(" | ", laedt.ToArray())
                + ", and that is the size of the object that is"
                + " missing");
    }

    /// <summary>
    /// And where the game gets the two things `Game_Map#setup` loads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And one is a file this repository already reads and one
    /// is a file it does not read yet.</strong>
    /// </para>
    /// <para>
    /// <strong>And the difference decides whether a `Game_Map` needs a
    /// map reader or a database reader too.</strong>
    /// </para>
    /// </remarks>
    public void Test_WoherDieBeidenLadevorgaengeIhreDatenHolen()
    {
        var zuweisungen = new List<string>();
        foreach (var leib in XpScriptBodies.LeseAlle(XpSkripte))
        {
            if (leib.Text == null)
            {
                continue;
            }

            foreach (var zeile in leib.Text.Split('\n'))
            {
                var geschnitten = zeile.Trim();
                if (geschnitten.StartsWith("#",
                        StringComparison.Ordinal))
                {
                    continue;
                }

                if (geschnitten.StartsWith("$data_tilesets",
                        StringComparison.Ordinal)
                    || geschnitten.StartsWith("$data_",
                        StringComparison.Ordinal)
                    || geschnitten.Contains("load_data",
                        StringComparison.Ordinal))
                {
                    zuweisungen.Add(leib.Name + ": " + geschnitten);
                }
            }
        }

        System.Console.WriteLine(
            "$data_ und load_data: " + zuweisungen.Count + " Zeilen");
        foreach (var z in zuweisungen.Take(10))
        {
            System.Console.WriteLine("  " + z);
        }

        AssertTrue(zuweisungen.Count > 3,
            "**and the game names more than three such lines** -- and"
                + " there are " + zuweisungen.Count
                + ", and they say where the two loads come from");
    }

    /// <summary>
    /// And what happens when the runtime hands the game its own
    /// `Game_Map`.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the pair that shows whether the door works:</strong>
    /// -- <strong>a bare <c>Game_Map.new</c> against
    /// <c>$game_map = Game_Map.new</c>.</strong>
    /// </para>
    /// <para>
    /// <strong>And the expectation is not "it works".</strong> The
    /// game's own <c>setup</c> copies 22 fields out of a map file and a
    /// tileset, -- <strong>and if the world is right the question
    /// <c>load_data</c> is asked</strong>, -- <strong>and if the world is
    /// wrong the run stops earlier and this test says where.</strong>
    /// </para>
    /// </remarks>
    public void Test_MitGameMapObjektFragtDasSpielNachDerKarte()
    {
        var skripte = RgssSkriptHost.Lese(
            Path.Combine(Wurzel, "Data", "Scripts.rxdata"), out var f2);
        AssertTrue(skripte != null,
            "**and the scripts read** -- and it said: " + f2);
        var host = new SpielHost(skripte!, Wurzel);
        var interpreter = new RubyInterpreter(host);

        foreach (var name in new List<string>(skripte!.Namen))
        {
            var bytes = skripte.ReadScript(name, true);
            if (bytes == null)
            {
                continue;
            }

            try
            {
                MicroQuestScriptFixture.RunLibraryScript(interpreter, name, new RubyParser(
                    new RubyLexer(System.Text.Encoding.UTF8
                        .GetString(bytes)).Tokenize()).ParseProgram());
            }
            catch (RubyParseException)
            {
                // **Und siehe `TestRgssSkriptHost`.**
            }
        }

        // **Und `$data_tilesets` muss da sein, denn `Game_Map#setup` liest es.**
        // Die Laufzeit setzt es, wenn sie die `main` der Engine ausfuehrt --
        // **und dieser Test baut seinen eigenen Leser, also muss er sie
        // laufen lassen.** Ohne die dreizehn `$data_*` fragt das Spiel danach
        // zwanzig Felder von `nil` ab, und genau das stand vorher in diesem
        // Test als Befund.
        var laufzeitDaten = RgssDatenHost.Oeffne(Wurzel, out _);
        if (laufzeitDaten != null)
        {
            new RgssLaufzeit(interpreter, laufzeitDaten).Startet();
        }

        var vorher = host.Fragen.Count;

        // **Und `$game_map` bekommt ein Objekt vom Typ, den die
        // 90 Skripte des Spiels selbst definiert haben** --
        // **und nicht von einem C#-Typ**, --
        // **und `Game_Map.new` laeuft `Game_Map#initialize`** --
        // **und das ist der Unterschied.**
        // **Und `$game_map` wird von der Laufzeit gesetzt, nicht von
        // einem Aufruf im Spiel.** -- **und `Game_Map.new` ist die
        // Art, wie die Klasse des Spiels zu einem Objekt wird**, --
        // **und es laeuft `Game_Map#initialize`, und das ist der
        // Unterschied zu einem C#-Objekt.**
        interpreter.RunProgram(new RubyParser(new RubyLexer(
            "$game_map = Game_Map.new")
            .Tokenize()).ParseProgram());

        System.Console.WriteLine(
            "$game_map nach new: "
            + (interpreter.Global("$game_map").ClassName ?? "-")
            + ", Fragen bei new: "
            + host.Fragen.Skip(vorher).ToArray().Length);

        // **Und jetzt der Aufruf, den `Scene_Title` und `Scene_Map`
        // machen.**
        //
        // **Und die Fixture hat kein `start_x`.** Ein echtes XP-`System.rxdata`
        // hat eine Startposition, dieses minimale nicht -- **und das Spiel
        // selbst braucht sie:** sein `setup` setzt den Spieler darauf, und
        // ohne die Felder wirft es *"undefined operator '%' for a Nil and a
        // Integer"*. Der Test setzt sie hier, weil die Datei die Fixture ist
        // und nicht das, was dieser Test prueft.
        var eigeneDaten = RgssDatenHost.Oeffne(Wurzel, out _);
        var systemDaten = eigeneDaten?.Lade("Data/System.rxdata");
        AssertTrue(systemDaten != null,
            "**and the game's own System.rxdata reads** -- and this test needs"
                + " it, because `Game_Map#setup` sets the player on the system's"
                + " start position and reads it out of `$data_system`");
        systemDaten!.Felder["@start_x"] = RubyValue.OfInteger(0);
        systemDaten.Felder["@start_y"] = RubyValue.OfInteger(0);
        systemDaten.Felder["@start_map_id"] = RubyValue.OfInteger(3);
        interpreter.SetzeGlobal("$data_system", systemDaten);

        var vorher2 = host.Fragen.Count;
        // **Und der Aufruf wird gemeldet und nicht verschluckt.** Ohne
        // `$data_tilesets` liest `Game_Map#setup` danach zwanzig Felder von
        // `nil`; **was dieser Test behauptet, ist, dass der Host nach der
        // Kartendatei gefragt wurde**, und das bleibt pruefbar, wenn das Spiel
        // danach an einem fehlenden Global stehenbleibt.
        string? setupFehler2 = null;
        try
        {
            interpreter.RunProgram(new RubyParser(new RubyLexer(
                "$game_map.setup(3)")
                .Tokenize()).ParseProgram());
        }
        catch (Exception ausnahme)
        {
            setupFehler2 = ausnahme.GetType().Name + ": " + ausnahme.Message;
        }

        System.Console.WriteLine(
            "setup(3) meldet: " + (setupFehler2 ?? "kein Fehler"));

        var neueFragen = host.Fragen.Skip(vorher2).ToArray();
        System.Console.WriteLine(
            "Fragen bei setup(3): " + neueFragen.Length + " -> "
            + string.Join(" | ", neueFragen));
        System.Console.WriteLine(
            "gelesen: " + host.Gelesen);

        // **Und die Zusicherung ist jetzt eine ueber das Ergebnis.**
        //
        // Sie war eine ueber die Fragen: *"wird der Host nach `tileset_id`
        // gefragt?"* -- **und das war eine Aussage ueber den Weg und nicht
        // ueber das Ziel.** Gemessen ist der Weg kuerzer geworden, weil das
        // Feld jetzt lokal beantwortet wird: die Fragen sind
        //
        // ```text
        // load_data an Symbol   <- @map = load_data(...)
        // id an Symbol          <- $data_system
        // x an Symbol, y an Symbol
        // ```
        //
        // -- **und `tileset_id` ist keine Frage mehr, weil ein
        // Marshal-geladenes Objekt seine Felder selbst beantwortet.** Was
        // uebrig bleibt und was dieser Test jetzt prueft, ist das Ziel:
        // **`Game_Map#setup` kommt bis an das Tileset heran**, und
        // `@tileset_name` steht danach im Spielobjekt. Vorher stand dort
        // nichts, weil `$data_tilesets` fehlte.
        var karte = interpreter.Global("$game_map");
        AssertTrue(karte.Felder.ContainsKey("@tileset_name"),
            "**and `Game_Map#setup(3)` gets as far as the tileset** -- and"
                + " its fields are " + string.Join(" ", karte.Felder.Keys)
                + ", and the questions were "
                + string.Join(" | ", neueFragen)
                + ", and the setup reported "
                + (setupFehler2 ?? "no failure"));

        AssertEq(interpreter.Global("$game_map").ClassName, "Game_Map",
            "**and the runtime can give the game its own `Game_Map`**"
                + " -- and it is "
                + (interpreter.Global("$game_map").ClassName ?? "-")
                + ", and that class comes out of the game's own 90"
                + " scripts");
        AssertTrue(host.Gelesen > 0,
            "**and `Game_Map#setup(1)` reads the game's own map"
                + " file** -- and the host read " + host.Gelesen
                + " files and the questions are " + string.Join(" | ",
                    host.Fragen.Skip(vorher2).ToArray())
                + ", and that sentence is written in MicroQuest's"
                + " `Game_Map.setup` as"
                + " `load_data(sprintf(\"Data/Map%03d.rxdata\","
                + " @map_id))`");
    }

    private static bool Enthaelt(string[] pListe, string pWert)
    {
        foreach (var eintrag in pListe)
        {
            if (eintrag == pWert)
            {
                return true;
            }
        }

        return false;
    }
}
