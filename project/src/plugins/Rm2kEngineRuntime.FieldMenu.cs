using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UniversalRPG.Web;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Plugins;

/// <summary>
/// The field menus of RM2000/2003: Item, Skill and Equip with their lists and targets.
/// Approximations (not measured against the original): the category split of the item list, healing of a skill uses power + spirit share,
/// equipment is not restricted by class, and nothing is shown for stat changes beyond the names.
/// </summary>
public sealed partial class Rm2kEngineRuntime
{
    private const int MedicineType = 6;
    private readonly Stack<(IReadOnlyList<string> Commands, IReadOnlyList<string> Symbols, int Index)> _fieldBack = new();
    private int _fieldItem, _fieldHero, _fieldSkill, _fieldSlot;
    private string _fieldKind = "", _fieldCategory = "all";

    /// <summary>One step back in a field menu: to the previous list, or out of the submenu. Returns false when no submenu is open.</summary>
    public bool BackMenu()
    {
        if (CurrentMenu == Rm2kMenuState.Closed) return false;
        if (CurrentMenu == Rm2kMenuState.Main) { CloseMenu(); return true; }
        if (_fieldBack.Count > 0)
        {
            var (commands, symbols, index) = _fieldBack.Pop();
            _subMenuCommands = commands; _subMenuSymbols = symbols; _subMenuIndex = index;
            return true;
        }
        CloseSubMenu();
        return true;
    }

    private Godot.Collections.Dictionary? DbEntry(string pTable, int pId)
    {
        if (Simulation.DatabaseData == null || !Simulation.DatabaseData.ContainsKey(pTable)) return null;
        foreach (var raw in Simulation.DatabaseData[pTable].AsGodotArray())
        {
            var entry = raw.AsGodotDictionary();
            if (entry.ContainsKey("id") && entry["id"].AsInt32() == pId) return entry;
        }
        return null;
    }

    private static int Fld(Godot.Collections.Dictionary? pEntry, string pName, int pDefault = 0)
        => pEntry != null && pEntry.ContainsKey(pName) ? pEntry[pName].AsInt32() : pDefault;

    private string DbName(string pTable, int pId)
    {
        var entry = DbEntry(pTable, pId);
        return entry != null && entry.ContainsKey("name") ? entry["name"].AsString() : pTable + " " + pId;
    }

    private string HeroLabel(int pHeroId)
    {
        var v = Simulation.GetOrCreateActorValues(pHeroId);
        var name = Simulation.GetActorName(pHeroId);
        if (string.IsNullOrEmpty(name)) name = "Hero " + pHeroId;
        return $"{name}  HP {Simulation.GetActorCurrentHp(pHeroId)}/{v.BaseMaxHp}  SP {Simulation.GetActorCurrentSp(pHeroId)}/{v.BaseMaxSp}";
    }

    /// <summary>Replaces the list; remembers the old one so Cancel goes one step back.</summary>
    private void ShowList(List<string> pCommands, List<string> pSymbols, bool pPush)
    {
        if (pPush) _fieldBack.Push((_subMenuCommands, _subMenuSymbols, _subMenuIndex));
        _subMenuCommands = pCommands; _subMenuSymbols = pSymbols; _subMenuIndex = 0;
    }

    private void ShowHeroList(string pKind, bool pPush)
    {
        _fieldKind = pKind;
        var cmds = new List<string>(); var syms = new List<string>();
        for (var i = 0; i < Simulation.PartyMemberIds.Count; i++) { cmds.Add(HeroLabel(Simulation.PartyMemberIds[i])); syms.Add("h:" + i); }
        ShowList(cmds, syms, pPush);
    }

