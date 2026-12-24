using System.IO;
using System.IO.Compression;
using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>A ZIP becomes a library entry through the safe extractor, or leaves nothing behind.</summary>
public partial class TestGameLibraryArchiveImport : TestBase
{
    private string _root = "";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "archive_import_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private string Zip(params (string Name, string Text)[] pEntries)
    {
        var path = Path.Combine(_root, System.Guid.NewGuid().ToString("N") + ".zip");
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, text) in pEntries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    private GameLibrary NewLibrary() => new(pSettingsPath: Path.Combine(_root, "library.cfg"));

    public void Test_AZipWithAGameBecomesALibraryEntryInTheAppOwnedDirectory()
    {
        var imports = Path.Combine(_root, "imported");
        var library = NewLibrary();
        var entry = library.ImportArchive(
            Zip(("MyGame/RPG_RT.ini", "[RPG_RT]"), ("MyGame/RPG_RT.ldb", "x")), out var error, imports);
        AssertTrue(entry != null, error);
        AssertTrue(entry!.Path.StartsWith(imports), "the game lives below the app-owned import root");
    }

    public void Test_AHostileZipLeavesNothingBehind()
    {
        var imports = Path.Combine(_root, "imported");
        var library = NewLibrary();
        var entry = library.ImportArchive(Zip(("../evil.txt", "x")), out var error, imports);
        AssertTrue(entry == null);
        AssertTrue(error.Length > 0, "a reason is reported");
        AssertEq(Directory.GetFileSystemEntries(imports).Length, 0);
        AssertFalse(File.Exists(Path.Combine(_root, "evil.txt")));
    }

    public void Test_AZipWithoutAGameIsRemoved()
    {
        var imports = Path.Combine(_root, "imported");
        var library = NewLibrary();
        var entry = library.ImportArchive(Zip(("notes/readme.txt", "hello")), out var error, imports);
        AssertTrue(entry == null);
        AssertEq(Directory.GetFileSystemEntries(imports).Length, 0);
    }
}
