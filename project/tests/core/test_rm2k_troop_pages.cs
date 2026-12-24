using System.Linq;
using UniversalRPG.Rm2k.Interpreter;
using UniversalRPG.Rm2k.Parser;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Troop battle pages: layout, conditions, once-only running.</summary>
public partial class TestRm2kTroopPages : TestBase
{
    // count 1, page 1, condition {flags 08 (turn)}, size 4, four zero bytes.
    private static readonly byte[] OnePage =
        { 0x01, 0x01, 0x02, 0x04, 0x01, 0x01, 0x08, 0x00, 0x0B, 0x01, 0x04, 0x0C, 0x04, 0, 0, 0, 0, 0x00 };

    public void Test_ThePinnedFixtureLayoutDecodesToOnePage()
    {
        AssertTrue(Rm2kTroopPages.TryDecode(OnePage, out var pages, out var err), "decodes: " + err);
        AssertEq(pages.Count, 1, "one page");
        AssertEq(pages[0].Id, 1, "page id");
        AssertEq(pages[0].Flags, Rm2kTroopPage.FlagTurn, "the turn flag");
    }

    public void Test_EveryTroopOfBothPinnedGamesDecodes()
    {
        foreach (var dir in new[] { "rm2000", "rm2003" })
        {
            var bank = new Rm2kParser().ParseDatabase(
                "res://tests/fixtures/easyrpg-testgame/" + dir + "/RPG_RT.ldb").GetData();
            var decoded = 0;
            foreach (var t in bank["troops"].AsGodotArray())
            {
                var d = t.AsGodotDictionary();
                foreach (var f in d["unknown_fields"].AsGodotArray())
                {
                    var e = f.AsGodotDictionary();
                    if (e["id"].AsInt32() != 0x0B) continue;
                    AssertTrue(Rm2kTroopPages.TryDecode((byte[])e["data"], out _, out var err),
                        dir + " troop " + d["id"] + ": " + err);
                    decoded++;
                }
            }
            AssertTrue(decoded > 10, dir + ": troops with pages were seen (" + decoded + ")");
        }
    }

    public void Test_TurnConditionsMatchOnceOrPeriodically()
    {
        var once = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagTurn, TurnA = 2 };
        AssertTrue(!Rm2kTroopPageCondition.TurnMatches(1, once) && Rm2kTroopPageCondition.TurnMatches(2, once)
            && !Rm2kTroopPageCondition.TurnMatches(3, once), "turn 2 only");
        var every = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagTurn, TurnA = 1, TurnB = 2 };
        AssertTrue(Rm2kTroopPageCondition.TurnMatches(1, every) && !Rm2kTroopPageCondition.TurnMatches(2, every)
            && Rm2kTroopPageCondition.TurnMatches(3, every), "turn 1, 3, 5...");
    }

    public void Test_SwitchVariableAndHpConditions()
    {
        var s = new GameSimulationState { MapId = 1 };
        for (var i = 0; i < 5; i++) { s.Switches.Add(false); s.Variables.Add(0); }
        s.TroopMembers.Add(new Godot.Collections.Dictionary { ["hp"] = 40, ["max_hp"] = 100, ["hidden"] = false });
        var sw = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagSwitchA, SwitchA = 3 };
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, sw), "switch off");
        s.Switches[2] = true;
        AssertTrue(Rm2kTroopPageCondition.Holds(s, sw), "switch on");
        var v = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagVariable, VariableId = 2, VariableValue = 5 };
        s.Variables[1] = 4;
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, v), "variable below");
        s.Variables[1] = 5;
        AssertTrue(Rm2kTroopPageCondition.Holds(s, v), "variable at value");
        var hp = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagEnemyHp, EnemyIndex = 0, EnemyHpMax = 50 };
        AssertTrue(Rm2kTroopPageCondition.Holds(s, hp), "40% is within 0..50");
        s.SetMonsterHp(0, 80);
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, hp), "80% is not");
        s.PartyMemberIds.Add(1);
        s.GetOrCreateActorValues(1).SetBaseParameter(0, 100);
        s.CurrentHp[1] = 30; // 70 percent lost
        var tired = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagFatigue, FatigueMin = 50 };
        AssertTrue(Rm2kTroopPageCondition.Holds(s, tired), "a worn party meets fatigue 50..100");
        var rested = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagFatigue, FatigueMax = 10 };
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, rested), "and not 0..10");
        var command = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagCommandActor, CommandActorId = 1, CommandId = 1 };
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, command), "no command chosen without a running battle");
    }

    public void Test_OwnTurnConditionsOfEnemiesAndActors()
    {
        var s = new GameSimulationState { MapId = 1 };
        s.TroopMembers.Add(new Godot.Collections.Dictionary { ["hp"] = 10, ["max_hp"] = 10, ["hidden"] = false });
        s.CurrentHp[1] = 5;
        var enemy = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagTurnEnemy, TurnEnemyId = 0, TurnEnemyA = 1 };
        s.BattleTurn = 0;
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, enemy), "not on turn 0");
        s.BattleTurn = 1;
        AssertTrue(Rm2kTroopPageCondition.Holds(s, enemy), "on turn 1 while alive");
        s.SetMonsterHp(0, 0);
        AssertTrue(!Rm2kTroopPageCondition.Holds(s, enemy), "a defeated enemy has no turn");
        var actor = new Rm2kTroopPage { Flags = Rm2kTroopPage.FlagTurnActor, TurnActorId = 1, TurnActorA = 1 };
        AssertTrue(Rm2kTroopPageCondition.Holds(s, actor), "actor 1 alive on turn 1");
    }
}