    /// <summary>Handles a chosen entry of the Item, Skill or Equip submenu. Returns true when it was one of the field menu entries.</summary>
    private bool HandleFieldMenuChoice(string pSymbol)
    {
        if (CurrentMenu == Rm2kMenuState.Item)
        {
            if (pSymbol is "items" or "weapons" or "armors" or "keyItems" or "all") { ShowItemList(pSymbol, true); return true; }
            if (pSymbol.StartsWith("i:")) { UseItemOn(pSymbol); return true; }
            if (pSymbol.StartsWith("h:")) { ApplyItemToHero(int.Parse(pSymbol[2..])); return true; }
        }
        else if (CurrentMenu == Rm2kMenuState.Status)
        {
            if (pSymbol == "status") { ShowHeroList("status", true); return true; }
            if (pSymbol.StartsWith("h:")) { ShowStatus(int.Parse(pSymbol[2..])); return true; }
            return pSymbol == "none";
        }
        else if (CurrentMenu == Rm2kMenuState.Formation)
        {
            if (pSymbol == "formation") { ShowFormation(-1, false); return true; }
            if (pSymbol.StartsWith("h:")) { PickFormation(int.Parse(pSymbol[2..])); return true; }
        }
        else if (CurrentMenu == Rm2kMenuState.Skill)
        {
            if (pSymbol == "skills") { ShowHeroList("skill", true); return true; }
            if (pSymbol.StartsWith("h:") && _fieldKind == "skill") { ShowSkillList(int.Parse(pSymbol[2..])); return true; }
            if (pSymbol.StartsWith("s:")) { _fieldSkill = int.Parse(pSymbol[2..]); ShowHeroList("skilltarget", true); return true; }
            if (pSymbol.StartsWith("h:") && _fieldKind == "skilltarget") { ApplySkillToHero(int.Parse(pSymbol[2..])); return true; }
        }
        else if (CurrentMenu == Rm2kMenuState.Equip)
        {
            if (pSymbol == "equip") { ShowHeroList("equip", true); return true; }
            if (pSymbol == "optimize" || pSymbol == "clear")
            {
                foreach (var id in Simulation.PartyMemberIds) { if (pSymbol == "clear") ClearEquipment(id); else OptimizeEquipment(id); }
                Simulation.AddDiagnostic(pSymbol == "clear" ? "equipment cleared" : "equipment optimized");
                return true;
            }
            if (pSymbol.StartsWith("h:") && _fieldKind == "equip") { _fieldHero = int.Parse(pSymbol[2..]); ShowSlotList(true); return true; }
            if (pSymbol.StartsWith("e:")) { _fieldSlot = int.Parse(pSymbol[2..]); ShowEquipCandidates(); return true; }
            if (pSymbol.StartsWith("q:")) { Equip(int.Parse(pSymbol[2..])); return true; }
        }
        return false;
    }

    // ---- items -------------------------------------------------------------

    private static bool InCategory(string pCategory, int pType) => pCategory switch
    {
        "weapons" => pType == 1,
        "armors" => pType is >= 2 and <= 5,
        "items" => pType == 0 || pType >= 6,
        "keyItems" => pType == 0 || pType == 10,
        _ => true,
    };

    private void ShowItemList(string pCategory, bool pPush)
    {
        _fieldKind = pCategory; _fieldCategory = pCategory;
        var cmds = new List<string>(); var syms = new List<string>();
        foreach (var entry in Simulation.ItemCounts.OrderBy(e => e.Key))
        {
            if (entry.Value <= 0) continue;
            var item = DbEntry("items", entry.Key);
            if (item == null || !InCategory(pCategory, Fld(item, "type"))) continue;
            cmds.Add($"{DbName("items", entry.Key)}  x{entry.Value}"); syms.Add("i:" + entry.Key);
        }
        if (cmds.Count == 0) { cmds.Add("(no items)"); syms.Add("none"); }
        ShowList(cmds, syms, pPush);
    }

    private void UseItemOn(string pSymbol)
    {
        _fieldItem = int.Parse(pSymbol[2..]);
        var item = DbEntry("items", _fieldItem);
        if (Fld(item, "type") != MedicineType) { Simulation.AddDiagnostic(DbName("items", _fieldItem) + " cannot be used here"); return; }
        ShowHeroList("itemtarget", true);
    }

