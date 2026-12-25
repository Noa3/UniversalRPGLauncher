using UniversalRPG.Tests.Framework;
using UniversalRPG.Web;

namespace UniversalRPG.Tests.Core;

/// <summary>TouchInput in scripts: the pointer the launcher reports, and variables that hold a list.</summary>
public partial class TestMzPointer : TestBase
{
    public void Test_EinScriptFragtDenZeiger()
    {
        var f = new MzBranchFacts();
        f.Pointer.X = 300; f.Pointer.Y = 200; f.Pointer.Pressed = true;
        AssertEq(MzArithmetic.TryRead("TouchInput.isPressed()", f, out _) ?? -1, 1.0, "pressed");
        AssertEq(MzArithmetic.TryRead("TouchInput.isTriggered()", f, out _) ?? -1, 0.0, "not triggered");
        AssertEq(MzArithmetic.TryRead("TouchInput.x > 100 && TouchInput.y < 250", f, out _) ?? -1, 1.0, "x and y");
    }

    public void Test_EineListeInEinerVariableWirdIndiziert()
    {
        var f = new MzBranchFacts();
        f.Pointer.HoverX = 820; f.Pointer.HoverY = 10;
        AssertTrue(MzScriptOperand.TryEvaluateList("[TouchInput._hoverX,TouchInput._hoverY]", f, out var l), "list read");
        AssertEq(l.Length, 2, "two elements");
        f.ArrayVariables[5] = l; f.SetVariable(5, l[0]);
        AssertEq(MzArithmetic.TryRead("816<$gameVariables.value(5)[0] && 0<$gameVariables.value(5)[0]+10", f, out _) ?? -1, 1.0, "indexed");
        AssertEq(MzArithmetic.TryRead("$gameVariables.value(5)[1]", f, out _) ?? -1, 10.0, "second element");
    }
}
