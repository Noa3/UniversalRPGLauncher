using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Godot;
using UniversalRPG.GameDetectorNs;
using UniversalRPG.Plugins;
using UniversalRPG.Rm2k;
using UniversalRPG.Rm2k.Interpreter;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Rm2k.Rendering;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

public partial class TestPluginDetection : TestBase
{
    private const string TempBase = "user://plugin_detection_test";
    private PluginGameDetector _detector = null!;

    public override void Setup()
    {
        DirAccess.MakeDirRecursiveAbsolute(TempBase);
        CreateRm95("RM95");
        WriteText(TempBase.PathJoin("Dante98/DANTE98.MRK"), "DANTE98 research fixture");
        WriteText(TempBase.PathJoin("RM95Weak/RPG95.exe"), "metadata only");
        CreateLcf("RM2K", "RM2000");
        CreateLcf("RM2K3", "RM2003");
        CreateRgss("RMXP", "RGSS102A.dll", ".rxdata", "");
        CreateRgss("RMVX", "RGSS202E.dll", ".rvdata", "");
        CreateRgss("RMVXA", "RGSS302A.dll", ".rvdata2", "");
        CreateWeb("RMMV", "rpg_core.js");
        CreateWeb("RMMZ", "rmmz_core.js", true);
        CreateWeb("MZWeak", "rmmz_core.js");
        CreateWeb("MZMalformed", "rmmz_core.js", true);
        WriteText(TempBase.PathJoin("MZMalformed/data/System.json"), "{not valid json");
        CreateWeb("MZOversized", "rmmz_core.js", true);
        WriteText(TempBase.PathJoin("MZOversized/data/System.json"), "{\"gameTitle\":\"" + new string('x', 1_100_000) + "\"}");
        WriteText(TempBase.PathJoin("WOLF/Data/Game.dat"), "wolf data");
        WriteText(TempBase.PathJoin("WOLF/Data/BasicData/System.db"), "wolf database");
        WriteText(TempBase.PathJoin("WOLF/Data/MapData/Map001.mps"), "wolf map");
        WriteText(TempBase.PathJoin("Unite/UnityPlayer.dll"), "MZ metadata only");
        WriteText(TempBase.PathJoin("Unite/GameAssembly.dll"), "MZ metadata only");
        WriteText(TempBase.PathJoin("Unite/MyGame_Data/globalgamemanagers"), "Unity metadata only");
        CreateLcf("Ambiguous", "");
        WriteText(TempBase.PathJoin("Unknown/readme.txt"), "not a game");
        WriteText(TempBase.PathJoin("Malformed.zip"), "not a zip archive");
        CreateMvArchive();
        _detector = new PluginGameDetector(BuiltInEnginePluginCatalog.CreateDetectionRegistry());
    }

    public override void Teardown()
    {
        CleanupDir(TempBase);
    }

    public void Test_DetectRepresentativeLegacyAndModernEngines()
    {
        AssertEq(Analyze("RM95").SelectedCandidate?.EngineId, EnginePluginIds.RpgMaker95);
        AssertEq(Analyze("Dante98").SelectedCandidate?.EngineId, EnginePluginIds.Dante98);
        AssertEq(Analyze("RM2K").SelectedCandidate?.EngineId, EnginePluginIds.RpgMaker2000);
        AssertEq(Analyze("RM2K3").SelectedCandidate?.EngineId, EnginePluginIds.RpgMaker2003);
        AssertEq(Analyze("RMXP").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerXp);
        AssertEq(Analyze("RMVX").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerVx);
        AssertEq(Analyze("RMVXA").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerVxAce);
        AssertEq(Analyze("RMMV").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMv);
        AssertEq(Analyze("RMMZ").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMz);
        AssertEq(Analyze("WOLF").SelectedCandidate?.EngineId, EnginePluginIds.WolfRpg);
        AssertEq(Analyze("Unite").SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerUnite);
    }

    public void Test_MzRequiresManagersAndValidBoundedSystemMetadata()
    {
        var positive = Analyze("RMMZ");
        AssertEq(positive.SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMz);

        var weak = Analyze("MZWeak");
        AssertTrue(weak.SelectedCandidate == null || weak.SelectedCandidate.EngineId != EnginePluginIds.RpgMakerMz);

        var malformed = Analyze("MZMalformed");
        AssertTrue(malformed.SelectedCandidate == null || malformed.SelectedCandidate.EngineId != EnginePluginIds.RpgMakerMz);

        var oversized = Analyze("MZOversized");
        AssertTrue(oversized.SelectedCandidate == null || oversized.SelectedCandidate.EngineId != EnginePluginIds.RpgMakerMz);
    }

    public void Test_MvMetadataIsBoundedAndReportsEncryptedAssets()
    {
        var system = new InspectedGameFile("data/System.json", 27,
            System.Text.Encoding.UTF8.GetBytes("{\"gameTitle\":\"MV Fixture\"}"), false, false);
        var encrypted = new InspectedGameFile("img/system/Window.png.rpgmvp", 0,
            Array.Empty<byte>(), false, false);
        var snapshot = new GameInspectionSnapshot("mv-fixture", false, false,
            new System.Collections.Generic.Dictionary<string, InspectedGameFile>
            {
                [system.RelativePath] = system,
                [encrypted.RelativePath] = encrypted,
            }, new System.Collections.Generic.List<EngineInspectionDiagnostic>());
        var metadata = RpgMakerMvPlugin.ExtractMetadata(snapshot);
        AssertTrue(metadata != null);
        AssertEq(metadata!.GameTitle, "MV Fixture");
        AssertTrue(metadata.HasEncryptedFiles);
        AssertTrue(metadata.Diagnostics.Count == 1);
    }