    private void ApplyItemToHero(int pIndex)
    {
        if (pIndex < 0 || pIndex >= Simulation.PartyMemberIds.Count) return;
        if (!Simulation.ItemCounts.TryGetValue(_fieldItem, out var count) || count <= 0) return;
        var item = DbEntry("items", _fieldItem);
        var heroId = Simulation.PartyMemberIds[pIndex];
        var values = Simulation.GetOrCreateActorValues(heroId);
        var hp = Simulation.GetActorCurrentHp(heroId); var sp = Simulation.GetActorCurrentSp(heroId);
        var healHp = Fld(item, "recover_hp") + values.BaseMaxHp * Fld(item, "recover_hp_rate") / 100;
        var healSp = Fld(item, "recover_sp") + values.BaseMaxSp * Fld(item, "recover_sp_rate") / 100;
        var koOnly = Fld(item, "ko_only") != 0;
        var dead = hp <= 0;
        if (!UsableBy(item, heroId) || dead != koOnly && (dead || koOnly)) { Simulation.AddDiagnostic("no effect"); return; }
        var cure = StatesFromFlags(RawItemField(item, 0x40));
        var conditions = Simulation.ConditionsOf(heroId);
        var cured = cure.Where(st => conditions.Contains(st)).ToList();
        int newHp, newSp = Math.Clamp(sp + healSp, sp, Math.Max(sp, values.BaseMaxSp));
        if (dead) newHp = Math.Clamp(Math.Max(1, healHp), 1, Math.Max(1, values.BaseMaxHp));   // revive: at least 1 HP
        else newHp = Math.Clamp(hp + healHp, hp, Math.Max(hp, values.BaseMaxHp));
        if (newHp == hp && newSp == sp && cured.Count == 0) { Simulation.AddDiagnostic("no effect"); return; }
        Simulation.CurrentHp[heroId] = newHp; Simulation.CurrentSp[heroId] = newSp;
        foreach (var st in cured) conditions.Remove(st);
        if (dead) conditions.Remove(1);
        Simulation.ItemCounts[_fieldItem] = count - 1;
        Simulation.AddDiagnostic($"{DbName("items", _fieldItem)} used: HP {hp}->{newHp}, SP {sp}->{newSp}");
        RefreshHeroTargetList(pIndex);
        if (count - 1 <= 0)
        {
            // the item is used up: back to a fresh item list
            if (_fieldBack.Count > 0) _fieldBack.Pop();
            ShowItemList(_fieldCategory, false);
        }
    }

    private void RefreshHeroTargetList(int pKeep)
    {
        var cmds = new List<string>(); var syms = new List<string>();
        for (var i = 0; i < Simulation.PartyMemberIds.Count; i++) { cmds.Add(HeroLabel(Simulation.PartyMemberIds[i])); syms.Add("h:" + i); }
        _subMenuCommands = cmds; _subMenuSymbols = syms; _subMenuIndex = Math.Min(pKeep, cmds.Count - 1);
    }

    // ---- skills ------------------------------------------------------------

    private void ShowSkillList(int pHeroIndex)
    {
        if (pHeroIndex < 0 || pHeroIndex >= Simulation.PartyMemberIds.Count) return;
        _fieldHero = pHeroIndex;
        var heroId = Simulation.PartyMemberIds[pHeroIndex];
        var maxSp = Simulation.GetOrCreateActorValues(heroId).BaseMaxSp;
        var cmds = new List<string>(); var syms = new List<string>();
        foreach (var id in Simulation.SkillsOf(heroId).OrderBy(i => i))
        {
            var skill = DbEntry("skills", id);
            if (skill == null) continue;
            cmds.Add($"{DbName("skills", id)}  {Rm2kFertigkeitKosten.Kosten(skill, maxSp)} SP"); syms.Add("s:" + id);
        }
        if (cmds.Count == 0) { cmds.Add("(no skills)"); syms.Add("none"); }
        ShowList(cmds, syms, true);
    }

