using System.IO;
using Godot;
using UniversalRPG.Web;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// The MV/MZ plugin sandbox exposes no host APIs and survives hostile scripts.
/// Hermetic: the project here is a throwaway directory with a one-line engine file.
/// </summary>
public partial class TestMzSandboxLimits : TestBase
{
    private string _root = "";

    public override void Setup()
    {
        _root = Path.Combine(ProjectSettings.GlobalizePath("user://"), "mz_sandbox_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "js"));
        File.WriteAllText(Path.Combine(_root, "js", "rmmz_core.js"), "var engineLoaded = true;");
    }

    public override void Teardown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    public void Test_NoHostApiIsReachable()
    {
        var host = MzPluginHost.Start(_root);
        AssertEq(host.Problem, "");
        foreach (var name in new[] { "require", "process", "System", "importNamespace", "clr", "Buffer", "fetch", "WebSocket", "nw", "Function.prototype.call.constructor.name === 'Function' ? 'x' : 'y'" })
        {
            var expression = name.Contains(' ') ? name : "typeof " + name;
            var answer = host.Evaluate(expression);
            AssertTrue(answer == "undefined" || answer == "y" || answer == "x",
                $"'{name}' must not be a host capability, got {answer}");
        }
    }

    public void Test_TheBrowserStubsDoNothing()
    {
        var host = MzPluginHost.Start(_root);
        // XMLHttpRequest exists only because engine files expect it; it is an inert stub.
        AssertEq(host.Evaluate("var r = new XMLHttpRequest(); r.open('GET', 'http://example.com'); String(r.send()) + r.status + r.responseText"), "undefinedundefinedundefined");
    }

    public void Test_RunawayRecursionIsStoppedAndTheProcessSurvives()
    {
        var host = MzPluginHost.Start(_root);
        var answer = host.Evaluate("(function f(){ return f() + 1; })()");
        AssertTrue(answer == null, "unbounded recursion must throw inside the sandbox");
        AssertEq(host.Evaluate("1 + 1"), "2", "the sandbox still answers afterwards");
    }

    public void Test_OrdinaryDeepCallChainsStillWork()
    {
        var host = MzPluginHost.Start(_root);
        AssertEq(host.Evaluate("(function f(n){ return n == 0 ? 0 : 1 + f(n - 1); })(300)"), "300");
    }

    /// <summary>Measured 2026-12-24: arrays stop in under a second at ~700 MiB, string doubling in milliseconds.</summary>
    public void Test_RunawayMemoryUseIsStopped()
    {
        var host = MzPluginHost.Start(_root);
        AssertTrue(host.Evaluate("var a=[]; while(true){ a.push(new Array(1000000).fill(1)); }") == null, "array growth");
        AssertTrue(host.Evaluate("var s='aaaaaaaaaaaaaaaa'; while(true){ s = s + s; }") == null, "string doubling");
        System.GC.Collect();
        AssertEq(host.Evaluate("1 + 1"), "2", "the sandbox still answers afterwards");
    }
}
