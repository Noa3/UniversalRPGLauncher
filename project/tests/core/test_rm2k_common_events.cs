using System.Collections.Generic;
using UniversalRPG.Rm2k;
using UniversalRPG.Rm2k.Interpreter;
using UniversalRPG.Rm2k.Parser;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>Common events of the database, and the block terminator inside a branch.</summary>
public partial class TestRm2kCommonEvents : TestBase
{
    private static Rm2kMap.EventCommand SwitchOn(int pId) =>
        new(EventInterpreter.ControlSwitches, new List<int> { 0, pId, pId, 0 }, "", 0);

    public void Test_ParallelCommonEventRunsWhileItsSwitchIsOn()
    {
        var state = new GameSimulationState();
        var scheduler = new Rm2kEventScheduler(state);
        scheduler.SetEvents(new List<Rm2kMap.Event>());
        scheduler.SetCommonEvents(new[]
        {
            new Rm2kCommonEvent
            {
                Id = 1, Trigger = Rm2kCommonEvent.TriggerParallel, UsesSwitch = true, SwitchId = 5,
                Commands = new List<Rm2kMap.EventCommand> { SwitchOn(7) },
            },
        });
        scheduler.ExecuteFrame();
        AssertTrue(state.Switches.Count < 7 || !state.Switches[6], "switch 5 is off, so the parallel common event does not run");
        while (state.Switches.Count < 5) state.Switches.Add(false);
        state.Switches[4] = true;
        for (var i = 0; i < 4; i++) scheduler.ExecuteFrame();
        AssertTrue(state.Switches.Count >= 7 && state.Switches[6], "with switch 5 on, the common event ran and turned switch 7 on");
    }

    public void Test_CallCommonEventRunsItsCommands()
    {
        var state = new GameSimulationState();
        var scheduler = new Rm2kEventScheduler(state);
        var map = new Rm2kMap.Event(1, 0, 0);
        var page = new Rm2kMap.EventPage { Trigger = (int)Rm2kEventTrigger.AutoStart };
        page.Commands.Add(new Rm2kMap.EventCommand(EventInterpreter.CallEvent, new List<int> { 0, 3, 0 }, "", 0));
        map.Pages.Add(page);
        scheduler.SetEvents(new[] { map });
        scheduler.SetCommonEvents(new[]
        {
            new Rm2kCommonEvent
            {
                Id = 3, Trigger = 5, Commands = new List<Rm2kMap.EventCommand> { SwitchOn(9) },
            },
        });
        for (var i = 0; i < 6; i++) scheduler.ExecuteFrame();
        AssertTrue(state.Switches.Count >= 9 && state.Switches[8], "a called common event ran");
    }

    public void Test_BlockTerminatorInsideABranchDoesNotEndTheEvent()
    {
        var state = new GameSimulationState();
        var commands = new List<Rm2kMap.EventCommand>
        {
            SwitchOn(2),
            new(EventInterpreter.End, new List<int>(), "", 1),
            SwitchOn(3),
        };
        var interpreter = new EventInterpreter(state, 1, commands);
        for (var i = 0; i < 8 && interpreter.ExecuteFrame(); i++) { }
        AssertTrue(state.Switches.Count >= 3 && state.Switches[2], "the command after an indented block terminator still ran");
    }
}
