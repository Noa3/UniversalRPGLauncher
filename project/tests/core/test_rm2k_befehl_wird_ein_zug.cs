using System;
using System.Collections.Generic;
using System.IO;
using UniversalRPG.Plugins;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// And that a chosen command is a turn.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this is the last wiring of criterion 1</strong>, --
/// <strong>from the player's click to the battle's own
/// state.</strong>
/// </para>
/// <para>
/// <strong>And three of the six commands are answered and three are
/// refused</strong>, -- <strong>because a command that silently does
/// nothing is worse than one that says why not.</strong>
/// </para>
/// </remarks>
[UniversalRPG.Tests.Framework.RequiresExternalPaths("E:/RPGMakerGames/Dragon Destiny")]
public partial class TestRm2kBefehlWirdEinZug : TestBase
{
    private const string Spiel = "E:/RPGMakerGames/Dragon Destiny";

    private static Rm2kEngineRuntime? Starte(out EnginePluginHost? pHost)
    {
        pHost = null;
        if (!File.Exists(Spiel + "/RPG_RT.ldb"))
        {
            return null;
        }

        pHost = new EnginePluginHost(
            BuiltInEnginePluginCatalog.CreateRuntimeRegistry());
        if (!pHost.Start(new PluginGameInfo
            {
                GameDirectory = Spiel,
                EngineId = EnginePluginIds.RpgMaker2000,
                Generation = "rm2k",
                DetectorScore = 3,
            }).Success)
        {
            pHost.Dispose();
            pHost = null;
            return null;
        }

        return (Rm2kEngineRuntime)pHost.Runtime!;
    }

    private static Rm2kEngineRuntime? MitKampf(
        out EnginePluginHost? pHost)
    {
        var lauf = Starte(out pHost);
        if (lauf == null)
        {
            return null;
        }

        if (!Rm2kBegegnungAufbauen.Versuche(
                lauf.Simulation.DatabaseData, 4,
                out var truppe, out _))
        {
            pHost!.Dispose();
            pHost = null;
            return null;
        }

        foreach (var g in truppe)
        {
            lauf.Simulation.TroopMembers.Add(g);
        }

        lauf.Simulation.IsBattleActive = true;

        // **Und  die  Wartefrage  gehoert  dazu** -- **denn
        //  `BeendeKampf`  verweigert  zu  arbeiten,  wenn  sie  nicht
        //  `BattleRunning`  ist.**
        //
        // **Und  mein  Test  hat  nur  `IsBattleActive`  gesetzt  und
        //  sich  dann  gewundert,  dass  die  Flucht  den  Kampf  nicht
        //  beendet  hat.**
        lauf.Simulation.WaitingFor =
            GameSimulationState.WaitReason.BattleRunning;
        return lauf;
    }

    /// <summary>
    /// And the defence is a turn and it passes on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And the turn counter is the assertion</strong>, --
    /// <strong>because a command that did not move the turn did not
    /// happen.</strong>
    /// </para>
    /// </remarks>
    public void Test_VerteidigungIstEinZug()
    {
        var lauf = MitKampf(out var host);
        if (lauf == null)
        {
            return;
        }

        using var h = host!;
        var state = lauf.Simulation;
        state.BattleTurn = 0;
        Console.WriteLine("vorher Turn " + state.BattleTurn
            + "  Phase " + state.BattlePhase);

        var ok = lauf.FuehreZugAus(
            Rm2kBefehlswahl.Befehl.Verteidigung,
            Rm2kZugfolge.Naechster(state), out var grund);
        Console.WriteLine("verteidigung: " + ok + "  -> " + grund
            + "  Turn jetzt " + state.BattleTurn);

        AssertTrue(ok, "**and the defence happened** -- and: "
            + grund);
        AssertEq(1, state.BattleTurn,
            "**and the turn passed on** -- and a command that did"
                + " not move the turn is not a turn");
    }

