using System;
using System.Collections.Generic;
using UniversalRPG.Rm2k.Parser;
using UniversalRPG.Rm2k.Presentation;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Rm2k.Interpreter;

/// <summary>
/// And the battle's own page, run on the game's own commands.
/// </summary>
/// <remarks>
/// <para>
/// <strong>And this is a second interpreter and not a special
/// one.</strong> -- <strong>A troop page is a list of
/// <c>EventCommand</c> like any map page</strong>, -- <strong>and
/// the same reader runs it</strong>, -- <strong>and a battle
/// interpreter of its own would be a second dialect for one
/// command list.</strong>
/// </para>
/// <para>
/// <strong>And the battle reads the troop's own conditions
/// itself</strong>, -- <strong>because <c>13310 Battle Branch</c> is
/// written by the game on the page and evaluated by the game
/// there.</strong> -- <strong>And this runner does not guess at
/// them.</strong>
/// </para>
/// </remarks>
public sealed class Rm2kBattleRunner
{
    private readonly GameSimulationState _zustand;
    private readonly PresentationState? _darstellung;

    private EventInterpreter? _seite;
    private int _truppenId = -1;

    /// <summary>Builds a runner over one state.</summary>
    public Rm2kBattleRunner(
        GameSimulationState pZustand, PresentationState? pDarstellung = null)
    {
        _zustand = pZustand ?? throw new ArgumentNullException(
            nameof(pZustand));
        _darstellung = pDarstellung;
    }

    /// <summary>And whether a page is loaded.</summary>
    public bool Laeuft => _seite != null;

    private List<Rm2kTroopPage> _seiten = new();
    private readonly HashSet<(int Page, int Turn)> _gelaufen = new();
    private int _laufendeSeite = -1;
    private readonly HashSet<int> _gewarnt = new();

    /// <summary>
    /// Loads all battle event pages of a troop; none of them runs yet.
    /// </summary>
    /// <remarks>
    /// <strong>Assumption (documented, not measured against the original):</strong>
    /// a page runs once per battle, and a page with a turn condition runs
    /// once per turn it matches, so a periodic turn page keeps firing.
    /// </remarks>
    public bool Lade(
        Godot.Collections.Dictionary pBank,
        int pTroopId,
        out string pFehler)
    {
        pFehler = "";
        _seite = null;
        _seiten = new List<Rm2kTroopPage>();
        _gelaufen.Clear();
        _truppenId = pTroopId;
        if (!Rm2kTroopPages.TryDecode(
                SeitenBytes(pBank, pTroopId) ?? new byte[0],
                out var seiten, out var warum))
        {
            pFehler = "troop " + pTroopId + ": " + warum;
            return false;
        }

        _seiten = seiten;
        _zustand.AddDiagnostic(
            "[Battle] troop " + pTroopId + " has " + seiten.Count
            + " event pages");
        return true;
    }

    /// <summary>
    /// Starts the first page whose condition holds and that has not run.
    /// </summary>
    /// <returns>Whether a page was started.</returns>
    public bool Pruefe()
    {
        if (_seite != null)
        {
            return false;
        }

        foreach (var seite in _seiten)
        {
            if (!Rm2kTroopPageCondition.IsJudgeable(seite)
                && _gewarnt.Add(seite.Id))
            {
                _zustand.AddDiagnostic("[Battle] page " + seite.Id
                    + " has a condition this runtime cannot judge yet"
                    + " (flags " + seite.Flags + "); the page does not run");
            }

            if (seite.Commands.Count == 0
                || _gelaufen.Contains(Schluessel(seite))
                || !Rm2kTroopPageCondition.Holds(_zustand, seite))
            {
                continue;
            }

            _gelaufen.Add(Schluessel(seite));
            var befehle = new List<Rm2kMap.EventCommand>();
            foreach (var feld in seite.Commands)
            {
                befehle.Add(Rm2kMap.EventCommand.AusGelesenem(feld));
            }

            _seite = new EventInterpreter(_zustand, -1, befehle, _darstellung);
            _laufendeSeite = seite.Id;
            _zustand.AddDiagnostic(
                "[Battle] troop " + _truppenId + " page " + seite.Id
                + " starts (" + befehle.Count + " commands)");
            return true;
        }

        return false;
    }

    private (int, int) Schluessel(Rm2kTroopPage pSeite)
        => (pSeite.Id,
            (pSeite.Flags & Rm2kTroopPage.FlagTurn) != 0
                ? _zustand.BattleTurn : -1);

    /// <summary>
    /// And who acts now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And it is the troop's own order</strong>, --
    /// <strong>because the members array is the order the game wrote
    /// and nothing in this repository may reorder it.</strong>
    /// </para>
    /// <para>
    /// <strong>And it returns -1 when nobody acts</strong>, --
    /// <strong>which is the round's end and not an error.</strong>
    /// </para>
    /// </remarks>
    public int WerIstDran() => Rm2kZugfolge.Naechster(_zustand);

    /// <summary>
    /// And one frame of the battle, and it is the same reader.
    /// </summary>
    /// <returns>Whether the battle page carries on.</returns>
    public bool Schritt()
    {
        if (_seite == null)
        {
            return false;
        }

        if (_seite.ExecuteFrame())
        {
            return true;
        }

        _seite = null;
        _laufendeSeite = -1;
        return false;
    }

    private static byte[]? SeitenBytes(
        Godot.Collections.Dictionary pBank, int pId)
    {
        if (!pBank.ContainsKey("troops"))
        {
            return null;
        }

        var truppen = (Godot.Collections
            .Array<Godot.Collections.Dictionary>)pBank["troops"];
        foreach (var t in truppen)
        {
            if (!t.ContainsKey("id") || t["id"].AsInt32() != pId)
            {
                continue;
            }

            if (!t.ContainsKey("unknown_fields"))
            {
                return null;
            }

            foreach (var f in (Godot.Collections
                .Array<Godot.Collections.Dictionary>)
                t["unknown_fields"])
            {
                if (f["id"].AsInt32() == 0x0B)
                {
                    return (byte[])f["data"];
                }
            }

            return null;
        }

        return null;
    }
}
