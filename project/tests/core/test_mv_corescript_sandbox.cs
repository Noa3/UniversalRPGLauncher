using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// The real MIT-licensed MV engine scripts (rpgtkoolmv/corescript) run inside the
/// plugin sandbox. Build the fixture with scripts/build_mv_corescript_fixture.sh;
/// the suite is skipped, with a named reason, when it is absent.
/// </summary>
[RequiresExternalPaths("/tmp/urpg-fixtures/mv-corescript/js/rpg_core.js")]
public partial class TestMvCorescriptSandbox : TestBase
{
    private const string Dir = "/tmp/urpg-fixtures/mv-corescript";

    public void Test_TheRealMvEngineLoadsInTheSandbox()
    {
        var host = MzPluginHost.Start(Dir);
        AssertEq(host.Problem, "");
        AssertEq(host.EngineFiles.Count, 6);
        AssertTrue(host.IsDefined("Window_TitleCommand"), "MV title window exists");
        AssertTrue(host.IsDefined("Game_Interpreter"), "MV interpreter exists");
    }

    public void Test_TheCommunityBasicPluginRuns()
    {
        var host = MzPluginHost.Start(Dir);
        var report = MzPluginCompatibility.Build(host);
        AssertEq(report.Count, 1);
        AssertEq(report[0].Status, PluginStatus.Executed, report[0].Reason);
    }

    public void Test_TitleCommandsComeFromTheEnginesOwnCode()
    {
        var host = MzPluginHost.Start(Dir);
        var cmds = host.TitleCommands();
        AssertTrue(cmds != null && cmds.Count == 3, "MV title: new game, continue, options");
    }
}
