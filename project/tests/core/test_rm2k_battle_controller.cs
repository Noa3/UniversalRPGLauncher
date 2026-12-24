using System.Linq;
using Godot;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>The playable battle flow: menus, targets, rounds and endings.</summary>
public partial class TestRm2kBattleController : TestBase
{
    private static Godot.Collections.Dictionary Row(params (string, int)[] pFields)
    {
        var d = new Godot.Collections.Dictionary();
        foreach (var (k, v) in pFields) { d[k] = v; }
        return d;
    }

    private static GameSimulationState Battle(int pEnemyHp, int pEnemyAttack, bool pEscape = true)
    {
        var s = new GameSimulationState { MapId = 1 };
        s.PartyMemberIds.Add(1);
        var h = s.GetOrCreateActorValues(1);
        h.SetBaseParameter(0, 100); h.SetBaseParameter(1, 20);
        h.SetBaseParameter(2, 40); h.SetBaseParameter(3, 20);
        h.SetBaseParameter(4, 20); h.SetBaseParameter(5, 30);
        s.CurrentHp[1] = 100; s.CurrentSp[1] = 20;
        s.TroopMembers.Add(new Godot.Collections.Dictionary
        {
            ["enemy_id"] = 1, ["name"] = "Slime", ["hp"] = pEnemyHp, ["max_hp"] = pEnemyHp,
            ["attack"] = pEnemyAttack, ["defense"] = 0, ["spirit"] = 0, ["agility"] = 10,
            ["hidden"] = false,
        });
        var enemies = new Godot.Collections.Array();
        enemies.Add(Row(("id", 1), ("exp", 12), ("gold", 30), ("drop_id", 5), ("drop_prob", 100)));
        var skills = new Godot.Collections.Array();
        skills.Add(Row(("id", 3), ("type", 0), ("scope", 0), ("power", 50), ("affect_hp", 1), ("sp_cost", 5), ("variance", 0)));
        var items = new Godot.Collections.Array();
        items.Add(Row(("id", 7), ("type", 6), ("recover_hp", 40)));
        s.DatabaseData = new Godot.Collections.Dictionary
        {
            ["enemies"] = enemies, ["skills"] = skills, ["items"] = items,
        };
        s.IsBattleActive = true;
        s.BattleEscape = pEscape ? GameSimulationState.BattleEscapeMode.CustomHandler
                                 : GameSimulationState.BattleEscapeMode.Disallow;
        return s;
    }

    private static void Play(Rm2kBattleController c, params Rm2kInputAction[] pInputs)
    {
        foreach (var a in pInputs) { c.Submit(a); }
        for (var i = 0; i < 400 && c.CurrentStage == Rm2kBattleController.Stage.Acting; i++) { c.Update(); }
    }

