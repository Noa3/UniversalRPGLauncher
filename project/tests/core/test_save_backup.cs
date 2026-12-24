using System;
using System.IO;
using System.IO.Compression;
using Godot;
using UniversalRPG.Core;
using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

public partial class TestSaveBackup : TestBase
{
    private string _root = "";
    private const string Game = "demo-0123456789ab";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "save_backup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private static SaveEnvelope Make(int pSlot, string pPayload)
        => new("rm2k", 1, "T", pSlot, DateTime.UtcNow, 1, pPayload);

    public void Test_ExportThenImportOnAnotherDeviceRestoresTheSlots()
    {
        var a = Path.Combine(_root, "a");
        var b = Path.Combine(_root, "b");
        GameSaveStore.Save(a, Game, Make(1, "{\"gold\":1}"), out _);
        GameSaveStore.Save(a, Game, Make(4, "{\"gold\":4}"), out _);
        var zip = Path.Combine(_root, "backup.zip");
        AssertTrue(SaveBackup.Export(a, Game, zip, out var problem), problem);
        var written = SaveBackup.Import(zip, b, Game, "rm2k", false, out problem);
        AssertEq(written.Count, 2, problem);
        GameSaveStore.TryLoad(b, Game, 4, "rm2k", out var loaded, out _);
        AssertTrue(loaded!.PayloadJson.Contains("\"gold\":4"));
    }

    public void Test_ImportKeepsExistingSlotsUnlessOverwriteIsAllowed()
    {
        var a = Path.Combine(_root, "a");
        var b = Path.Combine(_root, "b");
        GameSaveStore.Save(a, Game, Make(1, "{\"gold\":1}"), out _);
        GameSaveStore.Save(b, Game, Make(1, "{\"gold\":99}"), out _);
        var zip = Path.Combine(_root, "backup.zip");
        SaveBackup.Export(a, Game, zip, out _);
        AssertEq(SaveBackup.Import(zip, b, Game, "rm2k", false, out _).Count, 0);
        GameSaveStore.TryLoad(b, Game, 1, "rm2k", out var kept, out _);
        AssertTrue(kept!.PayloadJson.Contains("99"), "newer local progress must survive");
        AssertEq(SaveBackup.Import(zip, b, Game, "rm2k", true, out _).Count, 1);
    }

    public void Test_ForeignHostileAndWrongEngineBackupsWriteNothing()
    {
        var b = Path.Combine(_root, "b");
        var bad = Path.Combine(_root, "bad.zip");
        using (var stream = File.Create(bad))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("slot1.urpgsave").Open());
            writer.Write("junk");
        }
        AssertEq(SaveBackup.Import(bad, b, Game, "rm2k", true, out var problem).Count, 0);
        AssertTrue(problem.Length > 0);

        var evil = Path.Combine(_root, "evil.zip");
        using (var stream = File.Create(evil))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("../slot1.urpgsave").Open());
            writer.Write("x");
        }
        AssertEq(SaveBackup.Import(evil, b, Game, "rm2k", true, out _).Count, 0);

        var a = Path.Combine(_root, "a");
        GameSaveStore.Save(a, Game, new SaveEnvelope("mz", 1, "T", 1, DateTime.UtcNow, 1, "{}"), out _);
        var mz = Path.Combine(_root, "mz.zip");
        SaveBackup.Export(a, Game, mz, out _);
        AssertEq(SaveBackup.Import(mz, b, Game, "rm2k", true, out _).Count, 0);
        AssertFalse(Directory.Exists(Path.Combine(b, Game)), "nothing may be written for a refused backup");
    }

    public void Test_ExportWithoutSavesIsRefused()
    {
        AssertFalse(SaveBackup.Export(Path.Combine(_root, "empty"), Game, Path.Combine(_root, "x.zip"), out var problem));
        AssertTrue(problem.Length > 0);
    }

    private static bool WriteNative(string pDirectory, string pName, string pGeneration, string pJson)
    {
        Directory.CreateDirectory(pDirectory);
        File.WriteAllBytes(MzSaveStore.PathOf(pDirectory, pName, MzSaveStore.GetSuffix(pGeneration)), MzSaveStore.Zip(pJson));
        return true;
    }

    public void Test_MzFilesExportAndImportWithTheirOwnSuffix()
    {
        var a = Path.Combine(_root, "mza");
        var b = Path.Combine(_root, "mzb");
        WriteNative(a, "file1", "MZ", "{\"party\":1}");
        WriteNative(a, "file3", "MZ", "{\"party\":3}");
        WriteNative(a, "global", "MZ", "[null]");
        var zip = Path.Combine(_root, "mz.zip");
        AssertTrue(SaveBackup.ExportNative(a, "MZ", zip, out var problem), problem);
        var written = SaveBackup.ImportNative(zip, b, "MZ", false, out problem);
        AssertEq(written.Count, 3, problem);
        AssertTrue(File.Exists(Path.Combine(b, "file3.rmmzsave")));
        AssertEq(MzSaveStore.Slots(b, "MZ").Count, 2);
    }

    public void Test_NativeImportKeepsNewerLocalFilesAndTheGlobalInfo()
    {
        var a = Path.Combine(_root, "mza");
        var b = Path.Combine(_root, "mzb");
        WriteNative(a, "file1", "MZ", "{\"v\":\"backup\"}");
        WriteNative(a, "global", "MZ", "[\"backup\"]");
        WriteNative(b, "file1", "MZ", "{\"v\":\"local\"}");
        WriteNative(b, "global", "MZ", "[\"local\"]");
        var zip = Path.Combine(_root, "mz.zip");
        SaveBackup.ExportNative(a, "MZ", zip, out _);
        AssertEq(SaveBackup.ImportNative(zip, b, "MZ", false, out _).Count, 0);
        // Overwrite replaces slots but never the global list.
        var written = SaveBackup.ImportNative(zip, b, "MZ", true, out _);
        AssertEq(written.Count, 1);
        MzSaveStore.TryLoad(b, "global", "MZ", out var global, out _);
        AssertTrue(global != null);
    }

    public void Test_NativeImportRefusesWrongGenerationJunkAndTraversal()
    {
        var a = Path.Combine(_root, "mva");
        var b = Path.Combine(_root, "mzb");
        WriteNative(a, "file1", "MV", "{}");
        var mv = Path.Combine(_root, "mv.zip");
        AssertTrue(SaveBackup.ExportNative(a, "MV", mv, out _));
        AssertEq(SaveBackup.ImportNative(mv, b, "MZ", true, out var problem).Count, 0);
        AssertTrue(problem.Length > 0);

        var junk = Path.Combine(_root, "junk.zip");
        using (var stream = File.Create(junk))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("file1.rmmzsave").Open());
            writer.Write("not zlib");
        }
        AssertEq(SaveBackup.ImportNative(junk, b, "MZ", true, out _).Count, 0);
        var evil = Path.Combine(_root, "evil.zip");
        using (var stream = File.Create(evil))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("../file1.rmmzsave").Open());
            writer.Write("x");
        }
        AssertEq(SaveBackup.ImportNative(evil, b, "MZ", true, out _).Count, 0);
        AssertFalse(Directory.Exists(b), "nothing may be created for a refused backup");
        AssertFalse(SaveBackup.ExportNative(Path.Combine(_root, "nothing"), "MZ", Path.Combine(_root, "n.zip"), out _));
    }
}
