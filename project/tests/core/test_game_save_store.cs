using System;
using System.IO;
using System.Text;
using Godot;
using UniversalRPG.Core;
using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>The shared save container: round trip, refusal of damaged or foreign files, atomic replace.</summary>
public partial class TestGameSaveStore : TestBase
{
    private string _root = "";
    private const string Game = "demo-0123456789ab";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "game_saves_" + Guid.NewGuid().ToString("N"));
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private static SaveEnvelope Make(int pSlot, string pPayload = "{\"gold\":42}", string pEngine = "rm2k")
        => new(pEngine, 1, "Chapter 1", pSlot, new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc), 3600, pPayload);

    public void Test_ASaveRoundTripsWithItsHeader()
    {
        AssertTrue(GameSaveStore.Save(_root, Game, Make(3), out var problem), problem);
        AssertTrue(GameSaveStore.TryLoad(_root, Game, 3, "rm2k", out var loaded, out problem), problem);
        AssertEq(loaded!.Title, "Chapter 1");
        AssertEq(loaded.PlaySeconds, 3600L);
        AssertEq(loaded.PayloadSchema, 1);
        AssertTrue(loaded.PayloadJson.Contains("\"gold\":42"));
        AssertEq(loaded.SavedUtc, new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
    }

    public void Test_SlotsAreListedWithoutTheirPayload()
    {
        GameSaveStore.Save(_root, Game, Make(2), out _);
        GameSaveStore.Save(_root, Game, Make(5), out _);
        var slots = GameSaveStore.List(_root, Game);
        AssertEq(slots.Count, 2);
        AssertEq(slots[0].Slot, 2);
        AssertEq(slots[1].Slot, 5);
        AssertTrue(GameSaveStore.Remove(_root, Game, 2));
        AssertEq(GameSaveStore.List(_root, Game).Count, 1);
    }

    public void Test_AnotherEnginesSaveIsRefused()
    {
        GameSaveStore.Save(_root, Game, Make(1, pEngine: "mz"), out _);
        AssertFalse(GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out var loaded, out var problem));
        AssertTrue(loaded == null);
        AssertTrue(problem.Contains("engine"), problem);
    }

    public void Test_DamagedAndForeignFilesAreRefusedNotGuessedAt()
    {
        var path = GameSaveStore.SlotPath(_root, Game, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not a save");
        AssertFalse(GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out _, out var problem1), "junk");
        AssertTrue(problem1.Length > 0);

        File.WriteAllBytes(path, MzSaveStore.Zip("{\"format\":\"other\"}"));
        AssertFalse(GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out _, out _), "foreign format");

        File.WriteAllBytes(path, MzSaveStore.Zip(
            "{\"format\":\"urpg-save\",\"envelope\":999,\"engine\":\"rm2k\",\"schema\":1,\"slot\":1,\"title\":\"\",\"savedUtc\":\"2026-01-01T00:00:00Z\",\"playSeconds\":0,\"payload\":{}}"));
        AssertFalse(GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out _, out var newer), "newer envelope");
        AssertTrue(newer.Contains("unsupported"), newer);

        GameSaveStore.Save(_root, Game, Make(1), out _);
        var bytes = File.ReadAllBytes(path);
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
        AssertFalse(GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out _, out _), "bit flip");
    }

    public void Test_BadNamesSlotsAndPayloadsAreRefusedBeforeAnythingIsWritten()
    {
        foreach (var bad in new[] { "../x", "a/b", "a\\b", "", "CON.x", new string('a', 65) })
        {
            AssertTrue(FehlerAus<ArgumentException>(() => GameSaveStore.SlotPath(_root, bad, 1)) != null, bad);
        }
        AssertTrue(FehlerAus<ArgumentOutOfRangeException>(() => GameSaveStore.SlotPath(_root, Game, 0)) != null);
        AssertFalse(GameSaveStore.Save(_root, Game, Make(1, "[1,2]"), out var problem));
        AssertTrue(problem.Contains("object"), problem);
        AssertFalse(GameSaveStore.Save(_root, Game, Make(1, "{broken"), out _));
        AssertFalse(Directory.Exists(Path.Combine(_root, Game)), "nothing may be created for a refused save");
    }

    public void Test_AnOverwriteReplacesTheSlotAndLeavesNoTemporaryFiles()
    {
        GameSaveStore.Save(_root, Game, Make(1, "{\"gold\":1}"), out _);
        GameSaveStore.Save(_root, Game, Make(1, "{\"gold\":2}"), out _);
        GameSaveStore.TryLoad(_root, Game, 1, "rm2k", out var loaded, out _);
        AssertTrue(loaded!.PayloadJson.Contains("\"gold\":2"));
        AssertEq(Directory.GetFiles(Path.Combine(_root, Game), "*.tmp").Length, 0);
    }

    public void Test_TheGameIdIsStableAndPortable()
    {
        var a = GameSaveStore.GameIdFor("rm2k", "Dragon Destiny!", "key");
        AssertEq(a, GameSaveStore.GameIdFor("rm2k", "Dragon Destiny!", "key"));
        AssertTrue(a != GameSaveStore.GameIdFor("rm2k", "Dragon Destiny!", "other"));
        AssertTrue(a.StartsWith("DragonDestiny-"), a);
        AssertTrue(GameSaveStore.SlotPath(_root, a, 1).EndsWith("slot1.urpgsave"));
    }

    public void Test_Rm2kNamedSlotsUseTheSharedContainerAndSurviveARoundTrip()
    {
        var state = new UniversalRPG.Rm2k.Simulation.GameSimulationState();
        state.ConfigureMap(2, 1, 1, new[] { true });
        state.Gold = 777;
        var directory = Path.Combine(_root, "rm2k");
        AssertTrue(UniversalRPG.Rm2k.Simulation.Rm2kSimulationSaveCodec.TryWriteFile(directory, "slotA", state, out var problem), problem);
        AssertTrue(File.Exists(Path.Combine(directory, "slotA.urpgsave")));
        AssertTrue(GameSaveStore.TryLoadFile(Path.Combine(directory, "slotA.urpgsave"), "rm2k", out var envelope, out problem), problem);
        AssertEq(envelope!.EngineId, "rm2k");
        var fresh = new UniversalRPG.Rm2k.Simulation.GameSimulationState();
        AssertTrue(UniversalRPG.Rm2k.Simulation.Rm2kSimulationSaveCodec.TryReadFile(directory, "slotA", fresh, out problem), problem);
        AssertEq(fresh.Gold, 777);
        // A save of another engine in the same place is refused and leaves the state alone.
        GameSaveStore.SaveFile(Path.Combine(directory, "mzslot.urpgsave"),
            new SaveEnvelope("mz", 1, "x", 0, DateTime.UtcNow, 0, "{}"), out _);
        var untouched = new UniversalRPG.Rm2k.Simulation.GameSimulationState();
        untouched.Gold = 5;
        AssertFalse(UniversalRPG.Rm2k.Simulation.Rm2kSimulationSaveCodec.TryReadFile(directory, "mzslot", untouched, out _));
        AssertEq(untouched.Gold, 5);
    }
}