    /// <summary>
    /// And a refused command is not a turn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And the strike is refused today</strong>, -- <strong>
    /// and it says why</strong>, -- <strong>and it does not move the
    /// turn</strong>.
    /// </para>
    /// </remarks>
    /// <summary>
    /// And a refused command is not a turn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And the strike is no longer the refused
    /// case.</strong> -- <strong>Two commits ago it was, and the
    /// reason was "the hero has learned no skill with a
    /// power".</strong> -- <strong>Now the heroes carry their learned
    /// skills and the strike lands.</strong>
    /// </para>
    /// <para>
    /// <strong>And so the refused case moved to the one that is
    /// still refused</strong>, -- <strong>which is the strike at a
    /// target nobody chose.</strong> -- <strong>and that is the claim
    /// this test makes now.</strong>
    /// </para>
    /// <para>
    /// <strong>And a test that kept asserting "the strike is
    /// refused" would have gone on passing while the feature grew
    /// underneath it</strong>, -- <strong>or failing for the wrong
    /// reason.</strong>
    /// </para>
    /// </remarks>
    public void Test_EineVerweigerungIstKeinZug()
    {
        var lauf = MitKampf(out var host);
        if (lauf == null)
        {
            return;
        }

        using var h = host!;
        var state = lauf.Simulation;
        state.BattleTurn = 0;

        // **Und  das  ist  jetzt  die  echte  Verweigerung**:  --
        // **ein  Schlag  ohne  gewaehltes  Ziel.**
        var ok = lauf.FuehreZugAus(
            Rm2kBefehlswahl.Befehl.Angriff, -1, out var grund);
        Console.WriteLine("ohne Ziel: " + ok + " -> " + grund
            + "  Turn jetzt " + state.BattleTurn);

        AssertTrue(!ok,
            "**and a strike without a chosen target is refused**");

        AssertTrue(grund.Length > 0,
            "**and the refusal is in words** -- and a command"
                + " that silently did nothing would be"
                + " indistinguishable from one that worked");

        AssertTrue(grund.Contains("invented"),
            "**and it says the target was never chosen** -- and a"
                + " strike at a target this runtime invented would"
                + " be a rule this repository made up");

        AssertEq(0, state.BattleTurn,
            "**and the turn did not move** -- and a refused"
                + " command that advanced the turn would skip a"
                + " monster's action without anything having"
                + " happened");

        // **Und  jetzt  der  Gegenbeweis**:  -- **mit  Ziel  ist  es
        //  ein  Zug.**
        //
        // **Und  das  Ziel  muss  vorher  gewaehlt  werden** --
        // **und  genau  das  ist  neu** -- **denn  vorher  genuegte  eine
        //  nackte  Zahl  an  der  Parameterstelle.**
        //
        // **Und  die  Zahl  allein  konnte  nicht  sagen,  ob  sie  ein
        //  Gegner-Index  oder  eine  Helden-ID  war** -- **und  beide
        //  Seiten  beginnen  bei  einer  anderen  Zahl.**
        var gewaehlt = lauf.AktuellesZiel.WaehleGegner(
            state, 0, out var zielFehler);
        Console.WriteLine("Ziel gewaehlt: " + gewaehlt + " -> "
            + zielFehler + "  Gegner "
            + lauf.AktuellesZiel.GegnerIndex);
        AssertTrue(gewaehlt,
            "**and the target is chosen before the command**");

        AssertTrue(lauf.AktuellesZiel.HatGegner,
            "**and the choice says it is a monster** -- and a"
                + " bare index could not have said that, because"
                + " hero ids start at one and troop indices at"
                + " zero");

        AssertEq(0, lauf.AktuellesZiel.GegnerIndex,
            "**and it is the troop's first member**");

        var hp = state.MonsterHp(0);
        var getroffen = lauf.FuehreZugAus(
            Rm2kBefehlswahl.Befehl.Angriff,
            lauf.AktuellesZiel.GegnerIndex, out var grund2);
        Console.WriteLine("mit Ziel: " + getroffen + " -> "
            + grund2 + "  " + hp + " -> " + state.MonsterHp(0)
            + "  Turn " + state.BattleTurn);

        AssertTrue(getroffen,
            "**and with a chosen target the same command"
                + " lands** -- and if it did not, then the refusal"
                + " above would have been measuring something"
                + " other than the missing target");

        AssertTrue(state.MonsterHp(0) < hp,
            "**and the monster lost hit points**");
    }
    /// <summary>
    /// And escape ends the battle only when the game allowed it.
    /// </summary>
    public void Test_DieFluchtBeendetDenKampfNurWennErlaubt()
    {
        var lauf = MitKampf(out var host);
        if (lauf == null)
        {
            return;
        }

        using var h = host!;
        var state = lauf.Simulation;

        state.BattleEscape =
            GameSimulationState.BattleEscapeMode.Disallow;
        var verboten = lauf.FuehreZugAus(
            Rm2kBefehlswahl.Befehl.Flucht, 0, out var grund1);
        Console.WriteLine("verboten: " + verboten + " -> "
            + grund1);
        AssertTrue(!verboten,
            "**and a forbidden escape does not end the"
                + " battle** -- and the encounter command's own"
                + " parameter is the rule");

        AssertTrue(state.IsBattleActive,
            "**and the battle is still running**");

        state.BattleEscape =
            GameSimulationState.BattleEscapeMode.EndEvent;
        var erlaubt = lauf.FuehreZugAus(
            Rm2kBefehlswahl.Befehl.Flucht, 0, out var grund2);
        Console.WriteLine("erlaubt: " + erlaubt + " -> " + grund2);

        AssertTrue(erlaubt,
            "**and an allowed escape ends it**");
        AssertTrue(!state.IsBattleActive,
            "**and the battle is over**");
    }
}
