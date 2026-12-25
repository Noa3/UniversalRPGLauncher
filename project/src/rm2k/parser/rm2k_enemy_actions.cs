using System.Collections.Generic;

namespace UniversalRPG.Rm2k.Parser;

/// <summary>One entry of an enemy's action list (enemy field <c>0x2A</c>).</summary>
public sealed record Rm2kEnemyAction(
    int Kind, int Basic, int SkillId, int ConditionType,
    int Param1, int Param2, int SwitchId, int Rating)
{
    public const int KindBasic = 0;
    public const int KindSkill = 1;

    public const int BasicAttack = 0;
    public const int BasicDualAttack = 1;
    public const int BasicDefend = 2;
    public const int BasicObserve = 3;
    public const int BasicCharge = 4;
    public const int BasicSelfDestruct = 5;
    public const int BasicEscape = 6;
    public const int BasicNothing = 7;

    public const int ConditionAlways = 0;
    public const int ConditionSwitch = 1;
    public const int ConditionTurn = 2;
    public const int ConditionActors = 3;
    public const int ConditionHp = 4;
    public const int ConditionSp = 5;
    public const int ConditionPartyLevel = 6;
    public const int ConditionPartyFatigue = 7;

    /// <summary>Default rating when the field is absent.</summary>
    public const int DefaultRating = 50;
}

/// <summary>
/// Decodes an enemy's action list. Layout (count, then id + field list per
/// entry) and the value ranges were checked against both pinned TestGame
/// databases: field 1 kind (0 basic, 1 skill), 2 basic action, 3 skill id,
/// 5 condition type, 6/7 condition parameters, 8 switch, 13 rating.
/// </summary>
public static class Rm2kEnemyActions
{
    public const int MaxActions = 100;

    public static bool TryDecode(
        byte[]? pData, out List<Rm2kEnemyAction> pActions, out string pError)
    {
        pActions = new List<Rm2kEnemyAction>();
        pError = "";
        if (pData == null || pData.Length == 0)
        {
            return true;
        }

        var reader = new LcfBinaryReader(pData);
        var count = reader.ReadBer();
        if (reader.HasError() || count < 0 || count > MaxActions)
        {
            pError = "the action count is unreadable or out of bounds";
            return false;
        }

        for (var n = 0; n < count; n++)
        {
            reader.ReadBer(); // element id
            var v = new Dictionary<int, int>();
            for (var f = 0; f < 32; f++)
            {
                var chunk = reader.ReadChunk();
                if (reader.HasError())
                {
                    pError = "action " + n + ": " + reader.ErrorMessage;
                    return false;
                }

                if ((bool)chunk["terminator"])
                {
                    break;
                }

                v[chunk["id"].AsInt32()] =
                    new LcfBinaryReader((byte[])chunk["data"]).ReadSignedBer();
            }

            int Get(int pId, int pDefault) => v.TryGetValue(pId, out var x) ? x : pDefault;
            pActions.Add(new Rm2kEnemyAction(
                Get(0x01, 0), Get(0x02, 0), Get(0x03, 1), Get(0x05, 0),
                Get(0x06, 0), Get(0x07, 0), Get(0x08, 1),
                Get(0x0D, Rm2kEnemyAction.DefaultRating)));
        }

        return true;
    }

    /// <summary>The action list of one enemy database entry.</summary>
    public static List<Rm2kEnemyAction> OfEntry(Godot.Collections.Dictionary? pEnemy)
    {
        if (pEnemy != null && pEnemy.ContainsKey("unknown_fields"))
        {
            foreach (var raw in pEnemy["unknown_fields"].AsGodotArray())
            {
                var f = raw.AsGodotDictionary();
                if (f["id"].AsInt32() == 0x2A
                    && TryDecode((byte[])f["data"], out var list, out _))
                {
                    return list;
                }
            }
        }

        return new List<Rm2kEnemyAction>();
    }
}