    private void ApplySkillToHero(int pTargetIndex)
    {
        var skill = DbEntry("skills", _fieldSkill);
        if (skill == null || pTargetIndex < 0 || pTargetIndex >= Simulation.PartyMemberIds.Count) return;
        var casterId = Simulation.PartyMemberIds[_fieldHero];
        var casterValues = Simulation.GetOrCreateActorValues(casterId);
        // Normal skills on allies: HP recovery, curing states, reviving (teleport/escape/switch skills are not implemented).
        var reverse = Fld(skill, "reverse_state_effect") != 0;
        var skillStates = StatesFromFlags(RawItemField(skill, 0x2A));
        var restoresHp = Fld(skill, "affect_hp") != 0;
        if (Fld(skill, "type") != 0 || Rm2kFertigkeitZiel.ZieltAufGegner(Fld(skill, "scope")) || !(restoresHp || reverse && skillStates.Count > 0))
        {
            Simulation.AddDiagnostic(DbName("skills", _fieldSkill) + " cannot be used here"); return;
        }
        var revives = reverse && skillStates.Contains(1);
        var targetDead = Simulation.GetActorCurrentHp(Simulation.PartyMemberIds[pTargetIndex]) <= 0;
        if (targetDead && !revives || !targetDead && revives && skillStates.Count == 1 && !restoresHp)
        {
            Simulation.AddDiagnostic("no effect"); return;
        }
        var cost = Rm2kFertigkeitKosten.Kosten(skill, casterValues.BaseMaxSp);
        var sp = Simulation.GetActorCurrentSp(casterId);
        if (cost > sp) { Simulation.AddDiagnostic("too little SP"); return; }
        var spirit = casterValues.GetParameter(Rm2kActorValues.ParameterSpirit);
        var heal = Math.Max(0, Fld(skill, "power") + spirit * Fld(skill, "magical_rate", 3) / 40);
        var targets = Fld(skill, "scope") == Rm2kFertigkeitZiel.ScopeParty ? Enumerable.Range(0, Simulation.PartyMemberIds.Count).ToList() : new List<int> { pTargetIndex };
        foreach (var t in targets)
        {
            var id = Simulation.PartyMemberIds[t];
            var hp = Simulation.GetActorCurrentHp(id); var max = Simulation.GetOrCreateActorValues(id).BaseMaxHp;
            var cond = Simulation.ConditionsOf(id);
            if (hp > 0 && restoresHp) Simulation.CurrentHp[id] = Math.Clamp(hp + heal, hp, Math.Max(hp, max));
            else if (hp <= 0 && revives) { Simulation.CurrentHp[id] = Math.Clamp(Math.Max(1, restoresHp ? heal : 1), 1, Math.Max(1, max)); cond.Remove(1); }
            if (reverse) foreach (var st in skillStates) if (st != 1) cond.Remove(st);
        }
        Simulation.CurrentSp[casterId] = sp - cost;
        Simulation.AddDiagnostic($"{DbName("skills", _fieldSkill)} used, +{heal} HP");
        RefreshHeroTargetList(pTargetIndex);
    }

    // ---- equipment ----------------------------------------------------------

    private static readonly string[] SlotNames = { "Weapon", "Shield", "Armor", "Helmet", "Accessory" };

    private void ShowSlotList(bool pPush)
    {
        if (_fieldHero < 0 || _fieldHero >= Simulation.PartyMemberIds.Count) return;
        var heroId = Simulation.PartyMemberIds[_fieldHero];
        var cmds = new List<string>(); var syms = new List<string>();
        for (var s = 0; s < SlotNames.Length; s++)
        {
            var id = Simulation.GetEquipment(heroId, (GameSimulationState.EquipmentSlot)s);
            cmds.Add($"{SlotNames[s]}: {(id > 0 ? DbName("items", id) : "-")}"); syms.Add("e:" + s);
        }
        ShowList(cmds, syms, pPush);
    }

    private void ShowEquipCandidates()
    {
        var cmds = new List<string> { "(remove)" }; var syms = new List<string> { "q:0" };
        foreach (var entry in Simulation.ItemCounts.OrderBy(e => e.Key))
        {
            if (entry.Value <= 0) continue;
            var item = DbEntry("items", entry.Key);
            if (Fld(item, "type") != _fieldSlot + 1 || !UsableBy(item, Simulation.PartyMemberIds[_fieldHero])) continue;
            cmds.Add($"{DbName("items", entry.Key)} x{entry.Value}  {Delta(Simulation.GetEquipment(Simulation.PartyMemberIds[_fieldHero], (GameSimulationState.EquipmentSlot)_fieldSlot), entry.Key)}"); syms.Add("q:" + entry.Key);
        }
        ShowList(cmds, syms, true);
    }