    public void Test_AttackingUntilTheEnemyFallsWinsAndPaysRewards()
    {
        var s = Battle(30, 10);
        var c = new Rm2kBattleController(s, 1);
        AssertEq(c.CurrentStage, Rm2kBattleController.Stage.Command, "starts at the command menu");
        for (var round = 0; round < 10 && c.Outcome == Rm2kBattleController.Result.None; round++)
        {
            Play(c, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        }
        AssertEq(c.Outcome, Rm2kBattleController.Result.Victory, "the enemy falls");
        AssertEq(s.Gold, 30, "gold is paid");
        AssertEq(s.GetActorExp(1), 12, "experience is paid");
        AssertEq(s.ItemCounts[5], 1, "a drop with probability 100 is granted");
    }

    public void Test_AnEnemyHitsTheHeroAndDefendHalvesIt()
    {
        var a = Battle(1000, 80); // 80/2 - 20/4 = 35, with variance around it
        var ca = new Rm2kBattleController(a, 1);
        ca.Submit(Rm2kInputAction.MoveDown);   // Defend
        ca.Submit(Rm2kInputAction.Confirm);
        for (var i = 0; i < 100 && ca.CurrentStage == Rm2kBattleController.Stage.Acting; i++) ca.Update();
        var defended = 100 - a.GetActorCurrentHp(1);

        var b = Battle(1000, 80);
        var cb = new Rm2kBattleController(b, 1);
        cb.Submit(Rm2kInputAction.Confirm); cb.Submit(Rm2kInputAction.Confirm);
        for (var i = 0; i < 100 && cb.CurrentStage == Rm2kBattleController.Stage.Acting; i++) cb.Update();
        var open = 100 - b.GetActorCurrentHp(1);
        AssertTrue(defended > 0 && defended < open, "defending takes less damage (" + defended + " < " + open + ")");
    }

    public void Test_TheHeroFallingIsADefeat()
    {
        var s = Battle(1000, 1000);
        var c = new Rm2kBattleController(s, 1);
        for (var round = 0; round < 5 && c.Outcome == Rm2kBattleController.Result.None; round++)
        {
            Play(c, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        }
        AssertEq(c.Outcome, Rm2kBattleController.Result.Defeat, "defeat");
        AssertEq(s.GetActorCurrentHp(1), 0, "the hero is at zero");
    }

    public void Test_SkillCostsSpAndItemHealsAndConsumes()
    {
        var s = Battle(1000, 0);
        s.SkillsOf(1).Add(3);
        s.ItemCounts[7] = 2;
        s.CurrentHp[1] = 10;
        var c = new Rm2kBattleController(s, 1);
        // Menu: Attack, Skill, Defend, Item, Escape.
        AssertEq(c.Menu.Count, 5, "the full menu is offered");
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertEq(s.GetActorCurrentSp(1), 15, "the skill paid 5 SP");
        AssertEq(s.MonsterHp(0), 949, "skill damage is power 50 + spirit 20*3/40, no defence: " + string.Join("|", c.Log));
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.MoveDown, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertEq(s.GetActorCurrentHp(1), 50, "the medicine healed 40");
        AssertEq(s.ItemCounts[7], 1, "one was used up");
    }

    public void Test_EscapeIsOnlyOfferedWhenAllowedAndEndsTheBattle()
    {
        var no = new Rm2kBattleController(Battle(100, 1, false), 1);
        AssertTrue(!no.Menu.Contains(Rm2kBattleController.Command.Escape), "no escape when forbidden");
        var s = Battle(100, 1);
        s.GetOrCreateActorValues(1).SetBaseParameter(5, 900); // much faster than the enemy
        var c = new Rm2kBattleController(s, 1);
        for (var round = 0; round < 8 && c.Outcome == Rm2kBattleController.Result.None; round++)
        {
            Play(c, Rm2kInputAction.MoveUp, Rm2kInputAction.Confirm); // wraps to Escape
        }
        AssertEq(c.Outcome, Rm2kBattleController.Result.Escape, "a fast party gets away");
    }

    public void Test_AnEnemyUsesItsListedSkill()
    {
        var s = Battle(1000, 0);
        // count 1, entry 1: kind 1 (skill), skill 3, condition 0 (always).
        var bytes = new byte[] { 1, 1, 0x01, 0x01, 0x01, 0x03, 0x01, 0x03, 0x05, 0x01, 0x00, 0x00 };
        var enemy = s.DatabaseData["enemies"].AsGodotArray()[0].AsGodotDictionary();
        enemy["unknown_fields"] = new Godot.Collections.Array
        {
            new Godot.Collections.Dictionary { ["id"] = 0x2A, ["data"] = bytes },
        };
        var c = new Rm2kBattleController(s, 1);
        Play(c, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertEq(s.GetActorCurrentHp(1), 50, "the listed skill (power 50) hit the hero: " + string.Join("|", c.Log));
    }

    public void Test_EveryEnemyActionListOfBothPinnedGamesDecodes()
    {
        foreach (var dir in new[] { "rm2000", "rm2003" })
        {
            var bank = new UniversalRPG.Rm2k.Parser.Rm2kParser().ParseDatabase(
                "res://tests/fixtures/easyrpg-testgame/" + dir + "/RPG_RT.ldb").GetData();
            var withActions = 0;
            foreach (var e in bank["enemies"].AsGodotArray())
            {
                var list = UniversalRPG.Rm2k.Parser.Rm2kEnemyActions.OfEntry(e.AsGodotDictionary());
                if (list.Count > 0) withActions++;
                foreach (var a in list)
                {
                    AssertTrue(a.Kind is 0 or 1 && a.Basic is >= 0 and <= 7, dir + ": action values in range");
                }
            }
            AssertTrue(withActions > 5, dir + ": enemies with action lists (" + withActions + ")");
        }
    }

    public void Test_EquipmentPointsCountInBattle()
    {
        var s = Battle(1000, 0);
        s.DatabaseData["items"].AsGodotArray().Add(Row(("id", 9), ("type", 1), ("atk_points1", 30)));
        s.ActorEquipment[1] = new System.Collections.Generic.Dictionary<GameSimulationState.EquipmentSlot, int>
        {
            [GameSimulationState.EquipmentSlot.Weapon] = 9,
        };
        var c = new Rm2kBattleController(s, 1);
        AssertEq(c.Stat(1, Rm2kActorValues.ParameterAttack), 70, "base 40 + sword 30");
        AssertEq(c.Stat(1, Rm2kActorValues.ParameterDefense), 20, "other stats stay");
    }

    public void Test_ASkillWithZeroHitChanceAlwaysMisses()
    {
        var s = Battle(1000, 0);
        s.DatabaseData["skills"].AsGodotArray()[0].AsGodotDictionary()["hit"] = 0;
        s.SkillsOf(1).Add(3);
        var c = new Rm2kBattleController(s, 1);
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertEq(s.MonsterHp(0), 1000, "no damage on a miss");
        AssertEq(s.GetActorCurrentSp(1), 15, "the SP is still spent");
    }

    public void Test_ExpCurveIsMonotonicAndLevelUpAppliesTheNewLevelsStats()
    {
        AssertEq(Rm2kExpCurve.TotalFor(1, 30, 30, 0), 0L, "level 1 costs nothing");
        AssertTrue(Rm2kExpCurve.TotalFor(5, 30, 30, 0) > Rm2kExpCurve.TotalFor(4, 30, 30, 0), "monotonic");
        var s = Battle(10, 0);
        var maxhp = new Godot.Collections.Array { 100, 150, 200 };
        var actor = Row(("id", 1), ("exp_base", 5), ("exp_inflation", 5), ("exp_correction", 0), ("final_level", 3));
        actor["parameters"] = new Godot.Collections.Dictionary { ["maxhp"] = maxhp };
        s.DatabaseData["actors"] = new Godot.Collections.Array { actor };
        s.SetActorLevel(1, 1);
        var c = new Rm2kBattleController(s, 1);
        for (var round = 0; round < 10 && c.Outcome == Rm2kBattleController.Result.None; round++)
        {
            Play(c, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        }
        AssertEq(s.GetActorExp(1), 12, "12 EXP earned");
        AssertEq(s.GetActorLevel(1), 2, "12 EXP passes total(2)=10 but not total(3)=25");
        AssertEq(s.GetOrCreateActorValues(1).BaseMaxHp, 150, "level 2 max HP from the actor table");
    }

    private static void Raw(Godot.Collections.Dictionary pEntry, int pField, params byte[] pData)
    {
        if (!pEntry.ContainsKey("unknown_fields")) pEntry["unknown_fields"] = new Godot.Collections.Array();
        pEntry["unknown_fields"].AsGodotArray().Add(
            new Godot.Collections.Dictionary { ["id"] = pField, ["data"] = pData });
    }

    public void Test_ElementRateScalesSkillDamageByTheEnemysRank()
    {
        var s = Battle(1000, 0);
        s.SkillsOf(1).Add(3);
        Raw(s.DatabaseData["skills"].AsGodotArray()[0].AsGodotDictionary(), 0x2C, 1);   // attribute 1
        var enemy = s.DatabaseData["enemies"].AsGodotArray()[0].AsGodotDictionary();
        Raw(enemy, 0x22, 0);                                                            // rank A
        s.DatabaseData["attributes"] = new Godot.Collections.Array { Row(("id", 1), ("a_rate", 200)) };
        var c = new Rm2kBattleController(s, 1);
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertEq(s.MonsterHp(0), 1000 - 102, "power 50 + spirit share 1, doubled by rank A at 200%: " + string.Join("|", c.Log));
    }

    public void Test_AStateFromASkillRestrictsThenReleases()
    {
        var s = Battle(1000, 0);
        s.SkillsOf(1).Add(3);
        Raw(s.DatabaseData["skills"].AsGodotArray()[0].AsGodotDictionary(), 0x2A, 1);   // state 1
        s.DatabaseData["states"] = new Godot.Collections.Array
        {
            Row(("id", 1), ("restriction", 1), ("priority", 50), ("c_rate", 100), ("hold_turn", 1), ("auto_release_prob", 100)),
        };
        var c = new Rm2kBattleController(s, 1);
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        // The enemy had no rank list, so rank C (100%) applied: afflicted, then released at round end (hold 1, 100%).
        AssertTrue(c.Log.Any(l => l.Contains("afflicted")), "the state was inflicted: " + string.Join("|", c.Log));
        AssertTrue(s.DatabaseData != null && c.Log.Any(l => l.Contains("recovers from")), "and released after its hold turn");
    }

    public void Test_AnEnemyActionWithAnHpConditionOnlyRunsInItsRange()
    {
        // count 1, entry 1: skill kind, skill 3, condition type 4 (hp), 0..50 percent.
        var bytes = new byte[] { 1, 1, 0x01, 0x01, 0x01, 0x03, 0x01, 0x03, 0x05, 0x01, 0x04, 0x06, 0x01, 0x00, 0x07, 0x01, 0x32, 0x00 };
        foreach (var hp in new[] { 100, 40 })
        {
            var s = Battle(100, 0);
            s.SetMonsterHp(0, hp);
            Raw(s.DatabaseData["enemies"].AsGodotArray()[0].AsGodotDictionary(), 0x2A, bytes);
            var c = new Rm2kBattleController(s, 1);
            Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm); // Defend, so only the enemy acts.
            AssertEq(s.GetActorCurrentHp(1), hp == 100 ? 100 : 75, "skill (power 50, halved by defend) only at <= 50% HP (hp " + hp + "): " + string.Join("|", c.Log));
        }
    }

    public void Test_HeroRanksComeFromTheActorsRankList()
    {
        var s = Battle(1000, 0);
        var actor = Row(("id", 1));
        Raw(actor, 0x48, 4); // rank E for state 1
        s.DatabaseData["actors"] = new Godot.Collections.Array { actor };
        var sk = s.DatabaseData["skills"].AsGodotArray()[0].AsGodotDictionary();
        Raw(sk, 0x2A, 1);
        s.DatabaseData["states"] = new Godot.Collections.Array { Row(("id", 1), ("e_rate", 0)) };
        // The enemy uses the state skill on the hero: rank E means 0 percent, so no state sticks.
        var bytes = new byte[] { 1, 1, 0x01, 0x01, 0x01, 0x03, 0x01, 0x03, 0x05, 0x01, 0x00, 0x00 };
        Raw(s.DatabaseData["enemies"].AsGodotArray()[0].AsGodotDictionary(), 0x2A, bytes);
        var c = new Rm2kBattleController(s, 1);
        Play(c, Rm2kInputAction.Confirm, Rm2kInputAction.Confirm);
        AssertTrue(!c.Log.Any(l => l.Contains("afflicted")), "rank E resists the state: " + string.Join("|", c.Log));
    }

    public void Test_GaugeBattleFillsBarsThenAHeroChoosesAndActs()
    {
        var s = Battle(30, 0);
        var c = new Rm2kBattleController(s, 1, true);
        AssertEq(c.CurrentStage, Rm2kBattleController.Stage.Filling, "bars fill first");
        for (var i = 0; i < 400 && c.CurrentStage == Rm2kBattleController.Stage.Filling; i++) c.Update();
        AssertEq(c.CurrentStage, Rm2kBattleController.Stage.Command, "the fastest hero gets the menu");
        var frozen = c.GaugeOf(false, 0);
        for (var i = 0; i < 50; i++) c.Update();
        AssertEq(c.GaugeOf(false, 0), frozen, "bars wait while a menu is open");
        for (var round = 0; round < 40 && c.Outcome == Rm2kBattleController.Result.None; round++)
        {
            for (var i = 0; i < 600 && c.CurrentStage == Rm2kBattleController.Stage.Filling; i++) c.Update();
            if (c.CurrentStage == Rm2kBattleController.Stage.Command)
            {
                c.Submit(Rm2kInputAction.Confirm); c.Submit(Rm2kInputAction.Confirm);
            }
            for (var i = 0; i < 100 && c.CurrentStage == Rm2kBattleController.Stage.Acting; i++) c.Update();
        }
        AssertEq(c.Outcome, Rm2kBattleController.Result.Victory, "the gauge battle can be won");
    }

    public void Test_AStatesPerTurnHpLossFollowsTheApproximation()
    {
        var s = Battle(1000, 0);
        s.DatabaseData["states"] = new Godot.Collections.Array
        {
            Row(("id", 2), ("hp_change_type", 0), ("hp_change_val", 10), ("hp_change_max", 5)),
        };
        s.ConditionsOf(1).Add(2);
        var c = new Rm2kBattleController(s, 1, false);
        Play(c, Rm2kInputAction.MoveDown, Rm2kInputAction.Confirm); // Defend
        AssertEq(s.GetActorCurrentHp(1), 95, "10% of 100 is 10, limited to 5 points");
    }

    public void Test_TheCommandTheHeroChoseIsReportedAsABattleCommandType()
    {
        var s = Battle(1000, 0);
        var c = new Rm2kBattleController(s, 1, false);
        c.Submit(Rm2kInputAction.MoveDown); c.Submit(Rm2kInputAction.Confirm); // Defend
        AssertEq(c.LastCommandType(1), 3, "defend is liblcf command type 3");
    }
}
