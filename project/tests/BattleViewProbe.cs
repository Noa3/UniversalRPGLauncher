using System;
using System.IO;
using Godot;
using UniversalRPG.App.Ui;
using UniversalRPG.App;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Rm2k.Simulation;

namespace UniversalRPG.Tests;

/// <summary>Draws the gauge battle with a small synthetic game and saves screenshots.</summary>
public partial class BattleViewProbe : Node
{
    public override async void _Ready()
    {
        var output = System.Environment.GetEnvironmentVariable("URPG_BATTLE_PROBE_OUTPUT");
        if (string.IsNullOrEmpty(output)) { GD.PrintErr("Set URPG_BATTLE_PROBE_OUTPUT"); GetTree().Quit(2); return; }
        Directory.CreateDirectory(output);
        var game = System.Environment.GetEnvironmentVariable("URPG_BATTLE_PROBE_GAME");
        var gaugeMode = System.Environment.GetEnvironmentVariable("URPG_BATTLE_PROBE_GAUGE") != "0";
        var s = new GameSimulationState { MapId = 1, IsBattleActive = true };
        if (!string.IsNullOrEmpty(game))
        {
            s.GameRoot = game; s.BattleBackground = "probe_back";
        }
        foreach (var (id, name, hp) in new[] { (1, "Zack", 120), (2, "Mira", 90) })
        {
            s.PartyMemberIds.Add(id);
            var v = s.GetOrCreateActorValues(id);
            v.SetBaseParameter(0, hp); v.SetBaseParameter(1, 30); v.SetBaseParameter(2, 40);
            v.SetBaseParameter(3, 20); v.SetBaseParameter(4, 20); v.SetBaseParameter(5, 25 + id * 5);
            if (!string.IsNullOrEmpty(game)) { v.SpriteName = "probe_hero"; v.SpriteIndex = id - 1; }
            s.CurrentHp[id] = hp; s.CurrentSp[id] = 30; s.SetActorName(id, name);
        }
        for (var i = 0; i < 3; i++)
            s.TroopMembers.Add(new Godot.Collections.Dictionary
            {
                ["enemy_id"] = 1, ["name"] = "Slime " + (i + 1), ["hp"] = 60, ["max_hp"] = 60,
                ["attack"] = 30, ["defense"] = 5, ["spirit"] = 5, ["agility"] = 10 + i * 4, ["hidden"] = false,
                ["battler_name"] = "probe_slime", ["x"] = 70 + i * 55, ["y"] = 90 + i * 25,
            });
        var fixture = System.Environment.GetEnvironmentVariable("URPG_BATTLE_PROBE_LDB");
        s.DatabaseData = string.IsNullOrEmpty(fixture)
            ? new Godot.Collections.Dictionary { ["enemies"] = new Godot.Collections.Array() }
            : new UniversalRPG.Rm2k.Parser.Rm2kParser().ParseDatabase(fixture).GetData();
        var animList = Rm2kBattleAnimations.LoadAnimations(s.DatabaseData);
        var battlerList = Rm2kBattleAnimations.LoadBattlers(s.DatabaseData);
        if (!string.IsNullOrEmpty(game))
        {
            var need = new System.Collections.Generic.List<string>();
            foreach (var a in animList.Values) if (a.Frames.Count > 0) need.Add($"{(a.Large ? "Battle2" : "Battle")}/{a.Sheet}");
            for (var id = 1; id <= 2; id++)
            {
                var (bid, _, _) = Rm2kBattleAnimations.ActorBattleInfo(s.DatabaseData, id);
                if (battlerList.TryGetValue(bid, out var poses)) foreach (var p in poses) need.Add("BattleCharSet/" + p.Sheet);
            }
            File.WriteAllLines(Path.Combine(output, "needed.txt"), need);
        }
        var battle = new Rm2kBattleController(s, 7, gaugeMode);
        s.ActiveBattle = battle;
        var view = new Rm2kBattleView();
        view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        view.SetzeZustand(s);
        AddChild(view);
        GetWindow().Size = new Vector2I(640, 480);
        var animId = int.Parse(System.Environment.GetEnvironmentVariable("URPG_BATTLE_PROBE_ANIM") ?? "0");
        if (animId > 0)
        {
            battle.ShowAnimation(animId, false, 1);
            battle.ShowAnimation(animId, true, 0);
            await Frames(3);
            for (var k = 0; k < 4; k++) battle.Update();
            view.QueueRedraw();
            await Frames(3);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(output, $"{(gaugeMode ? "gauge" : "classic")}_anim.png"));
        }
        await Frames(3);
        for (var shot = 0; shot < 3; shot++)
        {
            for (var i = 0; i < 900 && battle.CurrentStage == Rm2kBattleController.Stage.Filling; i++) battle.Update();
            if (shot == 0) { for (var i = 0; i < 30; i++) battle.Update(); }
            view.QueueRedraw();
            await Frames(3);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(output, $"{(gaugeMode ? "gauge" : "classic")}_{shot}.png"));
            if (battle.CurrentStage == Rm2kBattleController.Stage.Command)
            {
                battle.Submit(Rm2kInputAction.Confirm); // Attack
                view.QueueRedraw(); await Frames(2);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(output, $"{(gaugeMode ? "gauge" : "classic")}_{shot}_target.png"));
                battle.Submit(Rm2kInputAction.Confirm);
            }
            for (var i = 0; i < 200 && battle.CurrentStage == Rm2kBattleController.Stage.Acting; i++) battle.Update();
        }
        GD.Print("battle probe done");
        GetTree().Quit(0);
    }

    private async System.Threading.Tasks.Task Frames(int n)
    {
        for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
