using System.Linq;
using UniversalRPG.Rm2k.Parser;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Battle animations and battler animations read from the pinned fixtures.</summary>
public partial class TestRm2kBattleAnimations : TestBase
{
    private static Godot.Collections.Dictionary Bank(string pDir) =>
        new Rm2kParser().ParseDatabase("res://tests/fixtures/easyrpg-testgame/" + pDir + "/RPG_RT.ldb").GetData();

    public void Test_AnimationsOfBothFixturesHaveSheetsAndFrames()
    {
        foreach (var dir in new[] { "rm2000", "rm2003" })
        {
            var anims = Rm2kBattleAnimations.LoadAnimations(Bank(dir));
            var raw = Bank(dir)["animations"].AsGodotArray().Count;
            AssertEq(anims.Count, raw, dir + ": every animation is read");
            AssertTrue(anims.Values.Any(a => a.Frames.Count > 0), dir + ": some animation has frames");
            AssertTrue(anims.Values.Any(a => a.Sheet.Length > 0), dir + ": some animation names a sheet");
            AssertTrue(anims.Values.Where(a => a.Frames.Count > 0)
                .All(a => a.Frames.All(f => f.All(c => c.Zoom > 0))), dir + ": zoom is positive");
        }
    }

    public void Test_Rm2003BattlersHavePosesWithSheets()
    {
        var battlers = Rm2kBattleAnimations.LoadBattlers(Bank("rm2003"));
        Godot.GD.Print("battler animations: " + battlers.Count + ", poses in first: "
            + (battlers.Count > 0 ? battlers.First().Value.Count : 0));
        AssertTrue(battlers.Count > 0, "the 2003 fixture has battler animations");
        AssertTrue(battlers.Values.Any(p => p.Count > 0), "some battler has poses");
    }

    public void Test_SoundTimingsAreReadFromSomeAnimation()
    {
        var anims = Rm2kBattleAnimations.LoadAnimations(Bank("rm2003"));
        AssertTrue(anims.Values.Any(a => a.Sounds.Any(s => s.Name.Length > 0)), "an animation plays a sound");
    }

    private static GameSimulationState Fight(string pDir, int pEnemyHp)
    {
        var s = new GameSimulationState { MapId = 1, IsBattleActive = true };
        s.PartyMemberIds.Add(1);
        var h = s.GetOrCreateActorValues(1);
        h.SetBaseParameter(0, 100); h.SetBaseParameter(1, 20); h.SetBaseParameter(2, 40);
        h.SetBaseParameter(3, 20); h.SetBaseParameter(4, 20); h.SetBaseParameter(5, 30);
        s.CurrentHp[1] = 100; s.CurrentSp[1] = 20;
        s.TroopMembers.Add(new Godot.Collections.Dictionary
        {
            ["enemy_id"] = 999, ["name"] = "Slime", ["hp"] = pEnemyHp, ["max_hp"] = pEnemyHp,
            ["attack"] = 5, ["defense"] = 0, ["spirit"] = 0, ["agility"] = 10, ["hidden"] = false,
        });
        s.DatabaseData = Bank(pDir);
        return s;
    }

    public void Test_AnAnimationOnATargetRunsItsFramesAndEnds()
    {
        var s = Fight("rm2003", 500);
        var c = new Rm2kBattleController(s, 1, false);
        var id = c.Animations.First(a => a.Value.Frames.Count > 1).Key;
        AssertTrue(c.ShowAnimation(id, false, 0), "the animation starts");
        AssertEq(c.Effects.Count, 1, "one effect");
        AssertEq(c.FrameOf(c.Effects[0]), 0, "starts at frame 0");
        var length = c.Animations[id].Frames.Count * Rm2kBattleAnimation.EngineFramesPerFrame;
        for (var i = 0; i < length + 2; i++) { c.Update(); }
        AssertEq(c.Effects.Count, 0, "the effect is gone after its last frame");
        AssertTrue(!c.ShowAnimation(99999, false, 0), "an unknown animation is refused");
    }

    public void Test_TheSoundOfAnAnimationFrameIsPlayedThroughTheAudioState()
    {
        var s = Fight("rm2003", 500);
        var c = new Rm2kBattleController(s, 1, false);
        var withSound = c.Animations.Values.First(a => a.Sounds.Count > 0 && a.Sounds[0].Frame >= 1);
        c.ShowAnimation(withSound.Id, false, 0);
        var first = withSound.Sounds[0];
        for (var i = 0; i < (first.Frame + 1) * Rm2kBattleAnimation.EngineFramesPerFrame; i++) { c.Update(); }
        AssertEq(s.Audio.SoundEffect?.Name, first.Name, "the sound effect channel holds the animation's sound");
    }

    public void Test_AHeroHoldsAnAttackPoseAndThenReturnsToIdle()
    {
        var s = Fight("rm2003", 5000);
        var c = new Rm2kBattleController(s, 1, false);
        AssertEq(c.PoseOf(0), Rm2kBattleController.PoseIdle, "idle at first");
        c.Submit(Rm2kInputAction.Confirm); // attack
        c.Submit(Rm2kInputAction.Confirm); // target
        c.Update();
        AssertEq(c.PoseOf(0), Rm2kBattleController.PoseAttackRight, "attack pose while acting");
        for (var i = 0; i < Rm2kBattleController.PoseFrames + 5; i++) { c.Update(); }
        AssertTrue(c.PoseOf(0) != Rm2kBattleController.PoseAttackRight, "the pose is released");
    }

    public void Test_ActorBattlePositionFallsBackToTheDocumentedDefaults()
    {
        var (_, x, y) = Rm2kBattleAnimations.ActorBattleInfo(Bank("rm2003"), 1);
        AssertTrue(x > 0 && y > 0, "a position is returned (" + x + "," + y + ")");
        var (a, dx, dy) = Rm2kBattleAnimations.ActorBattleInfo(null, 1);
        AssertEq(a, 0, "no animation without a bank");
        AssertEq(dx * 1000 + dy, 220120, "defaults 220,120");
    }
}
