using System;
using System.Collections.Generic;
using System.Linq;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>How a state restricts the actor (liblcf <c>State::Restriction</c>).</summary>
public enum Rm2kStateRestriction { None = 0, DoNothing = 1, AttackEnemy = 2, AttackAlly = 3 }

/// <summary>
/// States and elements in battle. Layouts were checked against the pinned
/// TestGame databases: skill field 0x2A holds one flag byte per state
/// (state id = index + 1), skill field 0x2C one flag byte per attribute,
/// enemy field 0x20 one rank byte per state and 0x22 one per attribute
/// (0..4 = rank A..E).
/// </summary>
/// <remarks>
/// <para><strong>Implemented:</strong> inflicting states from skills with the
/// state's rank rate as the chance, restrictions (cannot act, attacks allies),
/// release after the hold turns with the auto-release chance, and element
/// damage rates from enemy attribute ranks (the highest rate of the skill's
/// attributes).</para>
/// <para><strong>Not implemented:</strong> hero ranks (heroes use rank C),
/// per-turn HP/SP change (the enumeration could not be verified), stat
/// changes, battle-only persistence, states from items and weapons, weapon
/// attributes. Default rates used when a table omits a value follow the
/// editor's defaults: states 100/80/60/30/0, attributes 300/200/100/50/0.</para>
/// </remarks>
public sealed partial class Rm2kBattleController
{
    private static readonly int[] DefaultStateRates = { 100, 80, 60, 30, 0 };
    private static readonly int[] DefaultAttributeRates = { 300, 200, 100, 50, 0 };
    private static readonly string[] RateKeys = { "a_rate", "b_rate", "c_rate", "d_rate", "e_rate" };
    private const int HeroDefaultRank = 2; // C
    private readonly Dictionary<(bool Hero, int Id, int State), int> _stateAge = new();

    private static byte[]? RawField(Godot.Collections.Dictionary? pEntry, int pField)
    {
        if (pEntry != null && pEntry.ContainsKey("unknown_fields"))
        {
            foreach (var raw in pEntry["unknown_fields"].AsGodotArray())
            {
                var f = raw.AsGodotDictionary();
                if (f["id"].AsInt32() == pField)
                {
                    return (byte[])f["data"];
                }
            }
        }

        return null;
    }

    /// <summary>A hero's rank (0..4) in a rank list; C when the list is missing.</summary>
    private int HeroRank(int pHeroId, int pField, int pIndex)
    {
        var actor = Find("actors", pHeroId);
        var classId = Field(actor, "class_id", 0);
        var source = classId > 0 && Find("classes", classId) is { } cls ? cls : actor;
        var ranks = RawField(source, pField) ?? RawField(actor, pField);
        return ranks != null && pIndex >= 0 && pIndex < ranks.Length ? ranks[pIndex] : HeroDefaultRank;
    }

    /// <summary>
    /// Per-turn HP and SP change of states. <strong>Approximation:</strong>
    /// liblcf gives the fields (<c>hp_change_type</c> lose/gain/nothing,
    /// <c>hp_change_val</c>, <c>hp_change_max</c>) but not their meaning; here
    /// the change is val percent of the maximum, limited to max points when
    /// max is above zero. A hero is not taken below 1 HP by a state.
    /// </summary>
    private void ApplyStateTurnEffects()
    {
        foreach (var slot in LivingHeroSlots())
        {
            var id = _state.PartyMemberIds[slot];
            var values = _state.GetOrCreateActorValues(id);
            foreach (var st in _state.ConditionsOf(id).ToList())
            {
                var hp = StateDelta(st, "hp_change", values.BaseMaxHp);
                if (hp != 0)
                {
                    _state.CurrentHp[id] = Math.Clamp(_state.GetActorCurrentHp(id) + hp, 1, Math.Max(1, values.BaseMaxHp));
                    Say(HeroName(id) + (hp < 0 ? " loses " : " recovers ") + Math.Abs(hp) + " HP (" + StateName(st) + ").");
                }

                var sp = StateDelta(st, "sp_change", values.BaseMaxSp);
                if (sp != 0)
                {
                    _state.CurrentSp[id] = Math.Clamp(_state.GetActorCurrentSp(id) + sp, 0, values.BaseMaxSp);
                }
            }
        }

        foreach (var i in LivingEnemies())
        {
            foreach (var st in EnemyStates(i))
            {
                var hp = StateDelta(st, "hp_change", _state.MonsterMaxHp(i));
                if (hp != 0)
                {
                    _state.SetMonsterHp(i, Math.Min(_state.MonsterMaxHp(i), _state.MonsterHp(i) + hp));
                    Say(_state.TroopMembers[i]["name"].AsString() + (hp < 0 ? " loses " : " recovers ") + Math.Abs(hp) + " HP (" + StateName(st) + ").");
                }
            }
        }
    }

