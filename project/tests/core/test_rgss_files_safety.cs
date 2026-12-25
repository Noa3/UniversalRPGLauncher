using System;
using System.IO;
using UniversalRPG.RgssVm;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>File access of RGSS games on the managed VM: nothing outside the game folder (ported from the old data-path tests).</summary>
public partial class TestRgssFilesSafety : TestBase
{
    public void Test_MalformedAndEscapingPathsAreRefused()
    {
        foreach (var p in new[] { "", "../x", "a/../../x", "/etc/passwd", "C:/Windows", "C:\\Windows", "a\0b", "Data/ ..", new string('a', 2000) })
            AssertTrue(RgssFileSystem.Clean(p) == null, "refused: " + p.Replace('\0', '?'));
        AssertEq(RgssFileSystem.Clean("Data\\Map001.rxdata"), "Data/Map001.rxdata");
        AssertEq(RgssFileSystem.Clean("./Graphics//Pictures/a.png"), "Graphics/Pictures/a.png");
    }

    public void Test_SiblingPrefixFolderAndLinksCannotBeRead()
    {
        var root = Path.Combine(Path.GetTempPath(), "rgss-safe-" + Guid.NewGuid().ToString("N"));
        var game = Path.Combine(root, "game"); var evil = Path.Combine(root, "game-evil");
        Directory.CreateDirectory(Path.Combine(game, "Data")); Directory.CreateDirectory(evil);
        File.WriteAllText(Path.Combine(game, "Data", "Ok.rxdata"), "ok"); File.WriteAllText(Path.Combine(evil, "secret.txt"), "secret");
        try
        {
            var fs = new RgssFileSystem(game, null);
            AssertEq(System.Text.Encoding.UTF8.GetString(fs.Read("data/OK.RXDATA")!), "ok");   // case-insensitive lookup
            AssertTrue(fs.Read("../game-evil/secret.txt") == null, "sibling folder with the same prefix");
            try
            {
                File.CreateSymbolicLink(Path.Combine(game, "link"), evil);
                AssertTrue(fs.Read("link/secret.txt") == null, "a directory link out of the game cannot redirect reads");
                AssertFalse(fs.FileExists("link/secret.txt"));
            }
            catch (IOException) { /* symbolic links not allowed here */ }
            catch (UnauthorizedAccessException) { }
        }
        finally { Directory.Delete(root, true); }
    }
}