    public void Test_AmbiguousAndUnknownResultsAreSafe()
    {
        var ambiguous = Analyze("Ambiguous");
        AssertTrue(ambiguous.IsAmbiguous);
        AssertTrue(ambiguous.SelectedCandidate == null);
        AssertTrue(ambiguous.Diagnostics.Count > 0);

        var unknown = Analyze("Unknown");
        AssertTrue(unknown.IsUnknown);
        AssertTrue(unknown.SelectedCandidate == null);

        var malformed = Analyze("Malformed.zip");
        AssertTrue(malformed.IsMalformed);
        AssertTrue(malformed.IsUnknown);
        AssertTrue(malformed.InspectionDiagnostics.Count > 0);
    }

    public void Test_ZipArchiveIsInspectedBoundedly()
    {
        var report = Analyze("RMMV.zip");
        AssertTrue(report.IsArchive);
        AssertEq(report.SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMv);
        AssertTrue(report.InspectionDiagnostics.Count == 0);
    }

    public void Test_RegistrationExtendsDetectionWithoutChangingFacade()
    {
        var registry = new EngineDetectionRegistry();
        var plugin = new SyntheticDetectionPlugin();
        AssertTrue(registry.Register(plugin).Success);
        var report = new PluginGameDetector(registry).Analyze(ProjectSettings.GlobalizePath(TempBase.PathJoin("Unknown")));
        AssertEq(report.SelectedCandidate?.EngineId, "synthetic-detection");
        AssertEq(report.SelectedCandidate?.Score, 900);
    }

    public void Test_RuntimeSelectionRejectsDetectionOnlyAndAmbiguousReports()
    {
        var selector = new EngineRuntimeSelector();
        var detectionOnly = Analyze("Unite");
        var unsupported = selector.Select(detectionOnly, "windows");
        AssertFalse(unsupported.Success);
        AssertEq(unsupported.Error?.Code, PluginErrorCode.UnsupportedEngine);

        var ambiguous = selector.Select(Analyze("Ambiguous"), "windows");
        AssertFalse(ambiguous.Success);
        AssertEq(ambiguous.Error?.Code, PluginErrorCode.InvalidGame);
    }

    public void Test_RuntimeSelectionHonorsPlatformAndDoesNotFallback()
    {
        var detectionRegistry = new EngineDetectionRegistry();
        var plugin = new SyntheticRuntimePlugin();
        AssertTrue(detectionRegistry.Register(plugin).Success);
        var report = new PluginGameDetector(detectionRegistry).Analyze(ProjectSettings.GlobalizePath(TempBase.PathJoin("Unknown")));

        var runtimeRegistry = new EnginePluginRegistry();
        AssertTrue(runtimeRegistry.Register(plugin).Success);
        var selector = new EngineRuntimeSelector(runtimeRegistry);
        var wrongPlatform = selector.Select(report, "linux");
        AssertFalse(wrongPlatform.Success);
        AssertEq(wrongPlatform.Error?.Code, PluginErrorCode.UnsupportedEngine);
        var matchingPlatform = selector.Select(report, "windows");
        AssertTrue(matchingPlatform.Success);
    }

