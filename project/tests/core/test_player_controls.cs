using System.IO;
using Godot;
using UniversalRPG.App.Ui;
using UniversalRPG.Rm2k.Input;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Touch gamepad geometry and accessibility settings (M8).</summary>
public partial class TestPlayerControls : TestBase
{
    private static readonly Vector2 Phone = new(1080, 2400);
    private static readonly Vector2 Landscape = new(2400, 1080);

    public void Test_DpadResolvesFourDirections()
    {
        foreach (var size in new[] { Phone, Landscape })
        foreach (var mirrored in new[] { false, true })
        {
            var c = VirtualGamepadLayout.DpadCenter(size, 1f, mirrored);
            var r = VirtualGamepadLayout.DpadRadius(size, 1f);
            AssertEq(VirtualGamepadLayout.HitTest(c + new Vector2(0, -r * 0.7f), size, 1f, mirrored), GamepadTarget.Up);
            AssertEq(VirtualGamepadLayout.HitTest(c + new Vector2(0, r * 0.7f), size, 1f, mirrored), GamepadTarget.Down);
            AssertEq(VirtualGamepadLayout.HitTest(c + new Vector2(-r * 0.7f, 0), size, 1f, mirrored), GamepadTarget.Left);
            AssertEq(VirtualGamepadLayout.HitTest(c + new Vector2(r * 0.7f, 0), size, 1f, mirrored), GamepadTarget.Right);
            AssertEq(VirtualGamepadLayout.HitTest(c, size, 1f, mirrored), GamepadTarget.None, "centre is a dead zone");
        }
    }

    public void Test_ButtonsAreOnScreenAndDoNotOverlap()
    {
        foreach (var size in new[] { Phone, Landscape, new Vector2(320, 480) })
        foreach (var scale in new[] { 0.7f, 1f, 1.5f })
        foreach (var mirrored in new[] { false, true })
        {
            var rect = new Rect2(Vector2.Zero, size);
            var targets = new[] { GamepadTarget.Confirm, GamepadTarget.Cancel, GamepadTarget.Pause, GamepadTarget.Menu };
            foreach (var t in targets)
            {
                var c = VirtualGamepadLayout.ButtonCenter(t, size, scale, mirrored);
                AssertTrue(rect.HasPoint(c), $"{t} off screen at {size} x{scale}");
                AssertEq(VirtualGamepadLayout.HitTest(c, size, scale, mirrored), t, $"{t} not hit at its own centre");
            }
            AssertTrue(VirtualGamepadLayout.ButtonCenter(GamepadTarget.Confirm, size, scale, mirrored)
                .DistanceTo(VirtualGamepadLayout.ButtonCenter(GamepadTarget.Cancel, size, scale, mirrored))
                > VirtualGamepadLayout.ButtonRadius(size, scale) * 1.5f, "confirm and cancel overlap");
        }
    }

    public void Test_GamepadMapsToInputActions()
    {
        AssertEq(VirtualGamepadLayout.ToAction(GamepadTarget.Confirm), Rm2kInputAction.Confirm);
        AssertEq(VirtualGamepadLayout.ToAction(GamepadTarget.Cancel), Rm2kInputAction.Cancel);
        AssertEq(VirtualGamepadLayout.ToAction(GamepadTarget.Pause), Rm2kInputAction.None);
        var mapper = new Rm2kInputMapper();
        AssertEq(mapper.GetKey(Rm2kInputAction.MoveUp), Key.Up);
        AssertTrue(mapper.BindKey(Rm2kInputAction.Confirm, Key.Z));
        AssertEq(mapper.GetKey(Rm2kInputAction.Confirm), Key.Z, "remapped key must be the one injected");
    }

