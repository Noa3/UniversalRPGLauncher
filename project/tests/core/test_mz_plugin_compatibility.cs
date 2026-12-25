using System.IO;
using System.Linq;
using Godot;
using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// MV and MZ plugin reporting. Hermetic: the projects are tiny self-written
/// throwaway directories, not copies of any engine or game.
/// </summary>
public partial class TestMzPluginCompatibility : TestBase
{
    private string _root = "";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "mz_plugcompat_" + System.Guid.NewGuid().ToString("N"));
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private void Write(string rel, string text)
    {
        var path = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private const string PluginsJs = """
var $plugins = [
{"name":"Good","status":true,"description":"","parameters":{}},
{"name":"NodeUser","status":true,"description":"","parameters":{}},
{"name":"Gone","status":true,"description":"","parameters":{}},
{"name":"Off","status":false,"description":"","parameters":{}},
{"name":"Loop","status":true,"description":"","parameters":{}},
{"name":"Odd","status":true,"description":"","parameters":{}}
];
""";

    private void BuildProject(string jsPrefix, string coreName)
    {
        Write(jsPrefix + "js/" + coreName, "var engineLoaded = true;");
        Write(jsPrefix + "js/plugins.js", PluginsJs);
        Write(jsPrefix + "js/plugins/Good.js", "var goodRan = 1;");
        Write(jsPrefix + "js/plugins/NodeUser.js", "var fs = require('fs');");
        Write(jsPrefix + "js/plugins/Off.js", "var offRan = 1;");
        Write(jsPrefix + "js/plugins/Loop.js", "(function f(){ return f() + 1; })();");
        Write(jsPrefix + "js/plugins/Odd.js", "SomeEngineThing.doIt();");
    }

    public void Test_MzReportNamesEveryPluginAndWhyItDidNotRun()
    {
        BuildProject("", "rmmz_core.js");
        var host = MzPluginHost.Start(_root);
        var report = MzPluginCompatibility.Build(host);
        AssertEq(report.Count, 6);
        Status(report, "Good", PluginStatus.Executed);
        Status(report, "NodeUser", PluginStatus.NeedsHostApi);
        Status(report, "Gone", PluginStatus.FileMissing);
        Status(report, "Off", PluginStatus.Disabled);
        Status(report, "Loop", PluginStatus.StoppedByLimit);
        Status(report, "Odd", PluginStatus.NeedsUnsupportedFeature);
        AssertEq(host.Evaluate("goodRan"), "1");
        AssertEq(host.Evaluate("typeof offRan"), "undefined", "a disabled plugin must not run");
    }

    public void Test_MvProjectInWwwFolderIsRunToo()
    {
        BuildProject("www/", "rpg_core.js");
        var host = MzPluginHost.Start(_root);
        AssertEq(host.Problem, "");
        AssertEq(host.EngineFiles.Count, 1);
        AssertEq(host.Evaluate("engineLoaded"), "true");
        Status(MzPluginCompatibility.Build(host), "Good", PluginStatus.Executed);
    }

    public void Test_MvProjectWithoutWwwFolderIsRunToo()
    {
        BuildProject("", "rpg_core.js");
        var host = MzPluginHost.Start(_root);
        AssertEq(host.Problem, "");
        AssertEq(host.Evaluate("goodRan"), "1");
    }

    public void Test_PluginsReceiveTheirParametersBeforeTheyRun()
    {
        Write("js/rmmz_core.js",
            "var PluginManager = { _p: {}, setParameters: function (n, p) { this._p[n.toLowerCase()] = p; },"
            + " parameters: function (n) { return this._p[n.toLowerCase()] || {}; } };");
        Write("js/plugins.js",
            "var $plugins = [{\"name\":\"Cfg\",\"status\":true,\"description\":\"\",\"parameters\":{\"mode\":\"Auto\"}}];");
        Write("js/plugins/Cfg.js", "var seen = PluginManager.parameters('Cfg')['mode'].toLowerCase();");
        var host = MzPluginHost.Start(_root);
        Status(MzPluginCompatibility.Build(host), "Cfg", PluginStatus.Executed);
        AssertEq(host.Evaluate("seen"), "auto");
    }

    public void Test_TextReportListsOnlyProblems()
    {
        BuildProject("", "rmmz_core.js");
        var text = MzPluginCompatibility.RenderText(MzPluginCompatibility.Build(MzPluginHost.Start(_root)));
        AssertTrue(text.Contains("6 listed, 1 ran, 1 switched off, 4 did not run"), text);
        AssertTrue(text.Contains("NodeUser"), text);
        AssertTrue(!text.Contains("- Good"), text);
    }

    private void Status(System.Collections.Generic.IReadOnlyList<PluginCompatibilityEntry> report, string name, PluginStatus expected)
    {
        var entry = report.First(e => e.Name == name);
        AssertEq(entry.Status, expected, name + ": " + entry.Reason);
    }
}
