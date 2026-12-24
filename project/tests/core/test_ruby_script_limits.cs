using System;
using UniversalRPG.Rgss;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>A game's Ruby script cannot hang or crash the app, whatever it does.</summary>
public partial class TestRubyScriptLimits : TestBase
{
    private static RubyInterpreter New() => new(new RgssGrafikHost());

    private static System.Collections.Generic.List<RubyNode> Parse(string pSource)
        => new RubyParser(new RubyLexer(pSource).Tokenize()).ParseProgram();

    public void Test_AnEndlessLoopIsStopped()
    {
        var interpreter = New();
        var error = FehlerAus<RubyRuntimeException>(() => interpreter.RunProgram(Parse("while true\nend")));
        AssertTrue(error != null, "an endless loop must end with a Ruby error");
    }

    public void Test_RunawayRecursionIsStoppedAndTheProcessSurvives()
    {
        var interpreter = New();
        var error = FehlerAus<RubyRuntimeException>(() => interpreter.RunProgram(Parse("def f(n)\n  f(n + 1)\nend\nf(0)")));
        AssertTrue(error != null, "unbounded recursion must raise, not overflow the native stack");
        interpreter.RunProgram(Parse("$ok = 1 + 1"));
    }

    public void Test_ADeepButFiniteRecursionStillWorks()
    {
        var interpreter = New();
        interpreter.RunProgram(Parse("def d(n)\n  n == 0 ? 0 : 1 + d(n - 1)\nend\n$depth = d(150)"));
    }

    public void Test_RecursionThroughAProcIsStopped()
    {
        var interpreter = New();
        var error = FehlerAus<RubyRuntimeException>(() => interpreter.RunProgram(
            Parse("$l = lambda { $l.call }\n$l.call")));
        AssertTrue(error != null);
    }

    /// <summary>Before the limit, doubling a string consumed more than 3 GiB until the process was killed.</summary>
    public void Test_StringDoublingStopsWithNoMemoryError()
    {
        var interpreter = New();
        var error = FehlerAus<RubyRuntimeException>(() => interpreter.RunProgram(
            Parse("s = 'a' * 1000\n40.times { s = s + s }")));
        AssertTrue(error.Message.Contains("NoMemoryError"), error.Message);
        System.GC.Collect();
    }

    public void Test_ManyMidSizedObjectsStopAtTheStepOrMemoryLimit()
    {
        var interpreter = New();
        var error = FehlerAus<RubyRuntimeException>(() => interpreter.RunProgram(
            Parse("a = []\nwhile true\n  a.push('x' * 2400)\nend")));
        AssertTrue(error.Message.Contains("NoMemoryError") || error.Message.Contains("steps"), error.Message);
        System.GC.Collect();
    }
}
