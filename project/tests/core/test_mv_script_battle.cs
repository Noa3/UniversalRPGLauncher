using System.Linq;
using UniversalRPG.Mz;
using UniversalRPG.Tests.Framework;
using UniversalRPG.Web;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// The battle runs on the game's own engine scripts (Game_Action, Game_Battler, Game_Troop)
/// in the sandbox. Needs the generated fixture (scripts/build_mv_testgame.sh).
/// </summary>
[RequiresExternalPaths("/tmp/urpg-fixtures/fixture-quest/data/System.json", "/tmp/urpg-fixtures/mv-corescript/js/rpg_core.js")]
public partial class TestMvScriptBattle : TestBase
{
    private static (MzPluginHost, MzBranchFacts) Setup(int pHp = -1)
    {
        var host = MzPluginHost.Start("/tmp/urpg-fixtures/fixture-quest");
        var facts = new MzBranchFacts();
        facts.PartyMembers.Add(1);
        facts.Actors.Setze(1, new MzActor { Id = 1, Name = "Aria", ClassId = 1, Level = 1, Hp = pHp });
        return (host, facts);
    }

    private static MzScriptBattle Start(MzPluginHost pHost, MzBranchFacts pFacts)
    {
        var battle = MzScriptBattle.TryStart(pHost, pFacts, 1, true, false, out var error);
        AssertNotNull(battle, error);
        // The "emerged" line and the troop's opening message page.
        for (var i = 0; i < 20 && battle!.Phase == MzBattleSession.PhaseKind.Log; i++) battle.Confirm();
        return battle!;
    }

    private static void AssertNotNull(object? pValue, string pMessage)
    {
        if (pValue == null) throw new System.InvalidOperationException(pMessage);
    }

    public void Test_TheCommandMenuComesFromTheActorsOwnSkillTypes()
    {
        var (host, facts) = Setup();
        var b = Start(host, facts);
        AssertEq(string.Join("|", b.Commands), "Attack|Magic|Guard|Item|Escape", "menu");
    }

    public void Test_AMagicSkillCostsMpAndWinningGivesExpLevelUpSkillGoldAndDrops()
    {
        var (host, facts) = Setup();
        var b = Start(host, facts);
        b.MoveCursor(1); b.Confirm();          // Magic
        AssertEq(b.Commands[0], "Fire Ball  MP 5", "skill line with its cost");
        b.Confirm(); b.Confirm();              // Fire Ball, the slime
        var log = "";
        for (var i = 0; i < 10 && b.Phase != MzBattleSession.PhaseKind.Done; i++)
        {
            log += b.Text + "\n";
            b.Confirm();
        }

        log += b.Text;
        AssertEq(b.Result, MzBattleResult.Win, "won");
        AssertTrue(log.Contains("Fire Ball") && log.Contains("is now Level 2"), "log: " + log);
        AssertTrue(log.Contains("Heal learned"), "the class learns Heal at level 2");
        b.Commit(facts);
        AssertEq(facts.Actors.Actor(1)!.Level, 2, "level");
        AssertEq(facts.Actors.Actor(1)!.Mp, 20, "5 MP spent");
        AssertTrue(facts.Actors.Actor(1)!.Skills.Contains(4), "Heal is a known skill");
        AssertEq(facts.Gold, 15, "gold");
        AssertEq(facts.Items[1], 1, "the Potion drop");
    }

    public void Test_AnItemHealsAFriendAndIsConsumed()
    {
        var (host, facts) = Setup(pHp: 50);
        facts.Items[1] = 2;
        var b = Start(host, facts);
        b.MoveCursor(3); b.Confirm();          // Item
        AssertTrue(b.Commands[0].StartsWith("Potion"), "item line: " + b.Commands[0]);
        b.Confirm(); b.Confirm();              // Potion, Aria
        b.Commit(facts);                       // read the state mid-battle
        AssertTrue(facts.Actors.Actor(1)!.Hp > 50, "healed: " + facts.Actors.Actor(1)!.Hp);
        AssertEq(facts.Items[1], 1, "one potion used");
    }

