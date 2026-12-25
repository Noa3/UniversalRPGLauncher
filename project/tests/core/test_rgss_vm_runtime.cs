using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UniversalRPG.Core;
using UniversalRPG.Plugins;
using UniversalRPG.RgssVm;
using UniversalRPG.RubyVm;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Runs synthetic RGSS games (own scripts, no third-party assets) on the managed Ruby VM.</summary>
public partial class TestRgssVmRuntime : TestBase
{
    private static readonly string[] Ids = { EnginePluginIds.RpgMakerXp, EnginePluginIds.RpgMakerVx, EnginePluginIds.RpgMakerVxAce };
    private static readonly string[] Ext = { ".rxdata", ".rvdata", ".rvdata2" };

    private static string MakeGame(int gen, string script)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rgssvm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Data"));
        File.WriteAllText(Path.Combine(dir, "Game.ini"), "[Game]\nTitle=Fixture\nLibrary=" + new[] { "RGSS104E.dll", "RGSS202E.dll", "RGSS301.dll" }[gen] + "\n");
        File.WriteAllBytes(Path.Combine(dir, new[] { "RGSS104E.dll", "RGSS202E.dll", "RGSS301.dll" }[gen]), new byte[] { 0x4D, 0x5A });   // the runtime library is only detected, never executed
        // Scripts file = Marshal of [[id, name, zlib(code)]], written by the VM's own Marshal
        var it = new Interp();
        byte[] z;
        using (var ms = new MemoryStream())
        {
            using (var zs = new ZLibStream(ms, CompressionLevel.Fastest, true)) { var b = System.Text.Encoding.UTF8.GetBytes(script); zs.Write(b, 0, b.Length); }
            z = ms.ToArray();
        }
        var row = new RArray(new System.Collections.Generic.List<object?> { 1L, new RString("Main"), RString.FromBytes(z, true) });
        var all = new RArray(new System.Collections.Generic.List<object?> { row });
        var dumped = (RString)it.Send(it.ObjectClass.Consts["Marshal"], "dump", all)!;
        File.WriteAllBytes(Path.Combine(dir, "Data", "Scripts" + Ext[gen]), dumped.ToBytes());
        return dir;
    }

    private RgssVmRuntime Start(int gen, string dir, string? save, string? saveRoot = null)
    {
        var registry = BuiltInEnginePluginCatalog.CreateRuntimeRegistry();
        var game = new PluginGameInfo { GameDirectory = dir, EngineId = Ids[gen], EngineVersion = new Version(1, 0), Generation = new[] { "xp", "vx", "vx-ace" }[gen], DetectorScore = 3 };
        var sel = registry.Select(game);
        AssertTrue(sel.Success, "select: " + sel.Error?.Message);
        var rt = registry.CreateRuntime(sel.Value!);
        AssertTrue(rt.Success, "create: " + rt.Error?.Message);
        var vm = (RgssVmRuntime)rt.Value!;
        vm.SaveDirectory = save; vm.SaveRoot = saveRoot;
        var init = vm.Initialize(new EnginePluginRuntimeContext(game, sel.Value!));
        AssertTrue(init.Success, init.Error?.Message ?? "init");
        AssertTrue(vm.Start().Success);
        return vm;
    }

    private const string Common = @"
bmp = Bitmap.new(32, 32); bmp.fill_rect(0, 0, 32, 32, Color.new(255, 0, 0))
s = Sprite.new; s.bitmap = bmp; s.x = 10; s.y = 20
n = 0
loop do
  Graphics.update; Input.update
  n += 1
  s.x += 1
  if n == 3
    File.open('Save1.dat', 'wb') { |f| Marshal.dump([n, s.x, Color.new(1, 2, 3, 4)], f) }
  end
  break if n == 5
