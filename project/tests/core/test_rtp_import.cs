using System;
using System.IO;
using System.IO.Compression;
using UniversalRPG.Rtp;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Importing an RTP the player already has: a folder or a ZIP, with the RTP folders anywhere inside.</summary>
public partial class TestRtpImport : TestBase
{
    private static string Neu(string name)
    {
        var d = Path.Combine(Path.GetTempPath(), "urpg-rtpimp-" + name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static void MacheXp(string wurzel)
    {
        Directory.CreateDirectory(Path.Combine(wurzel, "Graphics", "Tilesets"));
        Directory.CreateDirectory(Path.Combine(wurzel, "Audio", "BGM"));
        File.WriteAllText(Path.Combine(wurzel, "Graphics", "Tilesets", "a.png"), "x");
        File.WriteAllText(Path.Combine(wurzel, "Audio", "BGM", "b.ogg"), "y");
    }

    public void Test_OrdnerTieferVerschachteltWirdGefunden()
    {
        var q = Neu("q");
        MacheXp(Path.Combine(q, "Programme", "RTP", "Standard"));
        var ziel = Neu("z") + "/rmxp";
        AssertTrue(RtpImport.Import(q, "rmxp", ziel) == null, "folder import succeeds");
        AssertTrue(File.Exists(Path.Combine(ziel, "Graphics", "Tilesets", "a.png")), "files land at the root of the target");
    }

    public void Test_ZipWirdEntpackt()
    {
        var q = Neu("zq");
        MacheXp(Path.Combine(q, "pack", "RTP"));
        var zip = Path.Combine(Neu("zz"), "rtp.zip");
        ZipFile.CreateFromDirectory(Path.Combine(q, "pack"), zip);
        var ziel = Neu("zt") + "/rmxp";
        AssertTrue(RtpImport.Import(zip, "rmxp", ziel) == null, "zip import succeeds");
        AssertTrue(File.Exists(Path.Combine(ziel, "Audio", "BGM", "b.ogg")), "zip content is at the root of the target");
    }

    public void Test_FalscherInhaltWirdAbgelehnt()
    {
        var q = Neu("f");
        File.WriteAllText(Path.Combine(q, "readme.txt"), "nothing");
        var ziel = Neu("ft") + "/rmxp";
        AssertTrue(RtpImport.Import(q, "rmxp", ziel) == "NORTP", "a folder without RTP folders is refused");
        var txt = Path.Combine(q, "readme.txt");
        var e = RtpImport.Import(txt, "rmxp", ziel);
        AssertTrue(e == "NOTZIP", "a non-zip file is refused, got " + e);
        AssertTrue(!Directory.Exists(ziel), "nothing is left behind");
    }
}
