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
        var s = new GameSimulationState { MapId = 1, IsBattleActive = true };
        foreach (var (id, name, hp) in new[] { (1, "Zack", 120), (2, "Mira", 90) })
        {
            s.PartyMemberIds.Add(id);
            var v = s.GetOrCreateActorValues(id);
            v.SetBaseParameter(0, hp); v.SetBaseParameter(1, 30); v.SetBaseParameter(2, 40);
            v.SetBaseParameter(3, 20); v.SetBaseParameter(4, 20); v.SetBaseParameter(5, 25 + id * 5);
            s.CurrentHp[id] = hp; s.CurrentSp[id] = 30; s.SetActorName(id, name);
        }
        for (var i = 0; i < 3; i++)
            s.TroopMembers.Add(new Godot.Collections.Dictionary
            {
                ["enemy_id"] = 1, ["name"] = "Slime " + (i + 1), ["hp"] = 60, ["max_hp"] = 60,
                ["attack"] = 30, ["defense"] = 5, ["spirit"] = 5, ["agility"] = 10 + i * 4, ["hidden"] = false,
            });
        s.DatabaseData = new Godot.Collections.Dictionary { ["enemies"] = new Godot.Collections.Array() };
        var battle = new Rm2kBattleController(s, 7, true);
        s.ActiveBattle = battle;
        var view = new Rm2kBattleView();
        view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        view.SetzeZustand(s);
        AddChild(view);
        GetWindow().Size = new Vector2I(640, 480);
        await Frames(3);
        for (var shot = 0; shot < 3; shot++)
        {
            for (var i = 0; i < 900 && battle.CurrentStage == Rm2kBattleController.Stage.Filling; i++) battle.Update();
            if (shot == 0) { for (var i = 0; i < 30; i++) battle.Update(); }
            view.QueueRedraw();
            await Frames(3);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(output, $"gauge_{shot}.png"));
            if (battle.CurrentStage == Rm2kBattleController.Stage.Command)
            {
                battle.Submit(Rm2kInputAction.Confirm); // Attack
                view.QueueRedraw(); await Frames(2);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(output, $"gauge_{shot}_target.png"));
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