    private void Equip(int pItemId)
    {
        var heroId = Simulation.PartyMemberIds[_fieldHero];
        var slot = (GameSimulationState.EquipmentSlot)_fieldSlot;
        var old = Simulation.GetEquipment(heroId, slot);
        if (pItemId > 0)
        {
            if (!Simulation.ItemCounts.TryGetValue(pItemId, out var have) || have <= 0 || !UsableBy(DbEntry("items", pItemId), heroId)) return;
            Simulation.ItemCounts[pItemId] = have - 1;
        }
        if (old > 0) Simulation.ItemCounts[old] = (Simulation.ItemCounts.TryGetValue(old, out var c) ? c : 0) + 1;
        Simulation.ChangeEquipment(heroId, slot, pItemId);
        Simulation.AddDiagnostic("equipment changed");
        BackMenu(); ShowSlotListInPlace();
    }

    private void ShowSlotListInPlace()
    {
        var keep = _fieldSlot;
        ShowSlotList(false);
        _subMenuIndex = keep;
    }

    private void ClearEquipment(int pHeroId)
    {
        foreach (var slot in new[] { GameSimulationState.EquipmentSlot.Weapon, GameSimulationState.EquipmentSlot.Shield, GameSimulationState.EquipmentSlot.Armor, GameSimulationState.EquipmentSlot.Helmet, GameSimulationState.EquipmentSlot.Accessory })
        {
            var id = Simulation.GetEquipment(pHeroId, slot);
            if (id <= 0) continue;
            Simulation.ItemCounts[id] = (Simulation.ItemCounts.TryGetValue(id, out var c) ? c : 0) + 1;
            Simulation.ChangeEquipment(pHeroId, slot, 0);
        }
    }

    // ---- helpers for the extra menus ----------------------------------------

    private static byte[]? RawItemField(Godot.Collections.Dictionary? pEntry, int pField)
    {
        if (pEntry == null || !pEntry.ContainsKey("unknown_fields")) return null;
        foreach (var raw in pEntry["unknown_fields"].AsGodotArray())
        {
            var f = raw.AsGodotDictionary();
            if (f["id"].AsInt32() == pField) return (byte[])f["data"];
        }
        return null;
    }

    private static List<int> StatesFromFlags(byte[]? pFlags)
    {
        var list = new List<int>();
        for (var i = 0; pFlags != null && i < pFlags.Length; i++) if (pFlags[i] != 0) list.Add(i + 1);
        return list;
    }

    /// <summary>Who may use or wear an item: the item's actor list (field 0x3E); no list means everybody.</summary>
    private static bool UsableBy(Godot.Collections.Dictionary? pItem, int pActorId)
    {
        var set = RawItemField(pItem, 0x3E);
        return set == null || set.Length == 0 || !set.Any(b => b != 0) || pActorId - 1 < set.Length && set[pActorId - 1] != 0;
    }

    private static readonly string[] PointKeys = { "atk_points1", "def_points1", "spi_points1", "agi_points1" };

    private int Points(int pItemId, string pKey) => pItemId > 0 ? Fld(DbEntry("items", pItemId), pKey) : 0;

    private string Delta(int pOldId, int pNewId)
        => string.Join(" ", PointKeys.Select((k, i) => { var d = Points(pNewId, k) - Points(pOldId, k); return "ADSG"[i] + (d >= 0 ? "+" : "") + d; }));

    private int EquipBonus(int pHeroId, string pKey)
    {
        var total = 0;
        foreach (GameSimulationState.EquipmentSlot slot in new[] { GameSimulationState.EquipmentSlot.Weapon, GameSimulationState.EquipmentSlot.Shield, GameSimulationState.EquipmentSlot.Armor, GameSimulationState.EquipmentSlot.Helmet, GameSimulationState.EquipmentSlot.Accessory })
            total += Points(Simulation.GetEquipment(pHeroId, slot), pKey);
        return total;
    }