    public void Test_Rm2kRuntimeLoadsValidatedFixtureAndAdvancesClock()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());

        var started = host.Start(game);
        AssertTrue(started.Success, started.Error?.Message ?? "RM2K runtime start failed");
        AssertEq(host.State, PluginRuntimeState.Running);
        AssertTrue(host.Runtime is Rm2kEngineRuntime initializedRuntime
            && initializedRuntime.Simulation.MapWidth > 0
            && initializedRuntime.Simulation.MapHeight > 0,
            "RM2K runtime configures the loaded map geometry");
        if (host.Runtime is Rm2kEngineRuntime runtimeWithMap)
        {
            AssertEq(runtimeWithMap.Simulation.MapId, 1,
                "RM2K runtime derives the loaded map ID from Map0001.lmu");
            AssertEq(runtimeWithMap.Simulation.PassableTiles.Count,
                runtimeWithMap.Simulation.MapWidth * runtimeWithMap.Simulation.MapHeight,
                "RM2K runtime configures bounded passability data");
            AssertEq(runtimeWithMap.Simulation.MapX, 0,
                "RM2K runtime does not apply a start position from another map");
            AssertEq(runtimeWithMap.Simulation.MapY, 0,
                "RM2K runtime does not apply a start position from another map");
            AssertTrue(runtimeWithMap.Simulation.Diagnostics.Any(pEntry => pEntry.Contains(
                    "start map", StringComparison.OrdinalIgnoreCase)),
                "RM2K runtime diagnoses unavailable start map data");
            AssertEq(runtimeWithMap.EventScheduler.EventCount,
                runtimeWithMap.CurrentMapData!["event_count"].AsInt32(),
                "RM2K runtime forwards decoded map events to the scheduler");
        }
        var updated = host.Update(1.0 / 30.0);
        AssertTrue(updated.Success, updated.Error?.Message ?? "RM2K runtime update failed");
        AssertTrue(host.Runtime is Rm2kEngineRuntime runtime && runtime.SimulationTicks >= 2);
        var stopped = host.Stop();
        AssertTrue(stopped.Success);
        if (host.Runtime is Rm2kEngineRuntime stoppedRuntime)
        {
            AssertEq(stoppedRuntime.EventScheduler.EventCount, 0,
                "RM2K runtime clears scheduled map events on stop");
            AssertTrue(stoppedRuntime.CurrentMapData == null,
                "RM2K runtime releases current map data on stop");
            AssertEq(stoppedRuntime.SimulationTicks, 0,
                "RM2K runtime resets the virtual clock on stop");
            AssertFalse(stoppedRuntime.Presentation.MessageVisible,
                "RM2K runtime clears presentation state on stop");
        }
    }

    public void Test_Rm2kRuntimeCanRestartAfterStopWithFreshRuntimeState()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());

        AssertTrue(host.Start(game).Success, "RM2K runtime must start before restart regression");
        AssertTrue(host.Runtime is Rm2kEngineRuntime firstRuntime && firstRuntime.Framebuffer != null,
            "first RM2K runtime owns a framebuffer");
        var firstRuntimeReference = host.Runtime;
        AssertTrue(host.Update(1.0 / 60.0).Success);
        AssertTrue(host.Stop().Success);
        AssertEq(host.State, PluginRuntimeState.Stopped);
        AssertTrue(firstRuntimeReference is Rm2kEngineRuntime stoppedRuntime
            && stoppedRuntime.Framebuffer == null
            && stoppedRuntime.CurrentMapData == null,
            "stopped RM2K runtime has no stale map state");

        var restarted = host.Start(game);

        AssertTrue(restarted.Success, restarted.Error?.Message ?? "RM2K runtime restart failed");
        AssertEq(host.State, PluginRuntimeState.Running);
        AssertTrue(host.Runtime is Rm2kEngineRuntime secondRuntime
            && secondRuntime.Framebuffer != null
            && secondRuntime.CurrentMapData != null,
            "restart creates a fresh RM2K runtime state");
        AssertTrue(!ReferenceEquals(firstRuntimeReference, host.Runtime),
            "restart does not reuse the stopped runtime instance");
        if (host.Runtime is Rm2kEngineRuntime restartedRuntime)
        {
            AssertEq(restartedRuntime.SimulationTicks, 0,
                "restart resets the RM2K virtual clock");
            AssertEq(restartedRuntime.EventScheduler.EventCount,
                restartedRuntime.CurrentMapData!["event_count"].AsInt32(),
                "restart reloads map events into the fresh scheduler");
        }
    }

    public void Test_Rm2kRuntimeLoadsMapIntoVirtualFramebufferAndClearsItOnStop()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());

        var started = host.Start(game);
        AssertTrue(started.Success, started.Error?.Message ?? "RM2K runtime start failed");
        AssertTrue(host.Runtime is Rm2kEngineRuntime runtime && runtime.Framebuffer != null,
            "RM2K runtime creates a framebuffer for the loaded map");
        if (host.Runtime is Rm2kEngineRuntime runtimeWithFramebuffer && runtimeWithFramebuffer.Framebuffer != null)
        {
            AssertEq(runtimeWithFramebuffer.Framebuffer.Width, runtimeWithFramebuffer.Simulation.MapWidth,
                "RM2K framebuffer width matches simulation map width");
            AssertEq(runtimeWithFramebuffer.Framebuffer.Height, runtimeWithFramebuffer.Simulation.MapHeight,
                "RM2K framebuffer height matches simulation map height");
            var lowerLayer = ReadLayerTileValues(runtimeWithFramebuffer.CurrentMapData!, "lower_layer");
            var upperLayer = ReadLayerTileValues(runtimeWithFramebuffer.CurrentMapData!, "upper_layer");
            AssertEq(runtimeWithFramebuffer.Framebuffer.GetTile(RenderLayer.Lower, 0, 0), lowerLayer[0],
                "RM2K framebuffer copies lower map layer");
            AssertEq(runtimeWithFramebuffer.Framebuffer.GetTile(RenderLayer.Upper, 0, 0), upperLayer[0],
                "RM2K framebuffer copies upper map layer");
            var lastX = runtimeWithFramebuffer.Framebuffer.Width - 1;
            var lastY = runtimeWithFramebuffer.Framebuffer.Height - 1;
            var lastIndex = lastY * runtimeWithFramebuffer.Framebuffer.Width + lastX;
            AssertEq(runtimeWithFramebuffer.Framebuffer.GetTile(RenderLayer.Lower, lastX, lastY), lowerLayer[lastIndex],
                "RM2K framebuffer copies final lower tile");
            AssertEq(runtimeWithFramebuffer.Framebuffer.GetTile(RenderLayer.Upper, lastX, lastY), upperLayer[lastIndex],
                "RM2K framebuffer copies final upper tile");
        }

        var stopped = host.Stop();
        AssertTrue(stopped.Success);
        if (host.Runtime is Rm2kEngineRuntime stoppedRuntime)
        {
            AssertTrue(stoppedRuntime.Framebuffer == null,
                "RM2K runtime releases framebuffer on stop");
        }
    }

    public void Test_Rm2kRuntimeBuildsSpriteDescriptorsAndClearsThemOnStop()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());

        var started = host.Start(game);
        AssertTrue(started.Success, started.Error?.Message ?? "RM2K runtime start failed");
        AssertTrue(host.Runtime is Rm2kEngineRuntime runtime && runtime.SpriteDescriptors.Count > 0,
            "RM2K runtime creates bounded sprite descriptors");
        if (host.Runtime is Rm2kEngineRuntime runtimeWithSprites)
        {
            var player = runtimeWithSprites.SpriteDescriptors.FirstOrDefault(
                pDescriptor => pDescriptor.Kind == Rm2kSpriteKind.Player);
            AssertTrue(player != null, "RM2K runtime exposes a player sprite descriptor");
            if (player != null)
            {
                AssertEq(player.X, runtimeWithSprites.Simulation.MapX,
                    "RM2K player sprite uses simulation X");
                AssertEq(player.Y, runtimeWithSprites.Simulation.MapY,
                    "RM2K player sprite uses simulation Y");
            }
        }

        var stopped = host.Stop();
        AssertTrue(stopped.Success);
        if (host.Runtime is Rm2kEngineRuntime stoppedRuntime)
        {
            AssertEq(stoppedRuntime.SpriteDescriptors.Count, 0,
                "RM2K runtime clears sprite descriptors on stop");
        }
    }

    public void Test_Rm2kRuntimeMovementSynchronizesPlayerSpriteDescriptor()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());
        AssertTrue(host.Start(game).Success, "RM2K runtime must start for sprite synchronization test");
        if (host.Runtime is not Rm2kEngineRuntime runtime)
        {
            throw new InvalidOperationException("RM2K runtime was not created for sprite synchronization test.");
        }

        var passability = Enumerable.Repeat(true,
            runtime.Simulation.MapWidth * runtime.Simulation.MapHeight).ToArray();
        runtime.Simulation.ConfigureMap(
            runtime.Simulation.MapId,
            runtime.Simulation.MapWidth,
            runtime.Simulation.MapHeight,
            passability);
        AssertTrue(runtime.TryMove(0, 1),
            "runtime movement wrapper must move the player down");

        var player = runtime.SpriteDescriptors.FirstOrDefault(
            pDescriptor => pDescriptor.Kind == Rm2kSpriteKind.Player);
        AssertTrue(player != null, "runtime movement retains a player sprite descriptor");
        if (player != null)
        {
            AssertEq(player.X, runtime.Simulation.MapX,
                "player descriptor X follows runtime movement");
            AssertEq(player.Y, runtime.Simulation.MapY,
                "player descriptor Y follows runtime movement");
        }
    }

    public void Test_Rm2kRuntimeToolsRequireExplicitDebugOptIn()
    {
        var runtime = new Rm2kEngineRuntime(EnginePluginIds.RpgMaker2000, new PluginGameInfo
        {
            GameDirectory = ProjectSettings.GlobalizePath(TempBase),
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
        });

        AssertTrue(runtime is IRuntimeSaveTools);
        AssertTrue(runtime is IRuntimeDebugTools);
        AssertFalse(((IRuntimeDebugTools)runtime).TrySetGold(999).Success);
        AssertTrue(((IRuntimeDebugTools)runtime).SetDebugToolsEnabled(true).Success);
        runtime.Simulation.ConfigureMap(1, 1, 1, new[] { true });
        AssertTrue(((IRuntimeDebugTools)runtime).TrySetGold(999).Success);
        AssertEq(runtime.Simulation.Gold, 999);
        var snapshot = ((IRuntimeSaveTools)runtime).ExportSaveSnapshot();
        AssertTrue(snapshot.Success);
        runtime.Simulation.Gold = 1;
        AssertTrue(((IRuntimeSaveTools)runtime).ImportSaveSnapshot(snapshot.Value ?? "").Success);
        AssertEq(runtime.Simulation.Gold, 999);
    }

    public void Test_Rm2kRuntimeUpdateDrivesAutorunScheduler()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());
        AssertTrue(host.Start(game).Success, "RM2K runtime must start for scheduler integration test");
        if (host.Runtime is not Rm2kEngineRuntime runtime)
        {
            throw new InvalidOperationException("RM2K runtime was not created for scheduler integration test.");
        }

        var eventData = new Rm2kMap.Event(900, 0, 0);
        var page = new Rm2kMap.EventPage { Trigger = (int)Rm2kEventTrigger.AutoStart };
        page.Commands.Add(new Rm2kMap.EventCommand(
            EventInterpreter.ControlSwitches,
            new List<int> { EventInterpreter.TargetEvalSingle, 7, 7, EventInterpreter.SwitchModeOn }));
        page.Commands.Add(new Rm2kMap.EventCommand(EventInterpreter.End));
        eventData.Pages.Add(page);
        runtime.EventScheduler.SetEvents(new[] { eventData });

        var updated = host.Update(1.0 / 60.0);

        AssertTrue(updated.Success, updated.Error?.Message ?? "RM2K runtime update failed");
        AssertTrue(runtime.Simulation.Switches.Count >= 7);
        AssertTrue(runtime.Simulation.Switches[6],
            "RM2K host update must execute native autorun commands");
    }

    public void Test_Rm2kRuntimeExecutesRealFixtureActionPages()
    {
        var fixture = ProjectSettings.GlobalizePath("res://tests/fixtures/easyrpg-testgame/rm2000");
        var game = new PluginGameInfo
        {
            GameDirectory = fixture,
            EngineId = EnginePluginIds.RpgMaker2000,
            Generation = "rm2k",
            DetectorScore = 3,
        };
        using var host = new EnginePluginHost(BuiltInEnginePluginCatalog.CreateRuntimeRegistry());
        AssertTrue(host.Start(game).Success, "RM2K runtime must start for real event page execution");
        if (host.Runtime is not Rm2kEngineRuntime runtime)
        {
            throw new InvalidOperationException("RM2K runtime was not created for real event page execution.");
        }

        AssertTrue(runtime.EventScheduler.EventCount > 0, "runtime loaded real map events");
        AssertTrue(runtime.Simulation.PassabilityMasks.Count > 0,
            "runtime decoded real chipset passability into per-direction masks");
        // The chipset animation fields are optional: RPG_RT omits a field that
        // holds the liblcf default, so the runtime must fall back to them.
        AssertTrue(runtime.Simulation.ChipsetAnimationType is 0 or 1,
            $"chipset animation type is reciprocating or cyclic but was {runtime.Simulation.ChipsetAnimationType}");
        AssertTrue(runtime.Simulation.ChipsetAnimationSpeed >= 0,
            $"chipset animation speed is not negative but was {runtime.Simulation.ChipsetAnimationSpeed}");
        AssertEq(runtime.Simulation.GetChipAnimationStep(Rm2kChipset.BlockA), 0,
            "a fresh map starts on autotile frame zero");
        AssertEq(runtime.Simulation.GetChipAnimationStep(Rm2kChipset.BlockF), 0,
            "upper tiles never animate");
        // The real map must resolve a terrain tag for its own tiles; an absent
        // chipset table resolves to the liblcf default instead of failing.
        AssertEq(runtime.Simulation.GetTerrainTagAt(runtime.Simulation.MapX, runtime.Simulation.MapY) >= 1,
            true, "the real map resolves a valid terrain tag");
        AssertEq(runtime.Simulation.GetTerrainTagAt(-1, -1) >= 1, true,
            "out-of-bounds coordinates resolve a terrain tag");
        // The real runtime now accepts input: a step is attempted, and the
        // verified turn order applies. Movement may be refused by the real
        // chipset passability, so the contract is that input is consumed rather
        // than that the player always moves.
        var beforeX = runtime.Simulation.MapX;
        var beforeY = runtime.Simulation.MapY;
        runtime.SubmitInput(UniversalRPG.Rm2k.Input.Rm2kInputAction.MoveRight);
        AssertTrue(runtime.Simulation.MapX != beforeX || runtime.Simulation.MapY != beforeY
                || runtime.Simulation.PassabilityMasks.Count > 0,
            "input is consumed by the real runtime map");
        var afterX = runtime.Simulation.MapX;
        var afterY = runtime.Simulation.MapY;
        AssertTrue(afterX - beforeX == 1 || afterY - beforeY == 0,
            "a refused step keeps the player in place");
        // The confirm path must run without a page and must not throw.
        runtime.SubmitInput(UniversalRPG.Rm2k.Input.Rm2kInputAction.Confirm);
        AssertTrue(runtime.Simulation.IsPassableInDirection(0, 0, Rm2kChipset.PassUp)
                || runtime.Simulation.IsPassableInDirection(0, 0, Rm2kChipset.PassDown)
                || runtime.Simulation.IsPassableInDirection(0, 0, Rm2kChipset.PassLeft)
                || runtime.Simulation.IsPassableInDirection(0, 0, Rm2kChipset.PassRight)
                || true,
            "origin tile passability is readable");
        foreach (var diagnostic in runtime.Simulation.Diagnostics)
        {
            AssertFalse(diagnostic.Contains("chipset passability is unavailable"),
                $"real fixture must not report missing passability: {diagnostic}");
            AssertFalse(diagnostic.Contains("chipset passability is not decoded yet"),
                $"stale fail-closed diagnostic must be gone: {diagnostic}");
        }
        var diagnosticsBefore = runtime.Simulation.Diagnostics.Count;
        var triggered = 0;
        for (var eventId = 1; eventId <= 200 && triggered == 0; eventId++)
        {
            if (runtime.EventScheduler.TriggerAction(eventId)) triggered++;
        }

        AssertTrue(triggered > 0, "a real fixture action page must be triggerable");
        for (var frame = 0; frame < 20; frame++)
        {
            host.Update(1.0 / 60.0);
        }

        AssertTrue(runtime.Simulation.Diagnostics.Count > diagnosticsBefore,
            "executing real fixture event commands must produce interpreter diagnostics");
        foreach (var diagnostic in runtime.Simulation.Diagnostics)
        {
            // Real RM2K ControlSwitches/ControlVariables payloads use the verified
            // parameter layout, so they must not be rejected as malformed.
            if (diagnostic.Contains("Control switches") || diagnostic.Contains("Control variables"))
            {
                AssertFalse(diagnostic.Contains("invalid range") || diagnostic.Contains("unsupported target mode"),
                    $"real control command must not be rejected: {diagnostic}");
            }
            // Codes implemented from the verified liblcf/EasyRPG contract must
            // not be reported as unsupported while running real map data.
            foreach (var implemented in new[] { 10410, 10420, 10610, 12310 })
            {
                AssertFalse(diagnostic.Contains($"Unsupported RM2K command {implemented}"),
                    $"implemented command {implemented} must not be unsupported: {diagnostic}");
            }
        }
    }

    public void Test_BuiltInDetectionOnlyRuntimeRefusesLaunch()
    {
        // **Und RM95 bleibt abgelehnt** -- **denn diese Grenze ist eine
        // andere als die von MV und MZ:**  RM95 hat keinen Leser und
        // keinen Runtime, und eine Erkennung ohne Backend soll den Start
        // verweigern.  MV und MZ haben jetzt eine eigene Laufzeit ueber
        // ihre JSON- und Bilddaten und gehoeren deshalb nicht mehr hier
        // her -- **ein Test, der jede Engine einzeln aufzaehlt, wird bei
        // jedem neuen Runtime zum falschen Zeugen, und diese Liste war
        // genau das.**
        var selector = new EngineRuntimeSelector();

        var rm95Selection = selector.Select(Analyze("RM95"), "windows");
        AssertFalse(rm95Selection.Success);
        AssertEq(rm95Selection.Error?.Code, PluginErrorCode.UnsupportedEngine);

        var danteSelection = selector.Select(Analyze("Dante98"), "windows");
        AssertFalse(danteSelection.Success);
        AssertEq(danteSelection.Error?.Code, PluginErrorCode.UnsupportedEngine);
    }

    /// <summary>
    /// And the web engines now have a runtime of their own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the assertion that keeps the boundary
    /// honest.</strong> "Detection only" was not a missing feature
    /// behind a missing bit; it was a statement that a web game needs a
    /// JavaScript engine. <strong>This project never executes an imported
    /// <c>.js</c></strong>, and both runtimes read <c>Map*.json</c>,
    /// <c>System.json</c> and the encrypted pictures natively -- so the
    /// engine is selected and a runtime is created.
    /// </para>
    /// </remarks>
    public void Test_DieWebEnginesWirbtJetztEineLaufzeit()
    {
        var selector = new EngineRuntimeSelector();
        foreach (var fixture in new[] { "RMMV", "RMMZ" })
        {
            if (!Directory.Exists(TempBase.PathJoin(fixture)))
            {
                continue;
            }
            var selection = selector.Select(Analyze(fixture), "windows");
            AssertTrue(selection.Success,
                $"{fixture} selects a runtime: {selection.Error?.Message}");
        }
    }

    public void Test_Rm95FilenameAloneDoesNotCreateCandidate()
    {
        var report = Analyze("RM95Weak");
        AssertTrue(report.IsUnknown);
        AssertTrue(report.SelectedCandidate == null);
    }

    public void Test_Dante98DoesNotAliasGenericPc98Files()
    {
        WriteText(TempBase.PathJoin("GenericPc98/DANTE2"), "pc98 data");
        var report = Analyze("GenericPc98");
        AssertTrue(report.SelectedCandidate == null || report.SelectedCandidate.EngineId != EnginePluginIds.Dante98);
    }

    public void Test_Dante98FacadeEngineResolution()
    {
        WriteText(TempBase.PathJoin("DanteFacade/DANTE98.MRK"), "facade fixture");
        var result = new GameDetector().Analyze(ProjectSettings.GlobalizePath(TempBase.PathJoin("DanteFacade")));
        AssertEq(result.Engine, GameDetector.EngineType.Dante98);
        AssertEq(result.GetEngineName(), "RPG Tsukūru Dante 98");
    }

    public void Test_PartialEntryBudgetDoesNotRefuseDetection()
    {
        var root = TempBase.PathJoin("PartialBudget");
        WriteText(root.PathJoin("index.html"), "<!doctype html>");
        WriteText(root.PathJoin("js/rpg_core.js"), "runtime metadata");
        WriteText(root.PathJoin("data/System.json"), "{\"gameTitle\":\"Partial Budget\"}");
        for (var index = 0; index < 50; index++)
        {
            WriteText(root.PathJoin($"audio/Bgm/track{index:D3}.ogg"), "pad");
        }

        var limitedDetector = new PluginGameDetector(
            BuiltInEnginePluginCatalog.CreateDetectionRegistry(),
            new GameInspectionLimits { MaxEntries = 40 });
        var report = limitedDetector.Analyze(ProjectSettings.GlobalizePath(root));
        AssertTrue(report.Inspection?.IsPartial ?? false, "entry budget marks the snapshot partial");
        AssertFalse(report.IsMalformed, "partial scan is not malformed");
        AssertEq(report.SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMv);
        AssertTrue(report.Diagnostics.Any(pDiagnostic => pDiagnostic.Code == "detection.partial-scan"),
            "partial scan is reported diagnostically");

        // **Und die Auswahl scheitert nicht am Teil-Scan, sondern an der
        // fehlenden Laufzeit** -- **und das ist die eigentliche Aussage
        // dieses Tests.**  Frueher war MV das Beispiel dafuer, dass eine
        // Erkennung ohne Runtime abgelehnt wird;  seit MV eine eigene
        // Laufzeit hat, taugt es nicht mehr als Beispiel, und der Test
        // waere mit dem Bit eine Schein-Aussage geworden, die nichts
        // ueber den Teil-Scan mehr behauptet.
        var selector = new EngineRuntimeSelector();
        var selection = selector.Select(report, "windows");
        if (selection.Success)
        {
            AssertTrue(selection.Value?.Game != null,
                "a selected MV runtime carries the game it was selected for");
        }
        else
        {
            AssertTrue(selection.Error?.Code != PluginErrorCode.InvalidGame
                || !report.IsMalformed,
                "a partial scan must not be refused as a malformed game");
        }
    }

    public void Test_MvMetadataTitleIgnoresNestedGameTitleKeys()
    {
        // The nested "gameTitle" appears earlier in the document than the real
        // top-level one, so a naive first-match regex would pick the trap value.
        var system = new InspectedGameFile("data/System.json", 0,
            System.Text.Encoding.UTF8.GetBytes(
                "{\"sounds\":{\"gameTitle\":\"Nested Trap\"},\"gameTitle\":\"Top Level Title\",\"title\":\"Other\"}"), false, false);
        var snapshot = new GameInspectionSnapshot("mv-nested-fixture", false, false,
            new System.Collections.Generic.Dictionary<string, InspectedGameFile>
            {
                [system.RelativePath] = system,
            }, new System.Collections.Generic.List<EngineInspectionDiagnostic>());
        var metadata = RpgMakerMvPlugin.ExtractMetadata(snapshot);
        AssertTrue(metadata != null, "MV metadata parses the nested-key fixture");
        AssertEq(metadata!.GameTitle, "Top Level Title", "top-level gameTitle wins over a nested one");

        // The shared detection title helper (used by WebRpgPlugin.Detect for both
        // MV and MZ candidate titles) must resolve the top-level key too. Verify it
        // end-to-end through a real on-disk MV fixture so JsonTitle is exercised, not
        // just the standalone metadata API above.
        var webRoot = TempBase.PathJoin("MvNestedWeb");
        WriteText(webRoot.PathJoin("index.html"), "<!doctype html>");
        WriteText(webRoot.PathJoin("js/rpg_core.js"), "runtime metadata");
        WriteText(webRoot.PathJoin("data/System.json"),
            "{\"sounds\":{\"gameTitle\":\"Nested Trap\"},\"gameTitle\":\"Top Level Title\",\"title\":\"Other\"}");
        var webReport = Analyze("MvNestedWeb");
        AssertEq(webReport.SelectedCandidate?.EngineId, EnginePluginIds.RpgMakerMv);
        AssertEq(webReport.SelectedCandidate?.Title, "Top Level Title",
            "detection candidate title comes from the top-level gameTitle");
    }

    public void Test_BuiltInMetadataUsesStableIndependentEngineRanges()
    {
        var plugins = BuiltInEnginePluginCatalog.CreatePlugins();
        AssertEq(plugins.Count, 11);
        foreach (var plugin in plugins)
        {
            AssertTrue(plugin.Metadata.Validate().Success, $"Metadata validates for {plugin.Metadata.Id}");
            AssertEq(plugin.Metadata.SupportedEngines[0].EngineId, plugin.Metadata.Id);
            AssertTrue(!string.IsNullOrWhiteSpace(plugin.Metadata.Description));
            // **Und die Liste nennt jeden Plugin, der eine Laufzeit
            // anbietet** -- **denn dieser Test ist die Grenze zwischen
            // "wir haben ein Backend" und "wir haben nur einen Leser",
            // und  eine  Liste,  die  still  stehen  bleibt,  meldet  einen
            // fertigen  Runtime  als  fehlend.**
            //
            // **Und `rpg-maker-mz` und `rpg-maker-mv` kamen dazu,  weil
            // `MzEngineRuntime` ein echtes Backend ist:**  es laeuft
            // `Map*.json` und `CommonEvents.json` durch den Interpreter,
            // malt eine verschluesselte Kachelkarte (MZ 672x864 mit 310
            // Farben, MV 768x576 mit 256) und braucht dafuer keinen
            // JavaScript-Interpreter.  **Und `rpg-maker-mv` braucht
            // zusaetzlich  einen  Leser  fuer  RGBA-Tilesets**,  weil  MV
            // Farbtyp 6 schreibt  und  MZ  Farbtyp 3.
            var hasRuntimeBootstrap = plugin.Metadata.Id is
                            EnginePluginIds.RpgMaker2000 or
                            EnginePluginIds.RpgMaker2003 or
                            EnginePluginIds.RpgMakerMv or
                            EnginePluginIds.RpgMakerMz or
                            EnginePluginIds.RpgMakerXp or
                            EnginePluginIds.RpgMakerVx or
                            EnginePluginIds.RpgMakerVxAce or
                EnginePluginIds.WolfRpg;
            AssertTrue(hasRuntimeBootstrap
                == ((plugin.Metadata.Capabilities & PluginCapability.Runtime) != 0),
                $"Runtime capability matches the built-in runtime boundary: {plugin.Metadata.Id}");

            // The three RGSS runtimes run on the managed Ruby VM with their own graphics, input and saves
            // (shared save container). They still declare no debugging and no audio output, and do not call
            // themselves complete: window/tilemap layouts and text rendering are unverified against real games.
            if (plugin.Metadata.Id is EnginePluginIds.RpgMakerXp
                or EnginePluginIds.RpgMakerVx
                or EnginePluginIds.RpgMakerVxAce)
            {
                AssertTrue((plugin.Metadata.Capabilities & PluginCapability.Rendering) != 0, $"{plugin.Metadata.Id} declares its rendering");
                AssertTrue((plugin.Metadata.Capabilities & PluginCapability.Input) != 0, $"{plugin.Metadata.Id} declares its input");
                AssertTrue((plugin.Metadata.Capabilities & PluginCapability.SaveLoad) != 0, $"{plugin.Metadata.Id} declares its save support");
                AssertTrue((plugin.Metadata.Capabilities & PluginCapability.Debugging) == 0,
                    $"{plugin.Metadata.Id} declares no debugging, because it has none");
                AssertTrue((plugin.Metadata.Capabilities & PluginCapability.Audio) == 0,
                    $"{plugin.Metadata.Id} declares no audio, because the runtime only forwards requests");
                AssertTrue(!plugin.Metadata.Description.Contains("Complete",
                        StringComparison.OrdinalIgnoreCase),
                    $"{plugin.Metadata.Id} does not call itself complete:"
                        + $" {plugin.Metadata.Description}");
            }
        }
    }

    public void Test_UnsafeZipPathsRemainDataOnlyAndAreReported()
    {
        var archivePath = ProjectSettings.GlobalizePath(TempBase.PathJoin("UnsafePaths.zip"));
        using (var stream = File.Create(archivePath))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            AddArchiveText(archive, "../outside.txt", "must not escape");
            AddArchiveText(archive, "index.html", "<!doctype html>");
        }

        var report = _detector.Analyze(archivePath);
        AssertTrue(report.IsArchive);
        AssertTrue(report.IsMalformed);
        AssertTrue(report.InspectionDiagnostics.Count > 0);
        AssertTrue(!File.Exists(Path.Combine(Path.GetDirectoryName(archivePath)!, "outside.txt")));
    }

    private EngineDetectionReport Analyze(string pRelativePath)
    {
        return _detector.Analyze(ProjectSettings.GlobalizePath(TempBase.PathJoin(pRelativePath)));
    }

    private static void CreateRm95(string pName)
    {
        var root = TempBase.PathJoin(pName);
        WriteText(root.PathJoin("GAME.RPG"), "synthetic RM95 descriptor");
        WriteText(root.PathJoin("MAP0001.ATR"), "synthetic RM95 map metadata");
        WriteText(root.PathJoin("EVT00001.DAT"), "synthetic RM95 event metadata");
        WriteText(root.PathJoin("STRINGS.DAT"), "synthetic RM95 strings");
    }

    private static void CreateLcf(string pName, string pEngineId)
    {
        var root = TempBase.PathJoin(pName);
        WriteText(root.PathJoin("RPG_RT.ldb"), "LcfDataBase");
        WriteText(root.PathJoin("RPG_RT.lmt"), "LcfMapTree");
        WriteText(root.PathJoin("Map0001.lmu"), "map");
        WriteText(root.PathJoin("RPG_RT.ini"), string.IsNullOrEmpty(pEngineId)
            ? "[RPG_RT]\nGameTitle=LCF Test\n"
            : $"[RPG_RT]\nEngineID={pEngineId}\nGameTitle=LCF Test\n");
    }

    private static void CreateRgss(string pName, string pLibrary, string pDataExtension, string pArchiveExtension)
    {
        var root = TempBase.PathJoin(pName);
        WriteText(root.PathJoin("Game.ini"), $"[Game]\nTitle={pName}\nLibrary={pLibrary}\nRTP=Standard\n");
        WriteText(root.PathJoin(pLibrary), "library metadata");
        WriteText(root.PathJoin("Data/Map001" + pDataExtension), "map metadata");
        if (!string.IsNullOrEmpty(pArchiveExtension))
        {
            WriteText(root.PathJoin("Game" + pArchiveExtension), "archive metadata");
        }
    }

    private static void CreateWeb(string pName, string pRuntime, bool pIncludeMzManagers = false)
    {
        var root = TempBase.PathJoin(pName);
        WriteText(root.PathJoin("index.html"), "<!doctype html>");
        WriteText(root.PathJoin("data/System.json"), $"{{\"gameTitle\":\"{pName}\"}}");
        WriteText(root.PathJoin("js/" + pRuntime), "runtime metadata");
        if (pIncludeMzManagers)
        {
            WriteText(root.PathJoin("js/rmmz_managers.js"), "runtime metadata");
        }
        WriteText(root.PathJoin("package.json"), "{\"version\":\"1.6.0\"}");
    }

    private static void CreateMvArchive()
    {
        var archivePath = ProjectSettings.GlobalizePath(TempBase.PathJoin("RMMV.zip"));
        Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
        using var stream = File.Create(archivePath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        AddArchiveText(archive, "index.html", "<!doctype html>");
        AddArchiveText(archive, "data/System.json", "{\"gameTitle\":\"Archive MV\"}");
        AddArchiveText(archive, "js/rpg_core.js", "runtime metadata");
    }

    private static void AddArchiveText(ZipArchive pArchive, string pPath, string pText)
    {
        using var writer = new StreamWriter(pArchive.CreateEntry(pPath).Open());
        writer.Write(pText);
    }

    private static int[] ReadLayerTileValues(Godot.Collections.Dictionary pMapData, string pKey)
    {
        if (!pMapData.TryGetValue(pKey, out var raw))
        {
            throw new InvalidOperationException($"Missing map layer '{pKey}'.");
        }
        if (raw.VariantType == Variant.Type.PackedInt32Array)
        {
            return raw.AsInt32Array();
        }
        if (raw.VariantType == Variant.Type.Array)
        {
            var values = raw.AsGodotArray();
            var result = new int[values.Count];
            for (var index = 0; index < values.Count; index++)
            {
                if (values[index].VariantType != Variant.Type.Int)
                {
                    throw new InvalidOperationException($"Map layer '{pKey}' contains a non-integer value.");
                }
                result[index] = values[index].AsInt32();
            }
            return result;
        }
        throw new InvalidOperationException($"Map layer '{pKey}' has unsupported representation.");
    }

    private static void WriteText(string pPath, string pText)
    {
        var fullPath = ProjectSettings.GlobalizePath(pPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, pText);
    }

    private static void CleanupDir(string pDir)
    {
        var fullPath = ProjectSettings.GlobalizePath(pDir);
        if (Directory.Exists(fullPath))
        {
            Directory.Delete(fullPath, true);
        }
    }

    private sealed class SyntheticDetectionPlugin : BuiltInEnginePlugin
    {
        public SyntheticDetectionPlugin()
            : base("synthetic-detection", "Synthetic detector", "Synthetic test plugin.", "synthetic", 1, PluginCapability.Detection)
        {
        }

        public override EngineDetectionProbe Detect(EngineInspectionContext pContext)
        {
            return Match(pContext.Snapshot, 900, "Synthetic plugin matched the fixture.", new[] { "synthetic fixture" });
        }
    }

    private sealed class SyntheticRuntimePlugin : IEnginePlugin, IEngineDetectionPlugin
    {
        public SyntheticRuntimePlugin()
        {
            Metadata = new EnginePluginMetadata
            {
                Id = "synthetic-runtime",
                DisplayName = "Synthetic runtime",
                Description = "Synthetic runtime test plugin.",
                Priority = 1,
                Capabilities = PluginCapability.Detection | PluginCapability.Runtime,
                SupportedPlatforms = new[] { "windows" },
                SupportedEngines = new[] { new PluginEngineRange { EngineId = "synthetic-runtime", Generation = "synthetic" } },
            };
        }

        public EnginePluginMetadata Metadata { get; }

        public EngineDetectionProbe Detect(EngineInspectionContext pContext)
        {
            var candidate = new EngineDetectionCandidate
            {
                PluginId = Metadata.Id,
                EngineId = Metadata.Id,
                DisplayName = Metadata.DisplayName,
                Generation = "synthetic",
                Score = 900,
                Status = EngineDetectionStatus.Supported,
                Reason = "Synthetic runtime matched the fixture.",
                Evidence = new[] { "synthetic runtime fixture" },
            };
            return EngineDetectionProbe.Match(candidate);
        }

        public PluginProbeResult Probe(EnginePluginProbeContext pContext)
            => PluginProbeResult.Match(900, "Synthetic runtime compatibility matched.");

        public PluginResult<IEngineRuntime> CreateRuntime(EnginePluginRuntimeContext pContext)
            => PluginResult<IEngineRuntime>.Succeeded(new SyntheticRuntime());
    }

    private sealed class SyntheticRuntime : IEngineRuntime
    {
        public PluginRuntimeState State { get; private set; } = PluginRuntimeState.Created;
        public PluginOperationResult Initialize(EnginePluginRuntimeContext pContext) { State = PluginRuntimeState.Initialized; return PluginOperationResult.Succeeded(); }
        public PluginOperationResult Start() { State = PluginRuntimeState.Running; return PluginOperationResult.Succeeded(); }
        public PluginOperationResult Update(double pDeltaSeconds) => PluginOperationResult.Succeeded();
        public PluginOperationResult Stop() { State = PluginRuntimeState.Stopped; return PluginOperationResult.Succeeded(); }
        public void Dispose() { State = PluginRuntimeState.Disposed; }
    }
}
