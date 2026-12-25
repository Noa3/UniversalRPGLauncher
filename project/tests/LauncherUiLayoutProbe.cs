using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.App.Ui;
using UniversalRPG.Plugins;

namespace UniversalRPG.Tests;

/// <summary>Renders the real launcher in isolated settings and checks responsive controls.</summary>
public partial class LauncherUiLayoutProbe : Node
{
    private Main _main = null!;
    private string _output = "";

    public override async void _Ready()
    {
        try
        {
            _output = System.Environment.GetEnvironmentVariable("URPG_GUI_PROBE_OUTPUT")
                ?? throw new InvalidOperationException("Set URPG_GUI_PROBE_OUTPUT to an owned scratch directory.");
            Directory.CreateDirectory(_output);
            var library = new GameLibrary(pSettingsPath: Path.Combine(_output, "library.cfg"));
            library.SetRootPath(Path.Combine(_output, "games"));
            _main = new Main();
            Field<GameLibrary>("_library").Dispose();
            typeof(Main).GetField("_library", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_main, library);
            _main.PlayerSettingsPath = Path.Combine(_output, "player.cfg");
            _main.SaveRootPath = Path.Combine(_output, "saves");
            _main.UserDataPath = Path.Combine(_output, "user_data.cfg");
            _main.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(_main);
            var timeout = DateTime.UtcNow.AddSeconds(10);
            while (Field<object?>("_scanOperation") != null)
            {
                if (DateTime.UtcNow > timeout) throw new TimeoutException("Isolated initial scan did not finish.");
                await Frames();
            }
            await Capture("empty");
            var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/rm2k-dragon-destiny");
            var entry = library.Import(fixture, false) ?? throw new InvalidOperationException("Fixture not imported.");
            if (!library.TrySelectEngine(entry, EnginePluginIds.RpgMaker2000, out var error))
                throw new InvalidOperationException(error);
            Invoke("DisplayLibrary");
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            GetWindow().ContentScaleSize = Vector2I.Zero;
            foreach (var size in new[] { new Vector2I(1100, 700), new Vector2I(768, 900),
                new Vector2I(375, 900), new Vector2I(320, 900), new Vector2I(1440, 900) })
            {
                GetWindow().Size = size;
                await Frames();
                Invoke("ApplyResponsiveLayout");
                await Frames();
                if (Field<ItemList>("_gameList").Size.Y < 120)
                    throw new InvalidOperationException($"The game list collapsed at {size}: {Field<ItemList>("_gameList").Size}");
                foreach (var control in new Control[] { Field<LineEdit>("_librarySearch"),
                    Field<OptionButton>("_librarySort"), Field<Button>("_chooseFolderButton"), Field<Button>("_launchButton") })
                {
                    var rect = control.GetGlobalRect();
                    if (rect.Position.X < -1 || rect.End.X > GetViewport().GetVisibleRect().Size.X + 1)
                    {
                        foreach (var child in _main.FindChildren("*", "Control", true, false).OfType<Control>()
                            .Where(p => p.IsVisibleInTree() && p.GetCombinedMinimumSize().X > size.X - 28))
                            GD.Print($"Oversized minimum: {child.GetPath()} {child.GetCombinedMinimumSize()}");
                        throw new InvalidOperationException($"{control.Name} overflows at {size}: {rect}");
                    }
                }
                var launch = Field<Button>("_launchButton");
                if (size.X >= 1000 && launch.GetGlobalRect().End.Y > size.Y)
                    throw new InvalidOperationException("The desktop launch action is below the fold.");
                await Capture($"library-{size.X}");
            }
            GetWindow().Size = new Vector2I(1100, 700);
            await Frames();
            GetWindow().PushInput(new InputEventKey { Keycode = Key.F, CtrlPressed = true, Pressed = true });
            await Frames();
            var search = Field<LineEdit>("_librarySearch");
            if (!search.HasFocus()) throw new InvalidOperationException("Ctrl+F did not focus library search.");
            foreach (var letter in "no-match")
                GetWindow().PushInput(new InputEventKey { Unicode = letter, Pressed = true });
            await Frames();
            if (Field<ItemList>("_gameList").ItemCount != 0 || !Field<Button>("_launchButton").Disabled)
                throw new InvalidOperationException("Typed search did not clear the hidden launch selection.");
            await Capture("no-matches");
            search.Text = "";
            search.EmitSignal(LineEdit.SignalName.TextChanged, "");
            var settings = (Button)_main.FindChild("LauncherPreferencesButton", true, false);
            settings.ButtonPressed = true;
            await Frames();
            await Capture("preferences");
            settings.ButtonPressed = false;
            GetWindow().Size = new Vector2I(375, 900);
            await Frames();
            settings.ButtonPressed = true;
            await Frames();
            await Capture("preferences-375");
            // Favorites pin a game and mark it in the list.
            var favorite = Field<Button>("_favoriteButton");
            if (!favorite.Visible) throw new InvalidOperationException("The favorite button is hidden for a selected game.");
            favorite.ButtonPressed = true;
            await Frames();
            if (!Field<ItemList>("_gameList").GetItemText(0).StartsWith("★"))
                throw new InvalidOperationException("A favorite game is not marked in the list.");
            await Capture("favorite");
            // Key remapping dialog: capture a key, refuse a key already in use.
            GetWindow().Size = new Vector2I(1100, 700);
            Invoke("OpenControlsDialog");
            await Frames();
            var dialog = Field<Window>("_controlsDialog");
            var bindConfirm = (Button)dialog.FindChild("BindConfirm", true, false)!;
            bindConfirm.EmitSignal(BaseButton.SignalName.Pressed);
            typeof(Main).GetMethod("OnControlsInput", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_main, new object[] { new InputEventKey { Keycode = Key.Up, Pressed = true } });
            if (bindConfirm.Text == "Up") throw new InvalidOperationException("A key already used by another action was accepted.");
            typeof(Main).GetMethod("OnControlsInput", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_main, new object[] { new InputEventKey { Keycode = Key.Z, Pressed = true } });
            if (bindConfirm.Text != "Z") throw new InvalidOperationException("Remapping Confirm to Z failed: " + bindConfirm.Text);
            await Capture("controls");
            dialog.Hide();
            // Saves dialog: list a save, export it and import it again.
            var game = Field<UniversalRPG.App.Library.GameLibrary.GameEntry?>("_selectedGame")!;
            var saveId = UniversalRPG.Core.GameSaveStore.GameIdFor("rm2k", game.Title, game.Path);
            var envelope = new UniversalRPG.Core.SaveEnvelope("rm2k", 1, "Chapter 1", 2, DateTime.UtcNow, 3700, "{}");
            if (!UniversalRPG.Core.GameSaveStore.Save(Path.Combine(_output, "saves"), saveId, envelope, out var saveProblem))
                throw new InvalidOperationException(saveProblem);
            if (!Field<Button>("_savesButton").Visible) throw new InvalidOperationException("The saves button is hidden for an RM2k game.");
            Invoke("OpenSavesDialog");
            await Frames();
            var savesList = Field<ItemList>("_savesList");
            if (savesList.ItemCount != 1 || !savesList.GetItemText(0).Contains("Chapter 1"))
                throw new InvalidOperationException("The saves list does not show the save.");
            await Capture("saves");
            var zip = Path.Combine(_output, "saves-backup.zip");
            typeof(Main).GetMethod("ExportSaves", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, new object[] { zip });
            if (!File.Exists(zip)) throw new InvalidOperationException("Export wrote no file.");
            UniversalRPG.Core.GameSaveStore.Remove(Path.Combine(_output, "saves"), saveId, 2);
            typeof(Main).GetMethod("ImportSaves", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, new object[] { zip });
            if (UniversalRPG.Core.GameSaveStore.List(Path.Combine(_output, "saves"), saveId).Count != 1)
                throw new InvalidOperationException("Import did not restore the save.");
            Field<Window>("_savesDialog").Hide();
            // On-screen gamepad: shown over the game, reachable in both orientations, and it reports actions.
            settings.ButtonPressed = false;
            Field<object>("_playerSettings").GetType().GetProperty("Gamepad")!
                .SetValue(Field<object>("_playerSettings"), UniversalRPG.App.Ui.GamepadMode.Always);
            Invoke("ApplyPlayerSettings");
            _main.SetProcess(false); // the launcher would hide the game screen again: no game is running
            var screen = Field<Control>("_gameScreen");
            screen.Visible = true;
            var pad = Field<VirtualGamepad>("_gamepad");
            await Frames();
            if (!pad.Visible) throw new InvalidOperationException("The gamepad is hidden although it is set to always show.");
            var pressed = new System.Collections.Generic.List<string>();
            pad.ActionChanged += (a, down) => pressed.Add($"{a}:{down}");
            foreach (var size in new[] { new Vector2I(375, 812), new Vector2I(812, 375) })
            {
                GetWindow().Size = size;
                await Frames();
                var confirm = VirtualGamepadLayout.ButtonCenter(GamepadTarget.Confirm, pad.Size, 1f, false);
                if (confirm.X > size.X || confirm.Y > size.Y) throw new InvalidOperationException($"Confirm is off screen at {size}.");
                pressed.Clear();
                pad._Input(new InputEventScreenTouch { Index = 0, Pressed = true, Position = confirm });
                pad._Input(new InputEventScreenTouch { Index = 0, Pressed = false, Position = confirm });
                if (string.Join(",", pressed) != "Confirm:True,Confirm:False")
                    throw new InvalidOperationException("Touch on Confirm produced: " + string.Join(",", pressed));
                await Capture($"gamepad-{size.X}x{size.Y}");
            }
            screen.Visible = false;
            if (pad.Visible) throw new InvalidOperationException("The gamepad stays visible outside a game.");
            GD.Print("Launcher GUI probe passed: five viewport widths, typed search, Ctrl+F, empty and preferences states, gamepad.");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError(exception.ToString());
            GetTree().Quit(1);
        }
    }

    private async Task Frames()
    {
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Capture(string pName)
    {
        await Frames();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var error = GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_output, pName + ".png"));
        if (error != Error.Ok) throw new IOException($"Could not capture {pName}: {error}");
    }

    private T Field<T>(string pName) => (T)typeof(Main)
        .GetField(pName, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;

    private void Invoke(string pName) => typeof(Main)
        .GetMethod(pName, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, null);
}
