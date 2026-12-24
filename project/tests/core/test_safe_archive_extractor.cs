using System.IO;
using System.IO.Compression;
using System.Text;
using Godot;
using UniversalRPG.Core;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Untrusted archives are extracted safely, or not at all.</summary>
public partial class TestSafeArchiveExtractor : TestBase
{
    private string _root = "";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "safe_archive_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private string Make(params (string Name, byte[] Data)[] pEntries)
    {
        var path = Path.Combine(_root, System.Guid.NewGuid().ToString("N") + ".zip");
        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var (name, data) in pEntries)
            {
                var entry = zip.CreateEntry(name);
                using var output = entry.Open();
                output.Write(data, 0, data.Length);
            }
        }
        return path;
    }

    private static byte[] Text(string pText) => Encoding.UTF8.GetBytes(pText);

    private ArchiveExtractionResult Run(string pZip, ArchiveExtractionLimits? pLimits = null)
        => SafeArchiveExtractor.Extract(pZip, Path.Combine(_root, "out_" + System.Guid.NewGuid().ToString("N")), pLimits);

    private void AssertRejected(ArchiveExtractionResult pResult, string pWhat)
    {
        AssertFalse(pResult.Success, pWhat + " must be rejected");
        AssertFalse(Directory.Exists(pResult.Directory), pWhat + ": nothing may stay on disk");
    }

    public void Test_AnOrdinaryArchiveIsExtracted()
    {
        var result = Run(Make(("Game/Game.ini", Text("[RPG]")), ("Game/Data/Map001.lmu", Text("x"))));
        AssertTrue(result.Success, result.Reason);
        AssertEq(result.Files, 2);
        AssertEq(File.ReadAllText(Path.Combine(result.Directory, "Game", "Game.ini")), "[RPG]");
    }

    public void Test_TraversalAbsoluteAndDriveNamesAreRejected()
    {
        foreach (var name in new[] { "../evil.txt", "a/../../evil.txt", "..\\evil.txt", "/etc/passwd", "\\\\server\\share\\x", "C:/Windows/x", "C:evil.txt" })
        {
            AssertRejected(Run(Make((name, Text("x")))), name);
        }
    }

    public void Test_ControlCharactersReservedNamesAndTrailingDotsAreRejected()
    {
        foreach (var name in new[] { "a\nb.txt", "nul.txt", "COM1", "dir/AUX.dat", "name.", "name ", "a<b.txt" })
        {
            AssertRejected(Run(Make((name, Text("x")))), name);
        }
    }

    public void Test_CaseAndUnicodeCollisionsAreRejected()
    {
        AssertRejected(Run(Make(("Data/Map.lmu", Text("1")), ("data/map.lmu", Text("2")))), "case collision");
        AssertRejected(Run(Make(("caf\u00e9.txt", Text("1")), ("cafe\u0301.txt", Text("2")))), "normalization collision");
    }

    public void Test_AFileCannotAlsoBeADirectory()
    {
        AssertRejected(Run(Make(("a", Text("1")), ("a/b.txt", Text("2")))), "file used as directory");
    }

    public void Test_EntryCountDepthAndFileSizeLimitsApply()
    {
        var two = Make(("a.txt", Text("1")), ("b.txt", Text("2")));
        AssertRejected(Run(two, new ArchiveExtractionLimits { MaxEntries = 1 }), "entry count");
        AssertRejected(Run(Make(("a/b/c/d.txt", Text("1"))), new ArchiveExtractionLimits { MaxDepth = 3 }), "depth");
        AssertRejected(Run(Make(("big.bin", new byte[2000])), new ArchiveExtractionLimits { MaxFileBytes = 1000 }), "file size");
        AssertRejected(Run(Make(("x.bin", new byte[600]), ("y.bin", new byte[600])), new ArchiveExtractionLimits { MaxTotalBytes = 1000 }), "total size");
    }

    public void Test_AHighlyCompressedFileIsTreatedAsAZipBomb()
    {
        var zip = Make(("zeros.bin", new byte[8 * 1024 * 1024]));
        AssertRejected(Run(zip), "zip bomb");
    }

    public void Test_ASymbolicLinkEntryIsRejected()
    {
        var path = Path.Combine(_root, "link.zip");
        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("link");
            entry.ExternalAttributes = unchecked((int)(0xA1FFu << 16));
            using var output = entry.Open();
            output.Write(Text("/etc/passwd"));
        }
        AssertRejected(Run(path), "symbolic link");
    }

    public void Test_AnExistingStagingDirectoryIsNeverReused()
    {
        var zip = Make(("a.txt", Text("1")));
        var staging = Path.Combine(_root, "existing");
        Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, "keep.txt"), "keep");
        var result = SafeArchiveExtractor.Extract(zip, staging);
        AssertFalse(result.Success);
        AssertTrue(File.Exists(Path.Combine(staging, "keep.txt")), "existing data must be untouched");
    }

    public void Test_ANonArchiveFailsCleanly()
    {
        var path = Path.Combine(_root, "junk.zip");
        File.WriteAllText(path, "not a zip at all");
        AssertRejected(Run(path), "junk file");
    }
}
