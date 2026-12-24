using System.Collections.Generic;
using UniversalRPG.Rm2k.Parser;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// Reads the 2003 battle command settings of the database: the battle type
/// (field 0x07 of the battle commands chunk: 0 traditional, 1 alternative,
/// 2 gauge) and the command list (id, name, type; type enum from liblcf:
/// 0 attack, 1 skill, 2 subskill, 3 defense, 4 item, 5 escape, 6 special).
/// </summary>
public static class Rm2kBattleCommands
{
    public const int TypeGauge = 2;

    private static byte[]? Field(Godot.Collections.Dictionary pBank, int pId)
    {
        if (pBank.ContainsKey("battle_commands")
            && pBank["battle_commands"].VariantType == Godot.Variant.Type.Dictionary)
        {
            var section = pBank["battle_commands"].AsGodotDictionary();
            if (section.ContainsKey("unknown_fields"))
            {
                foreach (var raw in section["unknown_fields"].AsGodotArray())
                {
                    var f = raw.AsGodotDictionary();
                    if (f["id"].AsInt32() == pId)
                    {
                        return (byte[])f["data"];
                    }
                }
            }
        }

        return null;
    }

    public static bool IsGauge(Godot.Collections.Dictionary pBank)
    {
        var data = Field(pBank, 0x07);
        return data != null && data.Length > 0
            && new LcfBinaryReader(data).ReadSignedBer() == TypeGauge;
    }

    /// <summary>Command id to command type.</summary>
    public static Dictionary<int, int> Types(Godot.Collections.Dictionary pBank)
    {
        var map = new Dictionary<int, int>();
        var data = Field(pBank, 0x0A);
        if (data == null || data.Length == 0)
        {
            return map;
        }

        var r = new LcfBinaryReader(data);
        var count = r.ReadBer();
        for (var n = 0; n < count && !r.HasError() && n < 100; n++)
        {
            var id = r.ReadBer();
            var type = 0;
            for (var f = 0; f < 16; f++)
            {
                var c = r.ReadChunk();
                if (r.HasError() || (bool)c["terminator"])
                {
                    break;
                }

                if (c["id"].AsInt32() == 0x02)
                {
                    type = new LcfBinaryReader((byte[])c["data"]).ReadSignedBer();
                }
            }

            map[id] = type;
        }

        return map;
    }
}