    private int StateDelta(int pStateId, string pPrefix, int pMax)
    {
        var st = FindState(pStateId);
        var type = Field(st, pPrefix + "_type", 0);
        if (type == 2)
        {
            return 0;
        }

        var amount = pMax * Field(st, pPrefix + "_val", 0) / 100;
        var cap = Field(st, pPrefix + "_max", 0);
        if (cap > 0)
        {
            amount = Math.Min(amount, cap);
        }

        return type == 1 ? amount : -amount;
    }

    /// <summary>The battle command type (liblcf enum) the hero chose this turn, or -1.</summary>
    public int LastCommandType(int pHeroId)
    {
        if (!_lastCommand.TryGetValue(pHeroId, out var c))
        {
            return -1;
        }

        return c switch
        {
            Command.Attack => 0,
            Command.Skill => 1,
            Command.Defend => 3,
            Command.Item => 4,
            _ => 5,
        };
    }

    private Godot.Collections.Dictionary? FindState(int pId) => Find("states", pId);

    /// <summary>The state ids a skill inflicts.</summary>
    public static List<int> StatesOfSkill(Godot.Collections.Dictionary? pSkill)
    {
        var flags = RawField(pSkill, 0x2A);
        var list = new List<int>();
        for (var i = 0; flags != null && i < flags.Length; i++)
        {
            if (flags[i] != 0)
            {
                list.Add(i + 1);
            }
        }

        return list;
    }

    private HashSet<int> EnemyStates(int pIndex)
    {
        var e = _state.TroopMembers[pIndex];
        var set = new HashSet<int>();
        if (e.ContainsKey("states"))
        {
            foreach (var v in e["states"].AsGodotArray())
            {
                set.Add(v.AsInt32());
            }
        }

        return set;
    }

    private void SetEnemyStates(int pIndex, HashSet<int> pSet)
    {
        var arr = new Godot.Collections.Array();
        foreach (var s in pSet.OrderBy(x => x))
        {
            arr.Add(s);
        }

        _state.TroopMembers[pIndex]["states"] = arr;
    }

    private int StateRate(int pStateId, int pRank)
    {
        var rank = Math.Clamp(pRank, 0, 4);
        return Field(FindState(pStateId), RateKeys[rank], DefaultStateRates[rank]);
    }

    private int EnemyStateRank(int pIndex, int pStateId)
    {
        var enemy = FindEnemy(Int(_state.TroopMembers[pIndex], "enemy_id"));
        var ranks = RawField(enemy, 0x20);
        return ranks != null && pStateId - 1 < ranks.Length ? ranks[pStateId - 1] : HeroDefaultRank;
    }

    private void InflictOnEnemy(Godot.Collections.Dictionary pSkill, int pIndex)
    {
        foreach (var stateId in StatesOfSkill(pSkill))
        {
            if (!_state.CanMonsterAct(pIndex) && stateId != 1)
            {
                continue;
            }

            if (_random.Next(100) >= StateRate(stateId, EnemyStateRank(pIndex, stateId)))
            {
                continue;
            }

            var set = EnemyStates(pIndex);
            if (set.Add(stateId))
            {
                SetEnemyStates(pIndex, set);
                _stateAge[(false, pIndex, stateId)] = 0;
                Say(_state.TroopMembers[pIndex]["name"].AsString() + " is afflicted: " + StateName(stateId) + ".");
            }
        }
    }

