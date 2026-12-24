using System;
using System.Collections.Generic;
using UniversalRPG.Rm2k.Parser;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>One cell of an animation frame: a square of the animation sheet.</summary>
public sealed record Rm2kAnimationCell(int CellId, int X, int Y, int Zoom, int Transparency);

/// <summary>A timing row: at this frame a sound is played.</summary>
public sealed record Rm2kAnimationSound(int Frame, string Name, int Volume, int Tempo, int Balance);

/// <summary>
/// A battle animation of the database (field ids from liblcf, MIT; checked
/// against the TestGame fixtures). The sheet is <c>Battle/</c>, or
/// <c>Battle2/</c> when <see cref="Large"/>.
/// </summary>
public sealed record Rm2kBattleAnimation(
    int Id, string Sheet, bool Large, int Scope, int Position,
    IReadOnlyList<IReadOnlyList<Rm2kAnimationCell>> Frames,
    IReadOnlyList<Rm2kAnimationSound> Sounds)
{
    /// <summary>
    /// APPROXIMATION: cells are 96x96 in a sheet of 5 columns (Battle), 128x128
    /// in 5 columns (Battle2). Not measured against a real sheet.
    /// </summary>
    public int CellSize => Large ? 128 : 96;

    /// <summary>
    /// APPROXIMATION: one animation frame lasts this many engine frames.
    /// </summary>
    public const int EngineFramesPerFrame = 3;
}

/// <summary>One pose of a battle charset set (2003): a 48x48 figure in BattleCharSet.</summary>
public sealed record Rm2kBattlerPose(string Sheet, int Index, int AnimationType, int AnimationId);

/// <summary>Reads animations and battler animations out of the parsed database.</summary>
public static class Rm2kBattleAnimations
{
    public static Dictionary<int, Rm2kBattleAnimation> LoadAnimations(Godot.Collections.Dictionary? pBank)
    {
        var result = new Dictionary<int, Rm2kBattleAnimation>();
        if (pBank == null || !pBank.ContainsKey("animations"))
        {
            return result;
        }

        foreach (var entry in (Godot.Collections.Array<Godot.Collections.Dictionary>)pBank["animations"])
        {
            var id = entry["id"].AsInt32();
            var raw = RawFields(entry);
            var frames = new List<IReadOnlyList<Rm2kAnimationCell>>();
            if (raw != null && Rm2kAnimationZelle.TryDecode(raw, out var decoded, out _))
            {
                foreach (var frame in decoded)
                {
                    var cells = new List<Rm2kAnimationCell>();
                    foreach (var c in frame)
                    {
                        if (Get(c, "valid", 1) == 0)
                        {
                            continue;
                        }

                        cells.Add(new Rm2kAnimationCell(
                            Get(c, "cell_id", 0), Get(c, "x", 0), Get(c, "y", 0),
                            Get(c, "zoom", 100), Get(c, "transparency", 0)));
                    }

                    frames.Add(cells);
                }
            }

            result[id] = new Rm2kBattleAnimation(
                id, entry.ContainsKey("animation_name") ? entry["animation_name"].AsString() : "",
                Get(entry, "large", 0) != 0, Get(entry, "scope", 0), Get(entry, "position", 2),
                frames, ReadSounds(raw));
        }

        return result;
    }

    /// <summary>BattlerAnimation id to its poses (chunk 0x20, field 0x0A, pose fields 0x02..0x05).</summary>
    public static Dictionary<int, List<Rm2kBattlerPose>> LoadBattlers(Godot.Collections.Dictionary? pBank)
    {
        var result = new Dictionary<int, List<Rm2kBattlerPose>>();
        if (pBank == null || !pBank.ContainsKey("battler_animation_objects"))
        {
            return result;
        }

        foreach (var obj in (Godot.Collections.Array<Godot.Collections.Dictionary>)pBank["battler_animation_objects"])
        {
            var poses = new List<Rm2kBattlerPose>();
            foreach (var field in (Godot.Collections.Array<Godot.Collections.Dictionary>)obj["fields"])
            {
                if (field["id"].AsInt32() == 0x0A)
                {
                    ReadPoses((byte[])field["data"], poses);
                }
            }

            result[obj["id"].AsInt32()] = poses;
        }

        return result;
    }