    public void Test_SettingsRoundTripAndClamp()
    {
        var path = ProjectSettings.GlobalizePath("user://player-settings-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var s = new PlayerSettings { TextScale = 1.5f, HighContrast = true, Gamepad = GamepadMode.Always,
                GamepadScale = 1.2f, GamepadOpacity = 0.5f, GamepadMirrored = true };
            AssertEq(s.Save(path), Error.Ok);
            var loaded = PlayerSettings.Load(path);
            AssertEq(loaded.TextScale, 1.5f);
            AssertTrue(loaded.HighContrast && loaded.GamepadMirrored);
            AssertEq(loaded.Gamepad, GamepadMode.Always);
            AssertEq(loaded.GamepadScale, 1.2f);
            AssertEq(loaded.GamepadOpacity, 0.5f);
            s.TextScale = 99f; s.GamepadScale = -3f; s.GamepadOpacity = float.NaN;
            AssertEq(s.TextScale, PlayerSettings.MaxTextScale);
            AssertEq(s.GamepadScale, PlayerSettings.MinGamepadScale);
            AssertEq(s.GamepadOpacity, 0.8f);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_CorruptSettingsFallBackToDefaults()
    {
        var path = ProjectSettings.GlobalizePath("user://player-corrupt-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            File.WriteAllText(path, "[player]\ntext_scale=\"huge\"\ngamepad=\"banana\"\nhigh_contrast=7\ngamepad_scale=1000.0\n");
            var s = PlayerSettings.Load(path);
            AssertEq(s.TextScale, 1f);
            AssertEq(s.Gamepad, GamepadMode.Auto);
            AssertFalse(s.HighContrast);
            AssertEq(s.GamepadScale, PlayerSettings.MaxGamepadScale);
            AssertEq(PlayerSettings.Load(path + ".missing").TextScale, 1f);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_GamepadVisibilityRule()
    {
        var s = new PlayerSettings();
        AssertTrue(s.ShouldShowGamepad(true));
        AssertFalse(s.ShouldShowGamepad(false));
        s.Gamepad = GamepadMode.Always; AssertTrue(s.ShouldShowGamepad(false));
        s.Gamepad = GamepadMode.Never; AssertFalse(s.ShouldShowGamepad(true));
    }

    public void Test_UserDataKeepsFavoritesAndPlayTime()
    {
        var path = ProjectSettings.GlobalizePath("user://userdata-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var data = new UniversalRPG.App.Library.GameUserData(path);
            AssertFalse(data.IsFavorite("g1"));
            data.SetFavorite("g1", true);
            data.AddPlayTime("g1", 125, 1000);
            data.AddPlayTime("g1", -5);
            data.AddPlayTime("g1", double.NaN);
            data.AddPlayTime("g1", 0.4);
            var again = new UniversalRPG.App.Library.GameUserData(path);
            AssertTrue(again.IsFavorite("g1"));
            AssertFalse(again.IsFavorite("g2"));
            AssertEq(again.PlaySeconds("g1"), 125L);
            AssertEq(again.LastPlayedUnix("g1"), 1000L);
            AssertEq(UniversalRPG.App.Library.GameUserData.FormatPlayTime(3900), "1 h 05 min");
            AssertEq(UniversalRPG.App.Library.GameUserData.FormatPlayTime(600), "10 min");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_VolumeIsClampedAndPersisted()
    {
        var path = ProjectSettings.GlobalizePath("user://vol-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var s = new PlayerSettings { MasterVolume = 7f };
            AssertEq(s.MasterVolume, 1f);
            s.MasterVolume = 0.35f;
            s.Save(path);
            AssertEq(PlayerSettings.Load(path).MasterVolume, 0.35f);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_KeyRemapRoundTripAndMapperUse()
    {
        var path = ProjectSettings.GlobalizePath("user://keys-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var s = new PlayerSettings();
            s.KeyBindings[Rm2kInputAction.Confirm] = Key.Z;
            s.KeyBindings[Rm2kInputAction.Cancel] = Key.X;
            s.Save(path);
            var loaded = PlayerSettings.Load(path);
            AssertEq(loaded.KeyBindings[Rm2kInputAction.Confirm], Key.Z);
            var mapper = new Rm2kInputMapper();
            foreach (var (action, key) in loaded.KeyBindings) mapper.BindKey(action, key);
            AssertEq(mapper.GetAction(Key.Z), Rm2kInputAction.Confirm);
            AssertEq(mapper.GetAction(Key.Enter), Rm2kInputAction.None, "old confirm keys are replaced");
            mapper.ResetDefaults();
            AssertEq(mapper.GetAction(Key.Enter), Rm2kInputAction.Confirm);
            AssertEq(mapper.GetAction(Key.Z), Rm2kInputAction.None);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_UnsafeOrDuplicateKeyBindingsAreDropped()
    {
        var path = ProjectSettings.GlobalizePath("user://keys-bad-" + System.Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            File.WriteAllText(path, $"[keys]\nConfirm={(long)Key.F4}\nCancel={(long)Key.Z}\nMenu={(long)Key.Z}\nMoveUp=99999999\nMoveDown=\"x\"\n");
            var s = PlayerSettings.Load(path);
            AssertFalse(s.KeyBindings.ContainsKey(Rm2kInputAction.Confirm), "F4 belongs to the pause menu");
            AssertEq(s.KeyBindings[Rm2kInputAction.Cancel], Key.Z);
            AssertFalse(s.KeyBindings.ContainsKey(Rm2kInputAction.Menu), "a key may serve only one action");
            AssertFalse(s.KeyBindings.ContainsKey(Rm2kInputAction.MoveUp));
            AssertFalse(s.KeyBindings.ContainsKey(Rm2kInputAction.MoveDown));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public void Test_SavesViewMapsEnginesAndListsNativeFiles()
    {
        AssertEq(UniversalRPG.App.Library.GameSavesView.SaveEngineId("rpg-maker-2003"), "rm2k");
        AssertEq(UniversalRPG.App.Library.GameSavesView.SaveEngineId("rpg-maker-mv"), "mz");
        AssertEq(UniversalRPG.App.Library.GameSavesView.SaveEngineId("wolf-rpg"), (string?)null);
        var root = ProjectSettings.GlobalizePath("user://savesview-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "game-1");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "file1.rmmzsave"), "x");
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "x");
            var rows = UniversalRPG.App.Library.GameSavesView.Describe(root, "mz", "game-1");
            AssertEq(rows.Count, 1);
            AssertTrue(rows[0].Native);
            AssertEq(UniversalRPG.App.Library.GameSavesView.Describe(root, "rm2k", "game-1").Count, 0);
            AssertEq(UniversalRPG.App.Library.GameSavesView.Describe(root, "rm2k", "missing").Count, 0);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
