using System;
using System.Collections.Generic;

namespace UniversalRPG.Rm2k.Parser;

/// <summary>
/// One battle event page of a troop: its condition and its commands.
/// </summary>
public sealed record Rm2kTroopPage
{
    /// <summary>Condition flag bits, in the order the LCF flag byte stores them.</summary>
    public const int FlagSwitchA = 1 << 0;
    public const int FlagSwitchB = 1 << 1;
    public const int FlagVariable = 1 << 2;
    public const int FlagTurn = 1 << 3;
    public const int FlagFatigue = 1 << 4;
    public const int FlagEnemyHp = 1 << 5;
    public const int FlagActorHp = 1 << 6;
    public const int FlagTurnEnemy = 1 << 7;
    public const int FlagTurnActor = 1 << 8;
    public const int FlagCommandActor = 1 << 9;

    /// <summary>The page's id (1-based position in the troop).</summary>
    public int Id { get; init; }
    public int Flags { get; init; }
    public int SwitchA { get; init; }
    public int SwitchB { get; init; }
    public int VariableId { get; init; }
    public int VariableValue { get; init; }
    public int TurnA { get; init; }
    public int TurnB { get; init; }
    public int EnemyIndex { get; init; }
    public int EnemyHpMin { get; init; }
    public int EnemyHpMax { get; init; } = 100;
    public int ActorId { get; init; }
    public int ActorHpMin { get; init; }
    public int ActorHpMax { get; init; } = 100;
    public int FatigueMin { get; init; }
    public int FatigueMax { get; init; } = 100;
    public int CommandActorId { get; init; } = 1;
    public int CommandId { get; init; } = 1;
    public int TurnEnemyId { get; init; }
    public int TurnEnemyA { get; init; }
    public int TurnEnemyB { get; init; }
    public int TurnActorId { get; init; } = 1;
    public int TurnActorA { get; init; }
    public int TurnActorB { get; init; }

    /// <summary>The decoded commands; may be empty.</summary>
    public List<Godot.Collections.Dictionary> Commands { get; init; } = new();
}

/// <summary>
/// Decodes field <c>0x0B</c> of a troop: an array of battle event pages.
/// </summary>
/// <remarks>
/// The wire layout is: BER element count, then per element a BER id and a
/// field list ended by a zero id. Fields of a page: <c>0x02</c> condition (a
/// nested field list), <c>0x0B</c> command byte size, <c>0x0C</c> commands.
/// A fixture check against the pinned EasyRPG TestGame database shows this
/// layout (<c>01 01 | 02 04 01 01 08 00 | 0B 01 04 | 0C 04 ... | 00</c>).
/// The older single-page <see cref="Rm2kTroopPageDecoder"/> is kept for its
/// callers; the runtime uses this one.
/// </remarks>
public static class Rm2kTroopPages
{
    public const int MaxPages = 1000;

    public static bool TryDecode(
        byte[] pData, out List<Rm2kTroopPage> pPages, out string pError)
    {
        pPages = new List<Rm2kTroopPage>();
        pError = "";
        if (pData == null || pData.Length == 0)
        {
            return true; // a troop without pages is allowed
        }

        var reader = new LcfBinaryReader(pData);
        var count = reader.ReadBer();
        if (reader.HasError() || count < 0 || count > MaxPages)
        {
            pError = "the page count is unreadable or out of bounds";
            return false;
        }

        for (var n = 0; n < count; n++)
        {
            var id = reader.ReadBer();
            if (reader.HasError())
            {
                pError = "page " + n + ": " + reader.ErrorMessage;
                return false;
            }

            byte[]? condition = null;
            byte[]? commands = null;
            for (var f = 0; f < 64; f++)
            {
                var chunk = reader.ReadChunk();
                if (reader.HasError())
                {
                    pError = "page " + id + ": " + reader.ErrorMessage;
                    return false;
                }

                if ((bool)chunk["terminator"])
                {
                    break;
                }

                switch (chunk["id"].AsInt32())
                {
                    case 0x02: condition = (byte[])chunk["data"]; break;
                    case 0x0C: commands = (byte[])chunk["data"]; break;
                }
            }

            var cond = ReadCondition(condition);
            var list = new List<Godot.Collections.Dictionary>();
            if (commands != null && commands.Length > 0)
            {
                var decoded = Rm2kEventCommandDecoder.Decode(commands);
                if (!decoded.Success)
                {
                    pError = "page " + id + ": "
                        + (decoded.Error?.Describe() ?? "commands unreadable");
                    return false;
                }

                foreach (var c in (Godot.Collections.Array<Godot.Collections.Dictionary>)
                    decoded.Data["commands"])
                {
                    list.Add(c);
                }
            }

            pPages.Add(cond with { Commands = list, Id = id });
        }

        return true;
    }

    private static Rm2kTroopPage ReadCondition(byte[]? pData)
    {
        var flags = 0;
        var v = new Dictionary<int, int>();
        if (pData != null)
        {
            var r = new LcfBinaryReader(pData);
            for (var i = 0; i < 64 && !r.IsEof(); i++)
            {
                var chunk = r.ReadChunk();
                if (r.HasError() || (bool)chunk["terminator"])
                {
                    break;
                }

                var data = (byte[])chunk["data"];
                var id = chunk["id"].AsInt32();
                if (id == 0x01)
                {
                    for (var b = 0; b < data.Length && b < 4; b++)
                    {
                        flags |= data[b] << (8 * b);
                    }
                }
                else
                {
                    var br = new LcfBinaryReader(data);
                    v[id] = br.ReadSignedBer();
                }
            }
        }

        int Get(int pId, int pDefault) => v.TryGetValue(pId, out var x) ? x : pDefault;
        return new Rm2kTroopPage
        {
            Flags = flags,
            SwitchA = Get(0x02, 1),
            SwitchB = Get(0x03, 1),
            VariableId = Get(0x04, 1),
            VariableValue = Get(0x05, 0),
            TurnA = Get(0x06, 0),
            TurnB = Get(0x07, 0),
            EnemyIndex = Get(0x0A, 0),
            EnemyHpMin = Get(0x0B, 0),
            EnemyHpMax = Get(0x0C, 100),
            ActorId = Get(0x0D, 1),
            ActorHpMin = Get(0x0E, 0),
            ActorHpMax = Get(0x0F, 100),
            FatigueMin = Get(0x08, 0),
            FatigueMax = Get(0x09, 100),
            CommandActorId = Get(0x16, 1),
            CommandId = Get(0x17, 1),
            TurnEnemyId = Get(0x10, 0),
            TurnEnemyA = Get(0x11, 0),
            TurnEnemyB = Get(0x12, 0),
            TurnActorId = Get(0x13, 1),
            TurnActorA = Get(0x14, 0),
            TurnActorB = Get(0x15, 0),
        };
    }
}
