using UniversalRPG.Rgss;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

public partial class TestRgssInput : TestBase
{
    public void Test_TriggerFiresOnceAndPressStaysWhileHeld()
    {
        var input = new RgssInputState("vx-ace");
        input.Update();
        AssertFalse(input.Press(RgssInputState.C));
        input.SetKey(RgssKey.Space, true);
        AssertFalse(input.Trigger(RgssInputState.C), "Keys are sampled at Input.update, not on arrival.");
        input.Update();
        AssertTrue(input.Trigger(RgssInputState.C));
        AssertTrue(input.Press(RgssInputState.C));
        input.Update();
        AssertFalse(input.Trigger(RgssInputState.C));
        AssertTrue(input.Press(RgssInputState.C));
        input.SetKey(RgssKey.Space, false);
        input.Update();
        AssertFalse(input.Press(RgssInputState.C));
        AssertTrue(input.Release(RgssInputState.C));
    }

    public void Test_RepeatFiresFirstThenAfterDelayEverySixFrames()
    {
        var input = new RgssInputState("vx");
        input.SetKey(RgssKey.Down, true);
        var fired = new System.Collections.Generic.List<int>();
        for (var frame = 1; frame <= 40; frame++)
        {
            input.Update();
            if (input.Repeat(RgssInputState.Down)) fired.Add(frame);
        }
        AssertEq(string.Join(",", fired), "1,24,30,36");
    }

    public void Test_DirectionsCancelOppositesAndPreferNewest()
    {
        var input = new RgssInputState("xp");
        input.SetKey(RgssKey.Left, true);
        input.SetKey(RgssKey.Right, true);
        input.Update();
        AssertEq(input.Dir4(), 0);
        input.SetKey(RgssKey.Right, false);
        input.Update();
        AssertEq(input.Dir4(), 4);
        input.SetKey(RgssKey.Up, true);
        input.Update();
        AssertEq(input.Dir4(), 8, "The most recently pressed direction wins.");
        AssertEq(input.Dir8(), 7);
    }

    public void Test_GenerationsDifferInDefaultKeys()
    {
        var xp = new RgssInputState("xp");
        var ace = new RgssInputState("vx-ace");
        foreach (var state in new[] { xp, ace }) { state.SetKey(RgssKey.Z, true); state.SetKey(RgssKey.Shift, true); state.Update(); }
        AssertFalse(xp.Press(RgssInputState.C));
        AssertTrue(ace.Press(RgssInputState.C));
        AssertTrue(xp.Press(RgssInputState.A));
        AssertTrue(ace.Press(RgssInputState.Shift));
        AssertFalse(xp.Press(RgssInputState.Shift));
    }

    public void Test_RubyInputModuleReadsHostState()
    {
        var graphics = new RgssGrafikHost { Input = new RgssInputState("vx-ace") };
        var interpreter = new RubyInterpreter(graphics);
        Run(interpreter, UniversalRPG.Plugins.RgssInputRubySource.Source + """
            $log = []
            Input.update
            $log.push(Input.trigger?(Input::C))
            """);
        graphics.Input.SetKey(RgssKey.Enter, true);
        Run(interpreter, """
            Input.update
            $log.push(Input.trigger?(Input::C))
            $log.push(Input.press?(Input::C))
            Input.update
            $log.push(Input.trigger?(Input::C))
            $log.push(Input.repeat?(Input::C))
            $d = Input.dir4
            """);
        AssertEq(interpreter.Global("$d").Integer, 0);
        var log = interpreter.Global("$log");
        AssertEq(log.Items.Count, 5);
        AssertFalse(log.Items[0].Boolean);
        AssertTrue(log.Items[1].Boolean);
        AssertTrue(log.Items[2].Boolean);
        AssertFalse(log.Items[3].Boolean);
        AssertFalse(log.Items[4].Boolean);
    }

    private static void Run(RubyInterpreter interpreter, string source) =>
        interpreter.RunProgram(new RubyParser(new RubyLexer(source).Tokenize()).ParseProgram());
}
