using System;
using System.IO;
using System.Linq;
using Godot;
using UniversalRPG.RubyVm;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>
/// The managed Ruby core must behave like real Ruby. Every case in tests/rubyvm_cases was run with Ruby 3.3
/// once; its output is stored next to it (.out) and must match exactly. A second group checks the protection
/// limits (M3): endless loops, runaway recursion, memory and host access must all end as Ruby errors.
/// </summary>
public partial class TestRubyVm : TestBase
{
    private static string CaseDir => ProjectSettings.GlobalizePath("res://tests/rubyvm_cases");

    private static (string output, string error) Run(string pSource, Action<Interp>? pSetup = null)
    {
        var interp = new Interp();
        var sb = new System.Text.StringBuilder();
        interp.Output = s => sb.Append(s);
        pSetup?.Invoke(interp);
        try { interp.Eval(pSource, "test.rb", null); return (sb.ToString(), ""); }
        catch (RubyError e) { return (sb.ToString(), e.Exc.Class.Name + ": " + interp.ToStr(interp.Send(e.Exc, "message"))); }
        catch (VmLimitException e) { return (sb.ToString(), "VmLimit: " + e.Message); }
    }

    public void Test_AllRecordedRubyCasesMatchRealRuby()
    {
        var failures = new System.Collections.Generic.List<string>();
        var files = Directory.GetFiles(CaseDir, "*.rb").OrderBy(f => f, StringComparer.Ordinal).ToList();
        AssertTrue(files.Count >= 7, "the recorded cases must be present");
        foreach (var file in files)
        {
            var expected = File.ReadAllText(Path.ChangeExtension(file, ".out"));
            var (output, error) = Run(File.ReadAllText(file));
            var actual = output + (error.Length > 0 ? "!! " + error + "\n" : "");
            if (actual != expected)
            {
                var a = actual.Split('\n'); var e = expected.Split('\n');
                var i = 0; while (i < Math.Min(a.Length, e.Length) && a[i] == e[i]) i++;
                failures.Add($"{Path.GetFileName(file)} differs at line {i + 1}: expected '{(i < e.Length ? e[i] : "<end>")}' but got '{(i < a.Length ? a[i] : "<end>")}'");
            }
        }
        AssertTrue(failures.Count == 0, string.Join("\n", failures));
    }

    public void Test_AnEndlessLoopIsStopped()
    {
        var (_, error) = Run("while true\nend", i => i.StepLimit = 200_000);
        AssertTrue(error.StartsWith("VmLimit"), error);
    }

    public void Test_AnEndlessLoopWithBlockIsStopped()
    {
        var (_, error) = Run("loop { }", i => i.StepLimit = 200_000);
        AssertTrue(error.StartsWith("VmLimit"), error);
    }

    public void Test_RunawayRecursionBecomesSystemStackError()
    {
        var (_, error) = Run("def f(n)\n  f(n + 1)\nend\nf(0)");
        AssertTrue(error.StartsWith("SystemStackError"), error);
    }

    public void Test_RecursionThroughAProcBecomesSystemStackError()
    {
        var (_, error) = Run("$l = lambda { $l.call }\n$l.call");
        AssertTrue(error.StartsWith("SystemStackError"), error);
    }

    public void Test_RecursionThroughMethodMissingAndToSIsStopped()
    {
        var (_, e1) = Run("class A; def method_missing(n, *a); foo; end; end; A.new.bar");
        AssertTrue(e1.StartsWith("SystemStackError"), e1);
        var (_, e2) = Run("class B; def to_s; \"#{self}\"; end; end; B.new.to_s");
        AssertTrue(e2.StartsWith("SystemStackError"), e2);
        var (_, e3) = Run("a = []; a << a; p a.flatten rescue p $!.class\nclass C; def inspect; [self].inspect; end; end; C.new.inspect");
        AssertTrue(e3.Contains("SystemStackError") || e3.Length == 0, e3);
    }

