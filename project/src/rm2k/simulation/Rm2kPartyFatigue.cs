using System;
using System.Linq;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// The party's fatigue, 0 to 100. <strong>Approximation:</strong> no
/// description of the original value was found, so it is the average share of
/// hit points the living party members have lost.
/// </summary>
public static class Rm2kPartyFatigue
{
    public static int Of(GameSimulationState pState)
    {
        var heroes = pState.PartyMemberIds.Where(id => pState.GetActorCurrentHp(id) > 0).ToList();
        if (heroes.Count == 0)
        {
            return 100;
        }

        return (int)heroes.Average(id =>
        {
            var max = Math.Max(1, pState.GetOrCreateActorValues(id).BaseMaxHp);
            return 100 - pState.GetActorCurrentHp(id) * 100 / max;
        });
    }
}