    private void InflictOnHero(Godot.Collections.Dictionary pSkill, int pHeroId)
    {
        foreach (var stateId in StatesOfSkill(pSkill))
        {
            if (_state.GetActorCurrentHp(pHeroId) <= 0
                || _random.Next(100) >= StateRate(stateId, HeroRank(pHeroId, 0x48, stateId - 1)))
            {
                continue;
            }

            if (_state.ConditionsOf(pHeroId).Add(stateId))
            {
                _stateAge[(true, pHeroId, stateId)] = 0;
                Say(HeroName(pHeroId) + " is afflicted: " + StateName(stateId) + ".");
            }
        }
    }

    private string StateName(int pStateId)
    {
        var st = FindState(pStateId);
        return st != null && st.ContainsKey("name") ? st["name"].AsString() : "state " + pStateId;
    }

    private Rm2kStateRestriction Strongest(IEnumerable<int> pStates)
    {
        var best = Rm2kStateRestriction.None;
        var bestPriority = int.MinValue;
        foreach (var id in pStates)
        {
            var st = FindState(id);
            var restriction = (Rm2kStateRestriction)Math.Clamp(Field(st, "restriction", 0), 0, 3);
            var priority = Field(st, "priority", 0);
            if (restriction != Rm2kStateRestriction.None && priority >= bestPriority)
            {
                best = restriction;
                bestPriority = priority;
            }
        }

        return best;
    }

    private Rm2kStateRestriction HeroRestriction(int pHeroId) => Strongest(_state.ConditionsOf(pHeroId));
    private Rm2kStateRestriction EnemyRestriction(int pIndex) => Strongest(EnemyStates(pIndex));

    /// <summary>Releases states whose hold turns passed, by their auto-release chance.</summary>
    private void TickStates()
    {
        foreach (var slot in Enumerable.Range(0, _state.PartyMemberIds.Count))
        {
            var id = _state.PartyMemberIds[slot];
            foreach (var st in _state.ConditionsOf(id).ToList())
            {
                if (TickOne((true, id, st)))
                {
                    _state.ConditionsOf(id).Remove(st);
                    Say(HeroName(id) + " recovers from " + StateName(st) + ".");
                }
            }
        }

        for (var i = 0; i < _state.TroopMembers.Count; i++)
        {
            var set = EnemyStates(i);
            var changed = false;
            foreach (var st in set.ToList())
            {
                if (TickOne((false, i, st)))
                {
                    set.Remove(st);
                    changed = true;
                    Say(_state.TroopMembers[i]["name"].AsString() + " recovers from " + StateName(st) + ".");
                }
            }

            if (changed)
            {
                SetEnemyStates(i, set);
            }
        }
    }

    private bool TickOne((bool Hero, int Id, int State) pKey)
    {
        var def = FindState(pKey.State);
        var hold = Field(def, "hold_turn", 0);
        var chance = Field(def, "auto_release_prob", 0);
        _stateAge.TryGetValue(pKey, out var age);
        _stateAge[pKey] = ++age;
        return chance > 0 && age >= hold && _random.Next(100) < chance;
    }

    /// <summary>Percent multiplier of a skill's elements against an enemy.</summary>
    private int ElementRateForEnemy(Godot.Collections.Dictionary pSkill, int pIndex)
    {
        var flags = RawField(pSkill, 0x2C);
        if (flags == null || !flags.Any(f => f != 0))
        {
            return 100;
        }

        var enemy = FindEnemy(Int(_state.TroopMembers[pIndex], "enemy_id"));
        var ranks = RawField(enemy, 0x22);
        var best = int.MinValue;
        for (var i = 0; i < flags.Length; i++)
        {
            if (flags[i] == 0)
            {
                continue;
            }

            var rank = ranks != null && i < ranks.Length ? ranks[i] : HeroDefaultRank;
            rank = Math.Clamp(rank, 0, 4);
            best = Math.Max(best, Field(Find("attributes", i + 1), RateKeys[rank], DefaultAttributeRates[rank]));
        }

        return best == int.MinValue ? 100 : best;
    }
}