    public void Test_ADeepButFiniteRecursionStillWorks()
    {
        var (output, error) = Run("def d(n)\n  n == 0 ? 0 : 1 + d(n - 1)\nend\np d(1000)");
        AssertEq(output, "1000\n", error);
    }

    public void Test_TheInterpreterSurvivesAStackError()
    {
        var interp = new Interp(); var sb = new System.Text.StringBuilder(); interp.Output = s => sb.Append(s);
        try { interp.Eval("def f; f; end; f", "t", null); } catch (RubyError) { }
        interp.ResetDepth();
        interp.Eval("p 1 + 1", "t", null);
        AssertEq(sb.ToString(), "2\n");
    }

    public void Test_StringDoublingStopsWithNoMemoryError()
    {
        var (_, error) = Run("s = 'a' * 1000\n40.times { s = s + s }");
        AssertTrue(error.StartsWith("NoMemoryError"), error);
        GC.Collect();
    }

    public void Test_BigRepeatAndHugeArrayStopWithNoMemoryError()
    {
        var (_, e1) = Run("'x' * (1 << 40)");
        AssertTrue(e1.StartsWith("NoMemoryError") || e1.StartsWith("ArgumentError") || e1.StartsWith("RangeError"), e1);
        var (_, e2) = Run("Array.new(1 << 40)");
        AssertTrue(e2.StartsWith("NoMemoryError") || e2.StartsWith("ArgumentError") || e2.StartsWith("RangeError"), e2);
        var (_, e3) = Run("a = []; a[1 << 40] = 1");
        AssertTrue(e3.Length > 0, e3);
    }

    public void Test_ManyMidSizedObjectsStopAtTheStepOrMemoryLimit()
    {
        var (_, error) = Run("a = []\nwhile true\n  a.push('x' * 2400)\nend", i => { i.StepLimit = 50_000_000; i.MaxHeapBytes = 300L * 1024 * 1024; });
        AssertTrue(error.StartsWith("NoMemoryError") || error.StartsWith("VmLimit"), error);
        GC.Collect();
    }

    public void Test_ScriptsCannotReachTheHost()
    {
        foreach (var snippet in new[]
        {
            "system('echo hi')", "`ls`", "exec('ls')", "File.open('/etc/passwd')", "File.read('/etc/passwd')", "IO.popen('ls')", "Dir.entries('/')",
            "open('/etc/passwd')", "load '/etc/passwd'", "Kernel.system('ls')", "fork", "ENV['HOME'].upcase",
            "Process.kill(9, 1)", "ObjectSpace.each_object(Class).to_a.size > 1000 and raise 'leak'", "$stdin.read", "Thread.new { 1 }.join", "exit!(3)", "abort",
        })
        {
            var (_, error) = Run("begin\n" + snippet + "\nrescue Exception => e\n raise e\nend");
            AssertTrue(error.Length > 0 && !error.StartsWith("VmLimit"), $"'{snippet}' must raise a Ruby error but returned '{error}'");
        }
    }

    public void Test_NativeCrashesBecomeRubyErrorsNotHostExceptions()
    {
        foreach (var snippet in new[] { "[1,2].first(nil)", "'a'.center", "{}.fetch", "1.upto", "Integer(nil)", "Float('x')", "'%d' % 'abc'", "[1].pack('Q')", "5.times.next.foo", "nil + 1", "Object.new.instance_variable_get(3)", "'abc'.send(nil)" })
        {
            var (_, error) = Run(snippet);
            AssertTrue(error.Length > 0 && !error.StartsWith("VmLimit"), $"'{snippet}' -> '{error}'");
        }
    }

    public void Test_CancellationStopsARunningScript()
    {
        var interp = new Interp();
        using var cts = new System.Threading.CancellationTokenSource();
        interp.Cancellation = cts.Token;
        cts.Cancel();
        AssertTrue(FehlerAus<OperationCanceledException>(() => interp.Eval("loop { }", "t", null)) != null);
    }
}