end
";

    public void Test_AllThreeGenerationsRunAScriptAndPresentFrames()
    {
        for (var gen = 0; gen < 3; gen++)
        {
            var dir = MakeGame(gen, Common); var save = Path.Combine(dir, "_save");
            try
            {
                using var vm = Start(gen, dir, save);
                vm.Step();
                AssertEq(vm.Frames, 1);
                var f = vm.RenderedFrame!;
                AssertEq(f.Width, gen == 0 ? 640 : 544); AssertEq(f.Height, gen == 0 ? 480 : 416);
                var px = f.CopyPixels();
                var o = (20 * f.Width + 11) * 4;   // sprite pixel after the first x += 1 has not happened yet -> still at x=10
                AssertEq(px.Pixels[(20 * f.Width + 10) * 4], (byte)255, "sprite is red at its origin");
                AssertEq(px.Pixels[(100 * f.Width + 300) * 4 + 3], (byte)255, "frame is opaque");
                for (var k = 0; k < 10; k++) vm.Step();
                AssertTrue(vm.GameEnded, "script finished");
                AssertEq(vm.ScriptProblems.Count, 0, string.Join("; ", vm.ScriptProblems));
                AssertTrue(File.Exists(Path.Combine(save, "Save1.dat")), "save file went to the save folder");
                var game = Path.Combine(dir, "Save1.dat");
                AssertFalse(File.Exists(game), "nothing is written into the game folder");
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    public void Test_InputReachesTheScriptAsNormalKeys()
    {
        var dir = MakeGame(2, @"
sp = Sprite.new
b = Bitmap.new(4, 4); b.fill_rect(0, 0, 4, 4, Color.new(0, 255, 0)); sp.bitmap = b
x = 0
loop do
  Input.update
  x += 8 if Input.press?(Input::RIGHT)
  sp.x = x
  Graphics.update
end
");
        try
        {
            using var vm = Start(2, dir, Path.Combine(dir, "_s"));
            vm.Step();
            vm.SetKey(UniversalRPG.Rgss.RgssKey.Right, true);
            vm.Step(); vm.Step(); vm.Step();
            var f = vm.RenderedFrame!.CopyPixels();
            var green = Enumerable.Range(0, f.Width).Where(x => f.Pixels[(1 * f.Width + x) * 4 + 1] == 255 && f.Pixels[(1 * f.Width + x) * 4] == 0).ToList();
            AssertEq(green.First(), 24, "three frames of RIGHT move the sprite 24 px");
        }
        finally { Directory.Delete(dir, true); }
    }

    public void Test_ScriptErrorIsReportedAndEndsTheGameWithoutCrash()
    {
        var dir = MakeGame(0, "Graphics.update\nraise 'kaputt'\n");
        try
        {
            using var vm = Start(0, dir, Path.Combine(dir, "_s"));
            vm.Step(); vm.Step();
            AssertTrue(vm.GameEnded);
            AssertTrue(vm.ScriptProblems.Any(p => p.Contains("kaputt")), string.Join("; ", vm.ScriptProblems));
        }
        finally { Directory.Delete(dir, true); }
    }

    public void Test_EndlessScriptLoopWithoutGraphicsUpdateIsStopped()
    {
        var dir = MakeGame(1, "loop { }\n");
        try
        {
            using var vm = Start(1, dir, Path.Combine(dir, "_s"));
            vm.Step();
            AssertTrue(vm.GameEnded);
            AssertTrue(vm.ScriptProblems.Count == 1, string.Join("; ", vm.ScriptProblems));
        }
        finally { Directory.Delete(dir, true); }
    }

    public void Test_GameCannotReadOutsideItsFolder()
    {
        var dir = MakeGame(2, @"
r = []
['/etc/passwd', '../x', 'C:/Windows/win.ini'].each { |p| r << (File.exist?(p) ? 1 : 0) }
begin; File.read('/etc/passwd'); r << 1; rescue Exception; r << 0; end
File.open('res.txt', 'w') { |f| f.write(r.join(',')) }
Graphics.update
");
        try
        {
            using var vm = Start(2, dir, Path.Combine(dir, "_s"));
            vm.Step(); vm.Step();
            AssertEq(vm.ScriptProblems.Count, 0, string.Join("; ", vm.ScriptProblems));
            AssertEq(File.ReadAllText(Path.Combine(dir, "_s", "res.txt")), "0,0,0,0");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static string FixtureScript => File.ReadAllText(Godot.ProjectSettings.GlobalizePath("res://tests/rgss_fixtures/mini_game.rb"));

    private static byte[] Px(RgssVmRuntime vm, int x, int y)
    {
        var f = vm.RenderedFrame!.CopyPixels(); var o = (y * f.Width + x) * 4;
        return new[] { f.Pixels[o], f.Pixels[o + 1], f.Pixels[o + 2] };
    }
    private static void Tap(RgssVmRuntime vm, UniversalRPG.Rgss.RgssKey key, int frames = 2)
    {
        vm.SetKey(key, true); for (var i = 0; i < frames; i++) vm.Step();
        vm.SetKey(key, false); vm.Step();
    }

    public void Test_FixtureGameTitleMapSaveAndContinueOnAllGenerations()
    {
        for (var gen = 0; gen < 3; gen++)
        {
            var dir = MakeGame(gen, FixtureScript); var save = Path.Combine(dir, "_save");
            try
            {
                using (var vm = Start(gen, dir, save))
                {
                    for (var i = 0; i < 14; i++) vm.Step();   // 10 frames of transition
                    AssertEq(Px(vm, 5, 5).ToArray().SequenceEqual(new byte[] { 10, 10, 60 }), true, $"gen {gen}: title background. problems: {string.Join("; ", vm.ScriptProblems)}");
                    AssertEq(Px(vm, 240, 215).ToArray().SequenceEqual(new byte[] { 10, 10, 60 }), false, $"gen {gen}: the command window is drawn over the background");
                    Tap(vm, UniversalRPG.Rgss.RgssKey.Enter);                     // New Game -> map
                    for (var i = 0; i < 14; i++) vm.Step();
                    AssertEq(vm.ScriptProblems.Count, 0, string.Join("; ", vm.ScriptProblems));
                    AssertEq(Px(vm, 4 * 32 + 8, 4 * 32 + 8).ToArray().SequenceEqual(new byte[] { 255, 255, 0 }), true, $"gen {gen}: hero at the start tile");
                    AssertEq(Px(vm, 300, 60).ToArray().SequenceEqual(new byte[] { 0, 160, 0 }), true, $"gen {gen}: tilemap grass");
                    vm.SetKey(UniversalRPG.Rgss.RgssKey.Right, true); vm.Step(); vm.Step(); vm.SetKey(UniversalRPG.Rgss.RgssKey.Right, false); vm.Step();
                    AssertEq(Px(vm, 4 * 32 + 8, 4 * 32 + 8).ToArray().SequenceEqual(new byte[] { 255, 255, 0 }), false, $"gen {gen}: hero left the start tile");
                    AssertEq(Px(vm, 5 * 32 + 8, 4 * 32 + 8).ToArray().SequenceEqual(new byte[] { 255, 255, 0 }) || Px(vm, 6 * 32 + 8, 4 * 32 + 8).ToArray().SequenceEqual(new byte[] { 255, 255, 0 }), true, $"gen {gen}: hero walked right");
                    Tap(vm, UniversalRPG.Rgss.RgssKey.Escape);                    // save
                    vm.Step();
                }
                var fileBytes = File.ReadAllBytes(Path.Combine(save, "Save1.dat"));
                AssertTrue(fileBytes.Length > 10 && fileBytes[0] == 4 && fileBytes[1] == 8, "a Ruby Marshal 4.8 file");
                AssertTrue(System.Text.Encoding.Latin1.GetString(fileBytes).Contains("Game_Party"));
                // a second session continues from the save
                using (var vm = Start(gen, dir, save))
                {
                    for (var i = 0; i < 14; i++) vm.Step();   // 10 frames of transition
                    Tap(vm, UniversalRPG.Rgss.RgssKey.Down);                      // Continue
                    Tap(vm, UniversalRPG.Rgss.RgssKey.Enter);
                    for (var i = 0; i < 14; i++) vm.Step();
                    AssertEq(vm.ScriptProblems.Count, 0, string.Join("; ", vm.ScriptProblems));
                    AssertEq(Px(vm, 4 * 32 + 8, 4 * 32 + 8).ToArray().SequenceEqual(new byte[] { 255, 255, 0 }), true, $"gen {gen}: map after Continue");
                }
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    public void Test_SavesLiveInTheSharedContainerPerGeneration()
    {
        var engines = new[] { "rgss-xp", "rgss-vx", "rgss-vxace" };
        for (var gen = 0; gen < 3; gen++)
        {
            var dir = MakeGame(gen, "File.open('Save2.dat','wb'){|f| f.write(Marshal.dump({:gold=>42}))}\nGraphics.update\nputs File.exist?('Save2.dat')\nGraphics.update\n");
            var root = Path.Combine(dir, "_root");
            try
            {
                using (var vm = Start(gen, dir, null, root)) { vm.Step(); vm.Step(); AssertEq(vm.ScriptProblems.Count, 0, string.Join("; ", vm.ScriptProblems)); }
                var slots = Directory.GetFiles(root, "slot1.urpgsave", SearchOption.AllDirectories);
                AssertEq(slots.Length, 1, "one container file for the game");
                AssertTrue(UniversalRPG.Core.GameSaveStore.TryLoadFile(slots[0], engines[gen], out var env, out var problem), problem);
                AssertTrue(env!.PayloadJson.Contains("Save2.dat"));
                AssertEq(Directory.GetFiles(dir, "Save2*").Length, 0, "nothing is written into the game folder");
                // a second session sees the file; a corrupt container is reported and the game still runs
                var dir2 = dir;
                using (var vm = Start(gen, dir2, null, root)) { AssertEq(vm.SaveProblem, ""); }
                File.WriteAllBytes(slots[0], new byte[] { 1, 2, 3 });
                using (var vm = Start(gen, dir2, null, root)) { AssertTrue(vm.SaveProblem.Length > 0, "corrupt save container is reported"); vm.Step(); AssertEq(vm.Frames, 1); }
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
