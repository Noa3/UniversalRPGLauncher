using System.Collections.Generic;
using UniversalRPG.Rm2k;
using UniversalRPG.Rm2k.Interpreter;
using UniversalRPG.Rm2k.Simulation;
using UniversalRPG.Tests.Framework;

namespace UniversalRPG.Tests.Core;

/// <summary>An event goes on after it teleports, and Move Event route bytes carry their arguments.</summary>
public partial class TestRm2kTeleportAndRoutes : TestBase
{
    public void Test_SwitchCommandsOfARouteReadTheirBerNumber()
    {
        // Switch ON 854 is "32, 134, 86", then a plain step (command 0).
        var route = EventInterpreter.DecodeMoveRoute(new List<int> { 0, 0, 0, 0, 32, 134, 86, 0 }, 4);
        AssertEq(route.Count, 2, "two route commands, the number is not read as a command");
        AssertEq(route[0].CommandId, 32, "switch on");
        AssertEq(route[0].ParameterA, 854, "the switch id is the BER number");
        AssertEq(route[1].CommandId, 0, "the next command is a step");
    }

    public void Test_TheTeleportingEventKeepsRunningOnTheNewMap()
    {
        var state = new GameSimulationState();
        var scheduler = new Rm2kEventScheduler(state);
        var ev = new Rm2kMap.Event(1, 0, 0);
        var page = new Rm2kMap.EventPage { Trigger = (int)Rm2kEventTrigger.AutoStart };
        page.Commands.Add(new Rm2kMap.EventCommand(10810, new List<int> { 6, 3, 3 }, "", 0));
        page.Commands.Add(new Rm2kMap.EventCommand(EventInterpreter.ControlSwitches, new List<int> { 0, 4, 4, 0 }, "", 0));
        ev.Pages.Add(page);
        scheduler.SetEvents(new[] { ev });
        for (var i = 0; i < 3; i++) scheduler.ExecuteFrame();
        AssertTrue(state.IsTransferPending, "the transfer is pending");
        // The runtime loads the new map: other events are replaced, the teleporting one stays.
        scheduler.SetEvents(new List<Rm2kMap.Event>());
        for (var i = 0; i < 6; i++) scheduler.ExecuteFrame();
        AssertTrue(state.Switches.Count >= 4 && state.Switches[3], "switch 4 was turned on after the map change");
    }
}
