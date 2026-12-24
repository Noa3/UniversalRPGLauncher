using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.App.Ui;
using UniversalRPG.Plugins;
using UniversalRPG.Web;

namespace UniversalRPG.Tests;

/// <summary>
/// Plays a generated MV project through the real launcher window and writes screenshots.
/// URPG_PLAY_GAME = project directory, URPG_PLAY_OUTPUT = scratch directory for the shots.
/// Run under xvfb-run with --rendering-driver opengl3 (see scripts/play_probe.sh).
/// </summary>
public partial class MvPlayProbe : Node
{
    private Main _main = null!;
    private string _out = "";

    public override async void _Ready()
    {
        try
        {
            var game = System.Environment.GetEnvironmentVariable("URPG_PLAY_GAME")
                ?? throw new InvalidOperationException("Set URPG_PLAY_GAME.");
            _out = System.Environment.GetEnvironmentVariable("URPG_PLAY_OUTPUT")
                ?? throw new InvalidOperationException("Set URPG_PLAY_OUTPUT.");
            Directory.CreateDirectory(_out);
            var library = new GameLibrary(pSettingsPath: Path.Combine(_out, "library.cfg"));
            library.SetRootPath(Path.Combine(_out, "games"));
            _main = new Main();
            Field<GameLibrary>("_library").Dispose();
            typeof(Main).GetField("_library", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_main, library);
            _main.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(_main);
            GetWindow().Size = new Vector2I(1100, 800);
            await Frames(10);
            var entry = library.Import(game, false) ?? throw new InvalidOperationException("not imported");
            if (!library.TrySelectEngine(entry, EnginePluginIds.RpgMakerMv, out var error))
                throw new InvalidOperationException(error);
            Invoke("DisplayLibrary");
            typeof(Main).GetField("_selectedGame", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_main, entry);
            await Capture("00_library");
            Invoke("LaunchSelectedGame");
            await Frames(240);
            await Capture("01_title");
            GD.Print("AUDIO bgm channel playing: " + Field<MzAudioOutput>("_mzAudio").Traegt(0));
            await Press(Key.Enter, 60); await Capture("02_map");
            if (System.Environment.GetEnvironmentVariable("URPG_PLAY_BATTLE") == "1")
            {
                await Press(Key.Up, 40); await Press(Key.Up, 40);
                await Press(Key.Enter, 30); await Press(Key.Enter, 30);
                await Press(Key.Enter, 40); await Capture("b1_battle_start");
                await Press(Key.Enter, 20); await Capture("b1b_troop_message");
                await Press(Key.Enter, 20); await Capture("b2_commands");
                await Press(Key.Down, 5); await Press(Key.Enter, 20); await Capture("b3_skills");
                await Press(Key.Enter, 20); await Capture("b4_target");
                await Press(Key.Enter, 2); await Capture("b5_log");
                for (var i = 0; i < 6; i++) await Press(Key.Enter, 15);
                await Capture("b6_after");
                await Frames(60); await Capture("b7_back_on_map");
                GD.Print("battle probe finished");
                GetTree().Quit(0);
                return;
            }
            await Press(Key.Up, 40); await Press(Key.Up, 40); await Capture("03_next_to_elder");
            await Press(Key.Enter, 30); await Capture("04_message");
            await Press(Key.Enter, 30); await Capture("05_choice");
            await Press(Key.Down, 10); await Capture("06_choice_second");
            await Press(Key.Enter, 90); await Capture("07_cave");
            await Capture("07a_after_transfer_message");
            await Press(Key.Enter, 30);
            await Press(Key.Escape, 20); await Capture("08_menu");
            await Press(Key.Down, 5); await Press(Key.Down, 5); await Capture("09_menu_down");
            await Press(Key.Escape, 20);
            for (var i = 0; i < 5; i++) await Press(Key.Up, 30);
            await Capture("10_next_to_cave_npc");
            await Press(Key.Enter, 30); await Capture("11_cave_npc_message");
            await Press(Key.Enter, 60); await Capture("12_save_screen");
            await Press(Key.Down, 5); await Press(Key.Down, 5); await Capture("12b_save_screen_cursor");
            await Press(Key.Enter, 30); await Capture("13_after_save");
            await Press(Key.Escape, 20); await Capture("14_menu_again");
            GD.Print("MV play probe finished; screenshots in " + _out);
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError(exception.ToString());
            GetTree().Quit(1);
        }
    }
    private async Task Frames(int n)
    {
        for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Press(Key key, int after)
    {
        GetWindow().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        await Frames(2);
        GetWindow().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await Frames(after);
    }

    private async Task Capture(string name)
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var error = GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_out, name + ".png"));
        if (error != Error.Ok) throw new IOException($"capture {name}: {error}");
    }

    private T Field<T>(string name) => (T)typeof(Main)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;

    private void Invoke(string name) => typeof(Main)
        .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, null);
}