    /// <summary>
    /// The 2003 battle data of an actor: battler animation id (0x3E) and the
    /// battle position (0x3B, 0x3C; liblcf defaults 220 and 120). Animation id
    /// 0 means the actor has none (RPG Maker 2000).
    /// </summary>
    public static (int AnimationId, int X, int Y) ActorBattleInfo(Godot.Collections.Dictionary? pBank, int pActorId)
    {
        int anim = 0, x = 220, y = 120;
        if (pBank == null || !pBank.ContainsKey("actors"))
        {
            return (anim, x, y);
        }

        foreach (var actor in (Godot.Collections.Array<Godot.Collections.Dictionary>)pBank["actors"])
        {
            if (actor["id"].AsInt32() != pActorId)
            {
                continue;
            }

            anim = Get(actor, "battler_animation", 0);
            var raw = RawFields(actor);
            if (raw != null)
            {
                foreach (var field in raw)
                {
                    var id = field["id"].AsInt32();
                    if (id == 0x3B) x = Number((byte[])field["data"]);
                    else if (id == 0x3C) y = Number((byte[])field["data"]);
                    else if (id == 0x3E && anim == 0) anim = Number((byte[])field["data"]);
                }
            }

            break;
        }

        return (anim, x, y);
    }

    private static void ReadPoses(byte[] pData, List<Rm2kBattlerPose> pPoses)
    {
        var reader = new LcfBinaryReader(pData);
        var count = reader.ReadBer();
        for (var i = 0; i < count && !reader.IsEof() && !reader.HasError(); i++)
        {
            reader.ReadBer(); // element id
            string sheet = "";
            int index = 0, type = 0, anim = 1;
            while (!reader.IsEof())
            {
                var fieldId = reader.ReadBer();
                if (fieldId == 0 || reader.HasError())
                {
                    break;
                }

                var length = reader.ReadBer();
                if (length < 0)
                {
                    return;
                }

                var bytes = reader.ReadBytes(length);
                switch (fieldId)
                {
                    case 0x02: sheet = System.Text.Encoding.Latin1.GetString(bytes); break;
                    case 0x03: index = Number(bytes); break;
                    case 0x04: type = Number(bytes); break;
                    case 0x05: anim = Number(bytes); break;
                }
            }

            pPoses.Add(new Rm2kBattlerPose(sheet, index, type, anim));
        }
    }

    private static List<Rm2kAnimationSound> ReadSounds(Godot.Collections.Array<Godot.Collections.Dictionary>? pRaw)
    {
        var sounds = new List<Rm2kAnimationSound>();
        if (pRaw == null)
        {
            return sounds;
        }

        foreach (var field in pRaw)
        {
            if (field["id"].AsInt32() != 0x06)
            {
                continue;
            }

            var reader = new LcfBinaryReader((byte[])field["data"]);
            var count = reader.ReadBer();
            for (var i = 0; i < count && !reader.IsEof() && !reader.HasError(); i++)
            {
                reader.ReadBer(); // element id
                int frame = 0;
                string name = "";
                int volume = 100, tempo = 100, balance = 50;
                while (!reader.IsEof())
                {
                    var fieldId = reader.ReadBer();
                    if (fieldId == 0 || reader.HasError())
                    {
                        break;
                    }

                    var length = reader.ReadBer();
                    if (length < 0)
                    {
                        return sounds;
                    }

                    var bytes = reader.ReadBytes(length);
                    if (fieldId == 0x01)
                    {
                        frame = Number(bytes);
                    }
                    else if (fieldId == 0x02)
                    {
                        var sound = new LcfBinaryReader(bytes);
                        while (!sound.IsEof())
                        {
                            var sid = sound.ReadBer();
                            if (sid == 0 || sound.HasError())
                            {
                                break;
                            }

                            var slen = sound.ReadBer();
                            var sbytes = sound.ReadBytes(slen);
                            if (sound.HasError())
                            {
                                break;
                            }

                            if (sid == 0x01) name = System.Text.Encoding.Latin1.GetString(sbytes);
                            else if (sid == 0x03) volume = Number(sbytes);
                            else if (sid == 0x04) tempo = Number(sbytes);
                            else if (sid == 0x05) balance = Number(sbytes);
                        }
                    }
                }

                if (name.Length > 0 && name != "(OFF)")
                {
                    sounds.Add(new Rm2kAnimationSound(frame, name, volume, tempo, balance));
                }
            }
        }

        return sounds;
    }

    private static int Number(byte[] pBytes)
    {
        var reader = new LcfBinaryReader(pBytes);
        return reader.ReadBer();
    }

    private static Godot.Collections.Array<Godot.Collections.Dictionary>? RawFields(Godot.Collections.Dictionary pEntry) =>
        pEntry.ContainsKey("unknown_fields")
            ? (Godot.Collections.Array<Godot.Collections.Dictionary>)pEntry["unknown_fields"] : null;

    private static int Get(Godot.Collections.Dictionary pDict, string pKey, int pDefault)
    {
        if (!pDict.ContainsKey(pKey))
        {
            return pDefault;
        }

        var v = pDict[pKey];
        return v.VariantType == Godot.Variant.Type.Bool ? (v.AsBool() ? 1 : 0) : v.AsInt32();
    }
}