    private void ShowStatus(int pIndex)
    {
        if (pIndex < 0 || pIndex >= Simulation.PartyMemberIds.Count) return;
        var id = Simulation.PartyMemberIds[pIndex];
        var v = Simulation.GetOrCreateActorValues(id);
        var name = Simulation.GetActorName(id); if (string.IsNullOrEmpty(name)) name = "Hero " + id;
        var states = Simulation.ConditionsOf(id).OrderBy(x => x).Select(x => DbName("states", x)).ToList();
        var lines = new List<string>
        {
            name + "  Lv " + Simulation.GetActorLevel(id),
            $"HP {Simulation.GetActorCurrentHp(id)}/{v.BaseMaxHp}   SP {Simulation.GetActorCurrentSp(id)}/{v.BaseMaxSp}",
            "Attack  " + (v.GetParameter(Rm2kActorValues.ParameterAttack) + EquipBonus(id, "atk_points1")),
            "Defense " + (v.GetParameter(Rm2kActorValues.ParameterDefense) + EquipBonus(id, "def_points1")),
            "Spirit  " + (v.GetParameter(Rm2kActorValues.ParameterSpirit) + EquipBonus(id, "spi_points1")),
            "Agility " + (v.GetParameter(Rm2kActorValues.ParameterAgility) + EquipBonus(id, "agi_points1")),
            "Condition: " + (states.Count == 0 ? "Normal" : string.Join(", ", states)),
        };
        for (var s = 0; s < SlotNames.Length; s++)
        {
            var e = Simulation.GetEquipment(id, (GameSimulationState.EquipmentSlot)s);
            lines.Add($"{SlotNames[s]}: {(e > 0 ? DbName("items", e) : "-")}");
        }
        ShowList(lines, lines.Select(_ => "none").ToList(), true);
    }

    private void ShowFormation(int pMarked, bool pPush)
    {
        _fieldKind = "formation"; _fieldHero = pMarked;
        var cmds = new List<string>(); var syms = new List<string>();
        for (var i = 0; i < Simulation.PartyMemberIds.Count; i++) { cmds.Add((i == pMarked ? "* " : "") + HeroLabel(Simulation.PartyMemberIds[i])); syms.Add("h:" + i); }
        var keep = _subMenuIndex;
        ShowList(cmds, syms, pPush);
        _subMenuIndex = Math.Clamp(keep, 0, Math.Max(0, cmds.Count - 1));
    }

    private void PickFormation(int pIndex)
    {
        if (_fieldHero < 0) { ShowFormation(pIndex, false); return; }
        if (pIndex != _fieldHero && _fieldHero < Simulation.PartyMemberIds.Count && pIndex < Simulation.PartyMemberIds.Count)
        {
            (Simulation.PartyMemberIds[_fieldHero], Simulation.PartyMemberIds[pIndex]) = (Simulation.PartyMemberIds[pIndex], Simulation.PartyMemberIds[_fieldHero]);
            Simulation.AddDiagnostic("party order changed");
        }
        ShowFormation(-1, false);
    }

    private void OptimizeEquipment(int pHeroId)
    {
        for (var s = 0; s < SlotNames.Length; s++)
        {
            var slot = (GameSimulationState.EquipmentSlot)s;
            var current = Simulation.GetEquipment(pHeroId, slot);
            var best = current; var bestScore = Score(current);
            foreach (var entry in Simulation.ItemCounts.OrderBy(e => e.Key))
            {
                if (entry.Value <= 0) continue;
                var item = DbEntry("items", entry.Key);
                if (Fld(item, "type") != s + 1 || !UsableBy(item, pHeroId)) continue;
                if (Score(entry.Key) > bestScore) { best = entry.Key; bestScore = Score(entry.Key); }
            }
            if (best == current) continue;
            Simulation.ItemCounts[best] = Simulation.ItemCounts[best] - 1;
            if (current > 0) Simulation.ItemCounts[current] = (Simulation.ItemCounts.TryGetValue(current, out var c) ? c : 0) + 1;
            Simulation.ChangeEquipment(pHeroId, slot, best);
        }
    }

    private int Score(int pItemId) => PointKeys.Sum(k => Points(pItemId, k));
}
