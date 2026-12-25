using System.Collections.Generic;
using UniversalRPG.Core;

namespace UniversalRPG.Rm2k.Parser;

/// <summary>A database common event: callable from any page, and automatic or parallel when its trigger says so.</summary>
public sealed record Rm2kCommonEvent
{
    public const int TriggerCall = 0;
    public const int TriggerAutomatic = 3;
    public const int TriggerParallel = 4;

    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Trigger { get; init; }
    public bool UsesSwitch { get; init; }
    public int SwitchId { get; init; } = 1;
    public List<Rm2kMap.EventCommand> Commands { get; init; } = new();
}

/// <summary>
/// Reads the common events of the database (LDB section <c>0x19</c>).
/// </summary>
/// <remarks>
/// Field ids of one entry follow liblcf's CommonEvent: name <c>0x01</c>,
/// trigger <c>0x0B</c>, switch flag <c>0x0C</c>, switch id <c>0x0D</c>, command
/// bytes <c>0x16</c> (size at <c>0x15</c>).
/// </remarks>
public static class Rm2kCommonEvents
{
    public static Godot.Collections.Array<Godot.Collections.Dictionary> Decode(Godot.Collections.Array<Godot.Collections.Dictionary> pObjects)
    {
        var result = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        foreach (var obj in pObjects)
        {
            if (!obj.ContainsKey("fields")) continue;
            var name = "";
            var trigger = 0;
            var flag = false;
            var switchId = 1;
            byte[]? commandBytes = null;
            foreach (var f in (Godot.Collections.Array<Godot.Collections.Dictionary>)obj["fields"])
            {
                if (!f.ContainsKey("data") || f["data"].VariantType != Godot.Variant.Type.PackedByteArray) continue;
                var data = (byte[])f["data"];
                switch (f["id"].AsInt32())
                {
                    case 0x01: name = new LegacyTextDecoder().Decode(data); break;
                    case 0x0B: trigger = ReadNumber(data); break;
                    case 0x0C: flag = ReadNumber(data) != 0; break;
                    case 0x0D: switchId = ReadNumber(data); break;
                    case 0x16: commandBytes = data; break;
                }
            }

            var commands = new Godot.Collections.Array<Godot.Collections.Dictionary>();
            if (commandBytes != null && commandBytes.Length > 0)
            {
                var decoded = Rm2kEventCommandDecoder.Decode(commandBytes);
                if (decoded.Success)
                {
                    foreach (var c in (Godot.Collections.Array<Godot.Collections.Dictionary>)decoded.Data!["commands"])
                    {
                        commands.Add(c);
                    }
                }
            }

            result.Add(new Godot.Collections.Dictionary
            {
                { "id", obj["id"].AsInt32() }, { "name", name }, { "trigger", trigger },
                { "switch_flag", flag }, { "switch_id", switchId }, { "commands", commands },
            });
        }

        return result;
    }

    private static int ReadNumber(byte[] pData)
    {
        var reader = new LcfBinaryReader(pData);
        var value = reader.ReadBer();
        return reader.HasError() ? 0 : value;
    }
}
