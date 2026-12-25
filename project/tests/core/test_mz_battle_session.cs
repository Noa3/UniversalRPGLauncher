using System;
using System.Collections.Generic;
using UniversalRPG.Mz;
using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>The playable MV/MZ turn battle: formula, rounds, win, lose, guard.</summary>
public partial class TestMzBattleSession : TestBase
{
    private static MzBattleSession.Unit Hero(int hp, int atk, int def, int agi = 10) => new()
    {
        Id = 1, Name = "Hero", IsActor = true, Hp = hp, Mp = 0,
        Params = new[] { hp, 0, atk, def, 5, 5, agi, 5 },
    };

    private static MzBattleSession.Unit Slime(int hp, int atk, int def, int gold = 7) => new()
    {
        Id = 1, Name = "Slime", Hp = hp, Gold = gold,
        Params = new[] { hp, 0, atk, def, 1, 1, 5, 1 },
    };

    private static MzBattleSession Make(MzBattleSession.Unit a, MzBattleSession.Unit e) =>
        new(new[] { a }, new[] { e }, true, _ => ("a.atk * 4 - b.def * 2", 0), new Random(1));

    private static void Attack(MzBattleSession b)
    {
        b.Confirm(); // Attack
        b.Confirm(); // first target
    }

    public void Test_FormulaUsesBothSidesAndBadFormulasDoNothing()
    {
        AssertEq(MzBattleSession.EvaluateDamage("a.atk * 4 - b.def * 2", Hero(10, 20, 0), Slime(5, 0, 10)), 60, "formula");
        AssertEq(MzBattleSession.EvaluateDamage("while(true){}", Hero(10, 20, 0), Slime(5, 0, 10)), 0, "runaway");
        AssertEq(MzBattleSession.EvaluateDamage("process.exit()", Hero(10, 20, 0), Slime(5, 0, 10)), 0, "no host");
    }

    public void Test_StrongHeroWinsAndGoldIsReported()
    {
        var b = Make(Hero(100, 30, 5), Slime(20, 1, 0));
        b.Confirm(); // intro log
        Attack(b);
        for (var i = 0; i < 20 && b.Phase != MzBattleSession.PhaseKind.Done; i++) b.Confirm();
        AssertEq(b.Phase, MzBattleSession.PhaseKind.Done, "finished");
        AssertEq(b.Result, MzBattleResult.Win, "win");
        AssertEq(b.GoldWon, 7, "gold");
    }

    public void Test_WeakHeroLoses()
    {
        var b = Make(Hero(5, 0, 0, 1), Slime(500, 100, 0));
        b.Confirm();
        for (var i = 0; i < 40 && b.Phase != MzBattleSession.PhaseKind.Done; i++)
        {
            if (b.Phase == MzBattleSession.PhaseKind.Command) Attack(b); else b.Confirm();
        }
        AssertEq(b.Result, MzBattleResult.Lose, "lose");
    }

    public void Test_GuardHalvesDamage()
    {
        var plain = Hero(1000, 0, 0, 100);
        var guard = Hero(1000, 0, 0, 100);
        var a = Make(plain, Slime(500, 10, 0));
        a.Confirm(); Attack(a); a.Confirm();
        var b = Make(guard, Slime(500, 10, 0));
        b.Confirm(); b.MoveCursor(1); b.Confirm(); b.Confirm();
        AssertTrue(guard.Hp > plain.Hp, "a guarding hero loses less");
    }

    public void Test_TroopsFileMayBeABareArray()
    {
        var bank = MzDataFile.Read("data/Troops.json", System.Text.Encoding.UTF8.GetBytes("[null]"));
        AssertTrue(bank.Root.Kind == MzKind.Array, "root is an array");
    }
}
