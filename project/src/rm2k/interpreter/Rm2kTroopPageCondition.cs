using System;
using UniversalRPG.Rm2k.Parser;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Rm2k.Interpreter;

/// <summary>
/// Decides whether a troop page's condition holds right now.
/// </summary>
/// <remarks>
/// Every flagged condition must hold. Conditions this runtime cannot judge
/// (fatigue, a given enemy's or actor's turn, an actor's command) make the
/// page not run, and say so once in the diagnostics: running a page the game
/// had switched off would be worse than not running one.
/// </remarks>
public static class Rm2kTroopPageCondition
{
    private const int Unsupported = 0;

    /// <summary>Whether every flagged condition is one this runtime can evaluate.</summary>
    public static bool IsJudgeable(Rm2kTroopPage pPage) => (pPage.Flags & Unsupported) == 0;

    public static bool Holds(GameSimulationState pState, Rm2kTroopPage pPage)
    {
        var f = pPage.Flags;
        if (!IsJudgeable(pPage))
        {
            return false;
        }

        if ((f & Rm2kTroopPage.FlagSwitchA) != 0 && !Switch(pState, pPage.SwitchA)) return false;
        if ((f & Rm2kTroopPage.FlagSwitchB) != 0 && !Switch(pState, pPage.SwitchB)) return false;
        if ((f & Rm2kTroopPage.FlagVariable) != 0
            && Variable(pState, pPage.VariableId) < pPage.VariableValue) return false;
        if ((f & Rm2kTroopPage.FlagTurn) != 0 && !TurnMatches(pState.BattleTurn, pPage)) return false;
        if ((f & Rm2kTroopPage.FlagEnemyHp) != 0)
        {
            var i = pPage.EnemyIndex;
            if (i < 0 || i >= pState.TroopMembers.Count) return false;
            var max = Math.Max(1, pState.MonsterMaxHp(i));
            var pct = pState.MonsterHp(i) * 100 / max;
            if (pct < pPage.EnemyHpMin || pct > pPage.EnemyHpMax) return false;
        }

        if ((f & Rm2kTroopPage.FlagActorHp) != 0)
        {
            var max = Math.Max(1, pState.GetOrCreateActorValues(pPage.ActorId).BaseMaxHp);
            var pct = pState.GetActorCurrentHp(pPage.ActorId) * 100 / max;
            if (pct < pPage.ActorHpMin || pct > pPage.ActorHpMax) return false;
        }

        if ((f & Rm2kTroopPage.FlagFatigue) != 0)
        {
            var fatigue = Rm2kPartyFatigue.Of(pState);
            if (fatigue < pPage.FatigueMin || fatigue > pPage.FatigueMax) return false;
        }

        if ((f & Rm2kTroopPage.FlagCommandActor) != 0)
        {
            // True once the actor has chosen a command of the named command's type.
            var types = Rm2kBattleCommands.Types(pState.DatabaseData);
            if (pState.ActiveBattle == null || !types.TryGetValue(pPage.CommandId, out var wanted)
                || pState.ActiveBattle.LastCommandType(pPage.CommandActorId) != wanted) return false;
        }

        // Own-turn conditions: every battler acts once per round, so its own
        // turn counter equals the battle turn while it is alive (approximation).
        if ((f & Rm2kTroopPage.FlagTurnEnemy) != 0)
        {
            if (!pState.CanMonsterAct(pPage.TurnEnemyId)
                || !TurnMatches(pState.BattleTurn, pPage.TurnEnemyA, pPage.TurnEnemyB)) return false;
        }

        if ((f & Rm2kTroopPage.FlagTurnActor) != 0)
        {
            if (pState.GetActorCurrentHp(pPage.TurnActorId) <= 0
                || !TurnMatches(pState.BattleTurn, pPage.TurnActorA, pPage.TurnActorB)) return false;
        }

        return true;
    }

    private static bool TurnMatches(int pTurn, int pA, int pB)
        => pB <= 0 ? pTurn == pA : pTurn >= pA && (pTurn - pA) % pB == 0;

    /// <summary>Turn a, or every b turns from a on.</summary>
    public static bool TurnMatches(int pTurn, Rm2kTroopPage pPage)
    {
        if (pPage.TurnB <= 0)
        {
            return pTurn == pPage.TurnA;
        }

        return pTurn >= pPage.TurnA && (pTurn - pPage.TurnA) % pPage.TurnB == 0;
    }

    private static bool Switch(GameSimulationState s, int id)
        => id >= 1 && id <= s.Switches.Count && s.Switches[id - 1];

    private static int Variable(GameSimulationState s, int id)
        => id >= 1 && id <= s.Variables.Count ? s.Variables[id - 1] : 0;
}
