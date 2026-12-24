using System;
using System.Collections.Generic;
using System.Linq;
using UniversalRPG.Mz;
using UniversalRPG.Web;

namespace UniversalRPG.Plugins;

/// <summary>
/// Parallel Process pages of the current map, as <c>Game_Event.updateParallel</c> runs them: each
/// event keeps its own interpreter beside the page that is on screen, runs it up to the next wait
/// every frame, and starts the list again when it has finished.
/// </summary>
public sealed partial class MzEngineRuntime
{
    private readonly Dictionary<int, (int Page, MzInterpreter Interpreter)> _parallelRuns = new();
    private int _parallelMap = -1;

    /// <summary>How many parallel pages are running now.</summary>
    public int ParallelRunning => _parallelRuns.Count;

    private void TickParallel()
    {
        if (CurrentMapId != _parallelMap)
        {
            _parallelRuns.Clear();
            _parallelMap = CurrentMapId;
        }
        if (TitleVisible || BattleActive || MenuVisible
            || !Maps.TryGetValue(CurrentMapId, out var karte))
        {
            return;
        }
        var events = karte.Root.Member("events")?.Items;
        if (events == null) return;

        foreach (var ereignis in events)
        {
            var id = ereignis.Member("id")?.IntOr(-1) ?? -1;
            var seiten = ereignis.Member("pages")?.Items;
            if (id < 0 || seiten == null) continue;

            // The page that is active is the last whose conditions hold (Game_Event.findProperPageIndex).
            var aktiv = -1;
            for (var i = seiten.Count - 1; i >= 0; i--)
            {
                if (MzMapFigureReader.Meets(seiten[i].Member("conditions"), Facts, CurrentMapId, id)) { aktiv = i; break; }
            }
            var parallel = aktiv >= 0 && (seiten[aktiv].Member("trigger")?.IntOr(0) ?? 0) == MzSeitenStart.AusloeserParallel;
            if (!parallel)
            {
                _parallelRuns.Remove(id);
                continue;
            }

            var befehle = new List<MzCommandEntry>();
            foreach (var eintrag in seiten[aktiv].Member("list")?.Items ?? new List<MzValue>())
                befehle.Add(MzCommandEntry.From(eintrag));
            if (befehle.Count <= 1) continue;

            MzInterpreter? laufend = null;
            if (_parallelRuns.TryGetValue(id, out var alt) && alt.Page == aktiv) laufend = alt.Interpreter;

            if (laufend != null)
            {
                if (!laufend.PassFrame(WarteCheck(laufend))) continue;
                if (!laufend.KannFortgesetztWerden) { _parallelRuns.Remove(id); continue; }
            }

            var ergebnis = laufend != null
                ? _runner.Run(befehle, Facts, CurrentMapId, id, Random, laufend)
                : _runner.Run(befehle, Facts, CurrentMapId, id, Random);
            if (ergebnis.Interpreter != null && ergebnis.Interpreter.KannFortgesetztWerden)
                _parallelRuns[id] = (aktiv, ergebnis.Interpreter);
            else
                _parallelRuns.Remove(id);
        }
    }
}