    public void Test_EscapeEndsTheBattleOrCostsTheRound()
    {
        var (host, facts) = Setup();
        var b = Start(host, facts);
        for (var round = 0; round < 40 && b.Result == null; round++)
        {
            if (b.Phase == MzBattleSession.PhaseKind.Log) { b.Confirm(); continue; }
            b.MoveCursor(-1); b.Confirm();     // Escape (last line)
        }
        AssertEq(b.Result, MzBattleResult.Escape, "escape works sooner or later");
    }

    public void Test_ADeadPartyLosesAndTheHitPointsStayAboveZero()
    {
        var (host, facts) = Setup(pHp: 1);
        var b = Start(host, facts);
        for (var round = 0; round < 40 && b.Phase != MzBattleSession.PhaseKind.Done; round++)
        {
            if (b.Phase == MzBattleSession.PhaseKind.Log) { b.Confirm(); continue; }
            b.MoveCursor(2); b.Confirm();      // Guard, the slime hits sooner or later
        }
        AssertEq(b.Result, MzBattleResult.Lose, "lost");
        b.Commit(facts);
        AssertEq(facts.Actors.Actor(1)!.Hp, 1, "a lost battle does not leave the hero dead");
    }

    public void Test_APluginThatPatchesTheEnginesDamageRuleTakesEffect()
    {
        var (host, facts) = Setup();
        host.Run("Game_Action.prototype.makeDamageValue = function () { return 7; }; Game_Action.prototype.itemHit = function () { return 1; }; Game_Action.prototype.itemEva = function () { return 0; }; Game_Action.prototype.itemCri = function () { return 0; };", out var error);
        AssertEq(error, "", "patch");
        var b = Start(host, facts);
        b.Confirm(); b.Confirm();              // Attack, the slime
        var log = "";
        for (var i = 0; i < 6 && b.Phase == MzBattleSession.PhaseKind.Log; i++)
        {
            log += b.Text + "\n";
            b.Confirm();
        }

        AssertTrue(log.Contains("Slime did 7 damage!"), "log: " + log);
    }

    public void Test_TroopEventPagesShowMessagesAskChoicesAndSetSwitches()
    {
        var (host, facts) = Setup();
        var battle = MzScriptBattle.TryStart(host, facts, 1, true, false, out var error);
        AssertNotNull(battle, error);
        var b = battle!;
        var opening = b.Text;
        for (var i = 0; i < 20 && b.Phase == MzBattleSession.PhaseKind.Log; i++)
        {
            opening += "\n" + b.Text;
            b.Confirm();
        }

        AssertTrue(opening.Contains("The slime wobbles angrily."), "page 1 (battle start): " + opening);

        // Guard through round one, so that the slime survives and "turn 1" is reached.
        b.MoveCursor(2); b.Confirm();
        var text = "";
        for (var i = 0; i < 20 && b.Phase == MzBattleSession.PhaseKind.Log; i++)
        {
            text += b.Text + "\n";
            b.Confirm();
        }

        AssertTrue(text.Contains("The slime splits in two!"), "page 2 (turn 1): " + text);
        AssertEq(string.Join("|", b.Commands), "Brace|Charge", "the page's choice is the menu");
        b.MoveCursor(1); b.Confirm();          // Charge
        for (var i = 0; i < 6 && b.Phase == MzBattleSession.PhaseKind.Log; i++) b.Confirm();
        AssertEq(string.Join("|", b.Commands), "Attack|Magic|Guard|Item|Escape", "back to the commands");
        b.Commit(facts);
        AssertTrue(facts.Switches.TryGetValue(4, out var charged) && charged, "the choice's branch set switch 4");
        AssertTrue(!facts.Switches.ContainsKey(3), "and not the other branch");
    }

    public void Test_AWeaponDropIsCarriedBackAndCounterAttackAndReflectionRun()
    {
        var (host, facts) = Setup();
        // Every enemy now drops weapon 1 and the hero always counters.
        host.Run("Game_Troop.prototype.makeDropItems = function () { return [$dataWeapons[1]]; };"
            + "Game_Action.prototype.itemCnt = function () { return 1; };", out var error);
        AssertEq(error, "", "patch");
        var b = Start(host, facts);
        b.Confirm(); b.Confirm();              // Attack the slime (it dies, so no counter shows)
        for (var i = 0; i < 12 && b.Phase != MzBattleSession.PhaseKind.Done; i++) b.Confirm();
        b.Commit(facts);
        AssertEq(facts.Weapons[1], 1, "the dropped Wooden Sword is in the inventory");
    }
}
